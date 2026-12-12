import { DOCUMENT } from '@angular/common';
import { REQUEST, REQUEST_CONTEXT, TransferState, inject, makeStateKey } from '@angular/core';

import { PageRequestContext } from './csp-nonce';

/** Where the server leaves the origin it wrote the page's URLs on, so the browser writes the same ones. */
export const PUBLIC_ORIGIN_KEY = makeStateKey<string>('pc-public-origin');

/**
 * The page's public origin — `https://pantrycooks.com` — for the absolute URLs a canonical link, Open Graph,
 * structured data and a sitemap need (`.claude/rules/seo-ssr.md`). Called in an injection context.
 *
 * On the server it is the configured canonical origin (`SSR_CANONICAL_ORIGIN`, RP.1.12, PC-171) when there is one,
 * so a page asked for on `www.` or a second hostname still names one address; otherwise the request's, whose host and
 * scheme `server.ts` takes from the gateway's forwarded headers alone, and whose host Angular has already checked
 * against `SSR_ALLOWED_HOSTS`. The server hands its answer to the browser, which uses it rather than the window's,
 * so hydration rewrites the head with the same URLs; with no server before it (the signed-in app), the window's.
 */
export function injectPublicOrigin(): string {
  const transfer = inject(TransferState);
  const request = inject(REQUEST, { optional: true });
  if (request) {
    const context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;
    const origin = context?.canonicalOrigin || new URL(request.url).origin;
    transfer.set(PUBLIC_ORIGIN_KEY, origin);
    return origin;
  }
  return transfer.get(PUBLIC_ORIGIN_KEY, null) ?? inject(DOCUMENT).location?.origin ?? '';
}
