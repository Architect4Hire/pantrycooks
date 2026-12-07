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
const WELL_FORMED_NONCE = /^[A-Za-z0-9+/]{22}==$/;

/**
 * Handle all other requests by rendering the Angular application, with this response's nonce: the gateway's, or —
 * when this host is reached directly in development, where no policy is sent — one of its own.
 */
app.use((req, res, next) => {
  const sent = req.headers[NONCE_HEADER];
  const cspNonce = typeof sent === 'string' && WELL_FORMED_NONCE.test(sent) ? sent : randomBytes(16).toString('base64');
  const context: PageRequestContext = { cspNonce, recipesApiOrigin };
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
