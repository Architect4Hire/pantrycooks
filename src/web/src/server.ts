import {
  AngularNodeAppEngine,
  createNodeRequestHandler,
  isMainModule,
  writeResponseToNodeResponse,
} from '@angular/ssr/node';
import express from 'express';
import { randomBytes } from 'node:crypto';
import { join } from 'node:path';

import { PageRequestContext } from './app/core/csp-nonce';
import {
  SitemapHub,
  cleanPublicPath,
  decodeRecipeSitemapIndex,
  decodeRecipeSitemapPage,
  decodeSitemapHubs,
  pagesSitemapXml,
  recipeSitemapPageOf,
  recipesSitemapXml,
  robotsTxt,
  sitemapIndexXml,
  ArticleSitemap,
  articlesSitemapXml,
  decodeArticleSitemap,
} from './app/core/seo/sitemap';

const browserDistFolder = join(import.meta.dirname, '../browser');

/**
 * The hostnames this server will answer for. Angular refuses a request whose `Host` (or forwarded host) is not
 * listed, which is what stops a request forged with someone else's host from being rendered and cached as if it
 * came from this site. A port is not part of the check, so `localhost` covers whatever port Aspire assigns; a
 * deployment sets `SSR_ALLOWED_HOSTS` to its public hostname, or a comma-separated list of them.
 */
const allowedHosts = (process.env['SSR_ALLOWED_HOSTS'] ?? 'localhost')
  .split(',')
  .map((host) => host.trim())
  .filter((host) => host.length > 0);

const app = express();

/**
 * Only the gateway reaches this server, and it replaces the forwarding headers it sends rather than passing a
 * caller's own through (`.claude/rules/gateway.md`). Trusting its host and scheme is what lets a page render
 * its own public URL — the canonical link and the structured data depend on it (`.claude/rules/seo-ssr.md`) —
 * rather than the internal address the request arrived on. No other forwarded header is trusted, and the
 * gateway sends none: this host has no use for a visitor's address.
 */
const angularApp = new AngularNodeAppEngine({
  allowedHosts,
  trustProxyHeaders: ['x-forwarded-host', 'x-forwarded-proto'],
});

/**
 * Liveness and readiness, the two probes every PantryCooks host answers (NF-04). This host renders public pages
 * and holds no state of its own, so readiness is liveness: it is ready when it is listening. The gateway polls
 * `/alive` and reports itself unready while this host does not answer
 * (`PantryCooks.ServiceDefaults`, `AddDownstreamHealthCheck`).
 *
 * No API route belongs here. The SSR host reads public data from the owning services' anonymous APIs and never
 * proxies for the browser (`.claude/rules/gateway.md`).
 */
for (const path of ['/alive', '/health']) {
  app.get(path, (_request, response) => {
    response.type('text/plain').send('Healthy');
  });
}

/**
 * The public read APIs this host renders from, by service discovery (RP.1.10). The AppHost's reference to a service
 * sets `services__<resource>__http__0`; the plain-HTTP endpoint, because this is a call inside the application's own
 * network and Node does not trust the development certificate. A service with no reference is null, and the page
 * that needs it says it could not load rather than calling anywhere else.
 */
function serviceOrigin(resource: string): string | null {
  const address = process.env[`services__${resource}__http__0`];
  if (!address) return null;
  try {
    return new URL(address).origin;
  } catch {
    return null;
  }
}

const recipesApiOrigin = serviceOrigin('recipes-api');
const searchApiOrigin = serviceOrigin('search-api');
const communityApiOrigin = serviceOrigin('community-api');
const editorialApiOrigin = serviceOrigin('editorial-api');
const commerceApiOrigin = serviceOrigin('commerce-api');

/**
 * The one origin every canonical URL is written on (RP.1.12, PC-171): `SSR_CANONICAL_ORIGIN`, which the AppHost sets
 * from `Seo:CanonicalOrigin`. An origin that is not an absolute http(s) URL is ignored, as if unset, and a page then
 * uses the address it was asked on.
 */
function configuredOrigin(value: string | undefined): string | null {
  if (!value) return null;
  try {
    const url = new URL(value);
    return url.protocol === 'https:' || url.protocol === 'http:' ? url.origin : null;
  } catch {
    return null;
  }
}

const canonicalOrigin = configuredOrigin(process.env['SSR_CANONICAL_ORIGIN']);

/** Whether search engines may index this deployment: opt-in, `SSR_INDEXING=allow` (RP.1.12, PC-172). */
const indexing = process.env['SSR_INDEXING'] === 'allow';

/**
 * The origin a crawler file is written on: the canonical one, or the request's own, taken from the gateway's
 * forwarded host and scheme as Angular takes them for a page. These routes answer outside Angular, so they repeat its
 * host check: a host that is not allowed gets nothing, and a forged `Host` never reaches a sitemap.
 */
function crawlerOrigin(request: express.Request): string | null {
  if (canonicalOrigin) return canonicalOrigin;
  const forwardedHost = request.headers['x-forwarded-host'];
  const host = (typeof forwardedHost === 'string' ? forwardedHost : request.headers.host)?.split(',')[0]?.trim();
  if (!host) return null;
  let hostname: string;
  try {
    hostname = new URL(`http://${host}`).hostname;
  } catch {
    return null;
  }
  const allowed = allowedHosts.some((pattern) =>
    pattern.startsWith('*.') ? hostname.endsWith(pattern.slice(1)) : hostname === pattern,
  );
  if (!allowed) return null;
  const forwardedProto = request.headers['x-forwarded-proto'];
  const scheme = typeof forwardedProto === 'string' && forwardedProto.trim() === 'https' ? 'https' : request.protocol;
  return `${scheme === 'https' ? 'https' : 'http'}://${host}`;
}

/**
 * While indexing is off, every answer says so in a header as well as in robots.txt (RP.1.12, PC-172, the review):
 * robots.txt stops a crawler fetching a page, not listing one it found linked from elsewhere, and `X-Robots-Tag:
 * noindex` is what keeps a staging page out of an index even then.
 */
if (!indexing) {
  app.use((_request, response, next) => {
    response.set('X-Robots-Tag', 'noindex');
    next();
  });
}

/**
 * A public URL in its clean form (RP.1.12, PC-173): a 301 from a trailing slash or a recipe slug in capitals to the
 * one address the page is indexed under. Always a path on this site.
 */
app.use((request, response, next) => {
  if (request.method !== 'GET' && request.method !== 'HEAD') return next();
  const query = request.originalUrl.indexOf('?');
  const target = cleanPublicPath(request.path, query >= 0 ? request.originalUrl.slice(query) : '');
  return target ? response.redirect(301, target) : next();
});

/** How long a crawler file may be kept by anyone: the same for every visitor, so shared caches may hold it. */
const CRAWLER_FILE_CACHE = 'public, max-age=3600';

app.get('/robots.txt', (request, response) => {
  const origin = crawlerOrigin(request);
  if (!origin) return void response.status(400).type('text/plain').send('Unknown host.');
  response.set('Cache-Control', CRAWLER_FILE_CACHE).type('text/plain').send(robotsTxt(indexing, origin));
});

/** How long a read of Recipes' sitemap may take before this host says it is unavailable, as a page's read does. */
const SITEMAP_READ_TIMEOUT_MS = 3000;

/**
 * Recipes' good sitemap answers, kept for ten minutes, so crawlers fetching the index and then every page do not
 * each cost Recipes a count and a seek per page (the review). Only a decoded answer is kept, never a failure, and the
 * keys are the few sitemap paths Recipes answers, bounded besides.
 */
const SITEMAP_CACHE_MS = 10 * 60 * 1000;
const SITEMAP_CACHE_MAX = 512;
const sitemapCache = new Map<string, { readonly until: number; readonly value: unknown }>();

/** Recipes' answer for a sitemap path: the decoded body, `'not-found'`, or null for no usable answer. */
async function readRecipesSitemap<T>(
  path: string,
  decode: (body: unknown) => T | null,
): Promise<T | 'not-found' | null> {
  const kept = sitemapCache.get(path);
  if (kept && kept.until > Date.now()) return kept.value as T;
  if (!recipesApiOrigin) return null;
  try {
    const answer = await fetch(`${recipesApiOrigin}${path}`, {
      headers: { accept: 'application/json' },
      signal: AbortSignal.timeout(SITEMAP_READ_TIMEOUT_MS),
    });
    if (answer.status === 404) return 'not-found';
    if (!answer.ok) return null;
    const value = decode(await answer.json());
    if (value !== null) {
      if (sitemapCache.size >= SITEMAP_CACHE_MAX) sitemapCache.clear();
      sitemapCache.set(path, { until: Date.now() + SITEMAP_CACHE_MS, value });
    }
    return value;
  } catch {
    return null;
  }
}

/**
 * Every category hub, read from Search for the pages sitemap (RP.1.18), kept for the same ten minutes as Recipes'
 * answers. A failure is never kept, and a hub with no recipes is left out by the sitemap itself.
 */
async function readHubs(): Promise<SitemapHub[] | null> {
  const path = '/api/v1/search/hubs';
  const kept = sitemapCache.get(path);
  if (kept && kept.until > Date.now()) return kept.value as SitemapHub[];
  if (!searchApiOrigin) return null;
  try {
    const answer = await fetch(`${searchApiOrigin}${path}`, {
      headers: { accept: 'application/json' },
      signal: AbortSignal.timeout(SITEMAP_READ_TIMEOUT_MS),
    });
    if (!answer.ok) return null;
    const hubs = decodeSitemapHubs(await answer.json());
    if (hubs !== null) {
      if (sitemapCache.size >= SITEMAP_CACHE_MAX) sitemapCache.clear();
      sitemapCache.set(path, { until: Date.now() + SITEMAP_CACHE_MS, value: hubs });
    }
    return hubs;
  } catch {
    return null;
  }
}

/**
 * Every published article, read from Editorial for the articles sitemap (ED-02, RP.4.4), kept for the same ten
 * minutes as Recipes' answers. A failure is never kept.
 */
async function readArticles(): Promise<ArticleSitemap | null> {
  const path = '/api/v1/sitemaps/articles';
  const kept = sitemapCache.get(path);
  if (kept && kept.until > Date.now()) return kept.value as ArticleSitemap;
  if (!editorialApiOrigin) return null;
  try {
    const answer = await fetch(`${editorialApiOrigin}${path}`, {
      headers: { accept: 'application/json' },
      signal: AbortSignal.timeout(SITEMAP_READ_TIMEOUT_MS),
    });
    if (!answer.ok) return null;
    const articles = decodeArticleSitemap(await answer.json());
    if (articles !== null) {
      if (sitemapCache.size >= SITEMAP_CACHE_MAX) sitemapCache.clear();
      sitemapCache.set(path, { until: Date.now() + SITEMAP_CACHE_MS, value: articles });
    }
    return articles;
  } catch {
    return null;
  }
}

/**
 * A crawler file Recipes could not answer for is a 503 with `Retry-After`, never an empty sitemap: an empty one would
 * tell a crawler the site's recipes are gone.
 */
function unavailable(response: express.Response): void {
  response.status(503).set('Retry-After', '120').type('text/plain').send('The sitemap is not available just now.');
}

function noSuchSitemap(response: express.Response): void {
  response.status(404).type('text/plain').send('No such sitemap.');
}

function sendXml(response: express.Response, body: string): void {
  response.set('Cache-Control', CRAWLER_FILE_CACHE).type('application/xml').send(body);
}

/**
 * The sitemap index and its files. While indexing is off they are not there at all: a deployment that asks crawlers
 * to stay out does not hand them a list of its pages (PC-172, the review).
 */
app.get('/sitemap.xml', async (request, response) => {
  if (!indexing) return noSuchSitemap(response);
  const origin = crawlerOrigin(request);
  if (!origin) return void response.status(400).type('text/plain').send('Unknown host.');
  const index = await readRecipesSitemap('/api/v1/sitemaps/recipes', decodeRecipeSitemapIndex);
  if (index === null || index === 'not-found') return unavailable(response);

  // Editorial not answering costs the articles file its place in the index, not the whole index: naming a file this
  // host would then answer 503 for would send a crawler to a dead end, and the recipes are the bulk of the site.
  sendXml(response, sitemapIndexXml(origin, index, await readArticles()));
});

app.get('/sitemaps/:file', async (request, response) => {
  if (!indexing) return noSuchSitemap(response);
  const origin = crawlerOrigin(request);
  if (!origin) return void response.status(400).type('text/plain').send('Unknown host.');
  if (request.params.file === 'pages.xml') {
    // The hubs are Search's (RP.1.18). A Search that did not answer is a 503 like Recipes': a pages sitemap with
    // the hubs missing would tell a crawler the categories are gone.
    const hubs = await readHubs();
    if (hubs === null) return unavailable(response);
    return sendXml(response, pagesSitemapXml(origin, hubs));
  }
  if (request.params.file === 'articles.xml') {
    // The articles are Editorial's (ED-02, RP.4.4). An Editorial that did not answer is a 503 like Recipes': an
    // empty articles sitemap would tell a crawler the site's articles are gone.
    const articles = await readArticles();
    if (articles === null) return unavailable(response);
    return sendXml(response, articlesSitemapXml(origin, articles));
  }
  // Any other name under /sitemaps/ is a sitemap that does not exist, not a page for Angular to render.
  const page = recipeSitemapPageOf(request.params.file);
  if (page === null) return noSuchSitemap(response);
  const read = await readRecipesSitemap(`/api/v1/sitemaps/recipes/${page}`, (body) =>
    decodeRecipeSitemapPage(body, page),
  );
  if (read === 'not-found') return noSuchSitemap(response);
  if (read === null) return unavailable(response);
  sendXml(response, recipesSitemapXml(origin, read));
});

/**
 * Serve static files from /browser
 */
app.use(
  express.static(browserDistFolder, {
    maxAge: '1y',
    index: false,
    redirect: false,
  }),
);

/**
 * The header the gateway sends this response's CSP nonce in (`DocumentNonce` in ServiceDefaults). The gateway
 * replaces whatever a visitor sent there and names the same value in the response's policy, so the page's inline
 * styles and its event-replay script run and nothing else inline does.
 */
const NONCE_HEADER = 'x-pantrycooks-csp-nonce';

const WELL_FORMED_NONCE = /^[A-Za-z0-9+/]{22}==$/;

/**
 * Handle all other requests by rendering the Angular application, with this response's nonce: the gateway's, or —
 * when this host is reached directly in development, where no policy is sent — one of its own.
 */
app.use((req, res, next) => {
  const sent = req.headers[NONCE_HEADER];
  const cspNonce = typeof sent === 'string' && WELL_FORMED_NONCE.test(sent) ? sent : randomBytes(16).toString('base64');
  const context: PageRequestContext = {
    cspNonce,
    recipesApiOrigin,
    searchApiOrigin,
    communityApiOrigin,
    editorialApiOrigin,
    commerceApiOrigin,
    canonicalOrigin,
  };
  angularApp
    .handle(req, context)
    .then((response) => (response ? writeResponseToNodeResponse(response, res) : next()))
    .catch(next);
});

/**
 * Start the server if this module is the main entry point, or it is ran via PM2.
 * The server listens on the port defined by the `PORT` environment variable, or defaults to 4000.
 */
if (isMainModule(import.meta.url) || process.env['pm_id']) {
  const port = process.env['PORT'] || 4000;
  app.listen(port, (error) => {
    if (error) {
      throw error;
    }

    console.log(`Node Express server listening on http://localhost:${port}`);
  });
}

/**
 * Request handler used by the Angular CLI (for dev-server and during build) or Firebase Cloud Functions.
 */
export const reqHandler = createNodeRequestHandler(app);
