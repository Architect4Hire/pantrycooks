import { DOCUMENT } from '@angular/common';
import { REQUEST, inject } from '@angular/core';

/**
 * The page's own public origin — `https://pantrycooks.example` — for the absolute URLs a canonical link, Open Graph
 * and structured data need (`.claude/rules/seo-ssr.md`). On the server it is the request's, whose host and scheme
 * `server.ts` takes from the gateway's forwarded headers and nothing else, and whose host Angular has already checked
 * against `SSR_ALLOWED_HOSTS`; in the browser it is the window's. Called in an injection context.
 */
export function injectPublicOrigin(): string {
  const request = inject(REQUEST, { optional: true });
  if (request) return new URL(request.url).origin;
  return inject(DOCUMENT).location?.origin ?? '';
}
