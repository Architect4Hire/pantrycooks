/**
 * The SSR host's files for crawlers (RP.1.12, NF-06): `robots.txt`, the sitemap index and its sitemaps, and the
 * redirects that keep a public URL clean. Pure functions, so `server.ts` only reads and answers, and so a spec can
 * hold each to its format without a server.
 *
 * ```text
 * /robots.txt                 indexing on: what a crawler may fetch, and where the sitemap is; off: nothing
 * /sitemap.xml                index → pages.xml, articles.xml, /sitemaps/recipes-1.xml … recipes-N.xml
 * /sitemaps/pages.xml         the home page, the browse page and every category hub that has recipes
 * /sitemaps/articles.xml      every published article (ED-02, RP.4.4)
 * /sitemaps/recipes-{n}.xml   up to 50,000 recipes, each its canonical URL and its last change
 * ```
 */
import { HUB_KINDS, hubPath } from '../../models/hub.models';
import { canonicalUrl } from './canonical';

/** A file a sitemap index names, or a URL a sitemap lists, with its last change when one is known. */
export interface SitemapLocation {
  readonly loc: string;
  readonly lastmod?: string | null;
}

/** Recipes' answer for `GET /api/v1/sitemaps/recipes`: how its sitemap is paged (`RecipeSitemapIndexServiceModel`). */
export interface RecipeSitemapIndex {
  readonly pageSize: number;
  readonly pages: readonly { readonly page: number; readonly lastModified: string }[];
}

/** Recipes' answer for `GET /api/v1/sitemaps/recipes/{page}` (`RecipeSitemapPageServiceModel`). */
export interface RecipeSitemapPage {
  readonly page: number;
  readonly entries: readonly { readonly slug: string; readonly lastModified: string }[];
}

/** The most URLs one sitemap file may hold (sitemaps.org); Recipes never pages wider. */
export const SITEMAP_URL_LIMIT = 50_000;

/** Editorial's answer for `GET /api/v1/sitemaps/articles` (`ArticleSitemapServiceModel`). */
export interface ArticleSitemap {
  readonly entries: readonly { readonly slug: string; readonly lastModified: string }[];
}

/** One category hub in the pages sitemap (RP.1.18): its address and when its recipes last changed. */
export interface SitemapHub {
  /** Its kind, which is the first segment of its address. */
  readonly kind: string;
  readonly key: string;
  readonly recipeCount: number;
  readonly lastModified: string | null;
}

/** Paths the signed-in app, the APIs, the session and the showcase live at: never a crawler's business. */
export const DISALLOWED_PATHS: readonly string[] = ['/app/', '/api/', '/bff/', '/design-system'];

/**
 * `robots.txt` (PC-172). Indexing is opt-in: a host that has not turned it on asks every crawler to stay out
 * entirely, so a staging deployment is never indexed by accident. Turned on, a crawler may fetch every public page
 * and is told where the sitemap is, on the canonical origin.
 */
export function robotsTxt(indexing: boolean, origin: string): string {
  if (!indexing) return 'User-agent: *\nDisallow: /\n';
  return [
    'User-agent: *',
    ...DISALLOWED_PATHS.map((path) => `Disallow: ${path}`),
    '',
    `Sitemap: ${new URL('/sitemap.xml', `${origin}/`).href}`,
    '',
  ].join('\n');
}

/** The sitemap index: every sitemap file the site has, the pages' first. */
export function sitemapIndexXml(
  origin: string,
  recipes: RecipeSitemapIndex,
  articles: ArticleSitemap | null = null,
): string {
  const files: SitemapLocation[] = [
    { loc: new URL('/sitemaps/pages.xml', `${origin}/`).href },

    // Articles are one file: the desk publishes articles, not a million of them (ED-02, RP.4.4). It is named only
    // when Editorial answered at all — naming a file this host would then answer 503 for would send a crawler to a
    // dead end — and only when there is something in it, so a site with no articles has no empty file in its index.
    ...(articles && articles.entries.length > 0
      ? [
          {
            loc: new URL('/sitemaps/articles.xml', `${origin}/`).href,
            lastmod: articles.entries[0].lastModified,
          },
        ]
      : []),
    ...recipes.pages.map((page) => ({
      loc: new URL(`/sitemaps/recipes-${page.page}.xml`, `${origin}/`).href,
      lastmod: page.lastModified,
    })),
  ];
  return xml(
    'sitemapindex',
    files.map((file) => element('sitemap', file)),
  );
}

/**
 * Every published article (ED-02, RP.4.4, NF-06), each its canonical URL and when it last changed. An article the
 * desk has not published, or has archived, is not in Editorial's answer at all, so a sitemap lists published,
 * visible content only (`.claude/rules/seo-ssr.md`).
 */
export function articlesSitemapXml(origin: string, articles: ArticleSitemap): string {
  return urlSetXml(
    articles.entries.map((entry) => ({
      loc: canonicalUrl(`/articles/${entry.slug}`, origin),
      lastmod: entry.lastModified,
    })),
  );
}

/**
 * The sitemap of pages that are not records: the home page, the browse page and every category hub (RP.1.18).
 *
 * A hub with **no recipes** is left out: it is a page of its own copy and nothing else, which the hub itself asks
 * crawlers not to keep (PC-215). A sitemap lists what is worth indexing and nothing else
 * (`.claude/rules/seo-ssr.md`).
 */
export function pagesSitemapXml(origin: string, hubs: readonly SitemapHub[] = []): string {
  return urlSetXml([
    { loc: canonicalUrl('/', origin) },
    { loc: canonicalUrl('/browse', origin) },
    ...hubs
      .filter((hub) => hub.recipeCount > 0)
      .map((hub) => ({
        loc: canonicalUrl(hubPath(hub.kind, hub.key), origin),
        lastmod: hub.lastModified,
      })),
  ]);
}

/**
 * Every hub Search answered that this host can write a URL for, or null when the answer is not a hub list at all.
 *
 * **One hub it cannot use is left out, and is not a reason to refuse the file** (the review): a kind this host serves
 * no page for — a fourth kind a later Search adds — or a key no hub's address can carry would otherwise take the home
 * page and every other hub out of the sitemap for as long as Search kept answering it. A URL this host cannot render
 * is one a crawler must not be sent to; the rest of the sitemap is still true.
 *
 * Only a body that is not a hub list is null, which is what tells `server.ts` to answer 503 rather than write a
 * sitemap saying this site has no pages.
 */
/**
 * Editorial's answer for the articles sitemap (ED-02, RP.4.4). An entry whose address or instant this host cannot
 * read is left out rather than refusing the file: one unreadable row must not take every article out of the index.
 */
export function decodeArticleSitemap(body: unknown): ArticleSitemap | null {
  if (!isRecord(body) || !Array.isArray(body['entries'])) return null;

  const entries: { slug: string; lastModified: string }[] = [];
  for (const row of body['entries'] as unknown[]) {
    if (!isRecord(row) || typeof row['slug'] !== 'string' || !WELL_FORMED_SLUG.test(row['slug'])) continue;
    const lastModified = instant(row['lastModified']);
    if (!lastModified) continue;
    entries.push({ slug: row['slug'], lastModified });
  }

  return { entries };
}

export function decodeSitemapHubs(body: unknown): SitemapHub[] | null {
  if (!isRecord(body) || !Array.isArray(body['groups'])) return null;
  const hubs: SitemapHub[] = [];
  for (const group of body['groups'] as unknown[]) {
    if (!isRecord(group) || !Array.isArray(group['hubs'])) return null;
    for (const item of group['hubs'] as unknown[]) {
      if (!isRecord(item) || typeof item['kind'] !== 'string' || typeof item['key'] !== 'string') continue;
      if (!HUB_KINDS.includes(item['kind']) || !WELL_FORMED_SLUG.test(item['key'])) continue;
      if (typeof item['recipeCount'] !== 'number' || !Number.isInteger(item['recipeCount'])) continue;
      const given = item['lastModified'];
      const lastModified = given === null || given === undefined ? null : instant(given);
      if (given !== null && given !== undefined && !lastModified) continue;
      hubs.push({
        kind: item['kind'],
        key: item['key'],
        recipeCount: item['recipeCount'],
        lastModified,
      });
    }
  }
  return hubs;
}

/** One page of the recipes' sitemap: each recipe's canonical page, which is its current slug's. */
export function recipesSitemapXml(origin: string, page: RecipeSitemapPage): string {
  return urlSetXml(
    page.entries.map((entry) => ({
      loc: canonicalUrl(`/recipes/${encodeURIComponent(entry.slug)}`, origin),
      lastmod: entry.lastModified,
    })),
  );
}

/** A `<urlset>` of at most {@link SITEMAP_URL_LIMIT} URLs; more is refused rather than written into a file a crawler rejects. */
export function urlSetXml(urls: readonly SitemapLocation[]): string {
  if (urls.length > SITEMAP_URL_LIMIT) throw new RangeError(`A sitemap holds at most ${SITEMAP_URL_LIMIT} URLs.`);
  return xml(
    'urlset',
    urls.map((url) => element('url', url)),
  );
}

/** `recipes-3.xml` → 3; anything else, a page below 1 included, → null. */
export function recipeSitemapPageOf(file: string): number | null {
  const match = /^recipes-([1-9][0-9]{0,8})\.xml$/.exec(file);
  return match ? Number(match[1]) : null;
}

/**
 * Recipes' sitemap index as it answered, or null for anything this host cannot trust: a page size above what one
 * file may hold, or pages that are not numbered 1 to n in order.
 */
export function decodeRecipeSitemapIndex(body: unknown): RecipeSitemapIndex | null {
  if (!isRecord(body) || !isPageNumber(body['pageSize']) || !Array.isArray(body['pages'])) return null;
  if (body['pageSize'] > SITEMAP_URL_LIMIT) return null;
  const pages: { page: number; lastModified: string }[] = [];
  for (const item of body['pages'] as unknown[]) {
    if (!isRecord(item) || item['page'] !== pages.length + 1) return null;
    const lastModified = instant(item['lastModified']);
    if (!lastModified) return null;
    pages.push({ page: pages.length + 1, lastModified });
  }
  return { pageSize: body['pageSize'], pages };
}

/** Page `asked` of Recipes' sitemap as it answered, or null for anything this host cannot trust, another page included. */
export function decodeRecipeSitemapPage(body: unknown, asked: number): RecipeSitemapPage | null {
  if (!isRecord(body) || body['page'] !== asked || !Array.isArray(body['entries'])) return null;
  const entries = body['entries'] as unknown[];
  if (entries.length > SITEMAP_URL_LIMIT) return null;
  const decoded: { slug: string; lastModified: string }[] = [];
  for (const item of entries) {
    if (!isRecord(item) || typeof item['slug'] !== 'string' || !WELL_FORMED_SLUG.test(item['slug'])) return null;
    const lastModified = instant(item['lastModified']);
    if (!lastModified) return null;
    decoded.push({ slug: item['slug'], lastModified });
  }
  return { page: asked, entries: decoded };
}

/**
 * Where a public URL that is not in its clean form should be sent, with a 301, or null when it is clean (PC-173):
 *
 * - a trailing slash comes off (`/recipes/traybake/` → `/recipes/traybake`), except on the home page;
 * - a recipe's slug is lower case, so `/recipes/Traybake` → `/recipes/traybake`, which then answers or 404s as any
 *   slug does, and a hub's key (RP.1.18), a contributor's address (ED-09, RP.4.3) and an article's (ED-02, RP.4.4)
 *   the same way;
 * - the query string is kept, so a redirect loses nothing the visitor sent.
 *
 * The answer is always a path on this site. A browser reads a backslash in a URL as a slash, so every backslash
 * becomes one, and leading slashes then collapse to one: neither `//elsewhere.example/` nor `/\elsewhere.example/`
 * can become a redirect to another host (the review).
 */
export function cleanPublicPath(path: string, search = ''): string | null {
  let clean = `/${path.replace(/\\/g, '/').replace(/^\/+/, '')}`;
  if (clean.length > 1) clean = clean.replace(/\/+$/, '') || '/';
  if (clean.startsWith('/recipes/')) clean = `/recipes/${clean.slice('/recipes/'.length).toLowerCase()}`;

  // A hub's key is lower case too (RP.1.18): `/cuisines/Italian` → `/cuisines/italian`, which then answers or 404s
  // as any key does. One address per hub, so a capitalised link is never a second page of the same recipes.
  for (const kind of HUB_KINDS) {
    const prefix = `/${kind}/`;
    if (clean.startsWith(prefix)) clean = `${prefix}${clean.slice(prefix.length).toLowerCase()}`;
  }

  // And a contributor's address (ED-09, RP.4.3), for the same reason: Editorial holds every slug lower case and
  // refuses a capital outright, so without this a capitalised link to a byline's page would 404 where a capitalised
  // link to a recipe redirects.
  if (clean.startsWith('/contributors/')) {
    clean = `/contributors/${clean.slice('/contributors/'.length).toLowerCase()}`;
  }

  // And an article's (ED-02, RP.4.4), for the same reason: one address per article, so a capitalised link is never a
  // second page of the same words.
  if (clean.startsWith('/articles/')) {
    clean = `/articles/${clean.slice('/articles/'.length).toLowerCase()}`;
  }

  return clean === path ? null : `${clean}${search}`;
}

/** A slug as Recipes writes them (`RecipeSlugs`): lower-case ASCII letters, digits and single inner hyphens. */
const WELL_FORMED_SLUG = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;

function xml(root: 'urlset' | 'sitemapindex', children: readonly string[]): string {
  return [
    '<?xml version="1.0" encoding="UTF-8"?>',
    `<${root} xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">`,
    ...children,
    `</${root}>`,
    '',
  ].join('\n');
}

function element(name: 'url' | 'sitemap', location: SitemapLocation): string {
  const lastmod = location.lastmod ? `<lastmod>${escapeXml(location.lastmod)}</lastmod>` : '';
  return `  <${name}><loc>${escapeXml(location.loc)}</loc>${lastmod}</${name}>`;
}

/** The five characters XML gives a meaning to, as entities. */
export function escapeXml(text: string): string {
  return text
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&apos;');
}

/** An instant the server answered, written back as UTC ISO 8601, which a sitemap's `lastmod` accepts. */
function instant(value: unknown): string | null {
  if (typeof value !== 'string') return null;
  const time = Date.parse(value);
  return Number.isNaN(time) ? null : new Date(time).toISOString();
}

function isPageNumber(value: unknown): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= 1;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}
