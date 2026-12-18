import { isPlatformServer } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { PublicContributor, decodePublicContributor } from '../models/contributor.models';
import { BROWSER_REVIEWS_TIMEOUT_MS, SERVER_REVIEWS_TIMEOUT_MS } from './reviews-api.service';
import { call } from './gateway-call';

/**
 * A contributor's public page (ED-09, RP.4.3): Editorial's one anonymous read, and what a byline links to.
 *
 * It runs on the server when the page renders — directly at the origin `server.ts` found by service discovery, with
 * no token, because the route is anonymous and the SSR host never acts as anyone (`.claude/rules/auth.md`) — and in
 * the browser through the gateway, like every other read. It shares the public reads' timeouts, because it is read
 * the same way a recipe's reviews and a cook's profile are.
 *
 * The desk's own contributors are `EditorialApiService`'s, through the gateway and never on the server: the SSR host
 * has no session.
 */
@Injectable({ providedIn: 'root' })
export class ContributorsApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  /** The contributor whose published page is read at that address. */
  getContributor(slug: string): Promise<Outcome<PublicContributor>> {
    const path = `/api/v1/contributors/${encodeURIComponent(slug)}`;

    if (!this.server) {
      return call(
        this.http.get<unknown>(path, { transferCache: false }).pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
        decodePublicContributor,
      );
    }

    const origin = this.context?.editorialApiOrigin;
    if (!origin) return Promise.resolve({ ok: false, problem: NO_ANSWER });

    return call(
      this.http.get<unknown>(`${origin}${path}`, { transferCache: false }).pipe(timeout(SERVER_REVIEWS_TIMEOUT_MS)),
      decodePublicContributor,
    );
  }
}
