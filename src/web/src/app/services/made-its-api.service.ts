import { isPlatformServer } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { MyMadeIt, RecipeMadeIts, decodeMyMadeIt, decodeRecipeMadeIts } from '../models/made-it.models';
import { call } from './gateway-call';
import { BROWSER_REVIEWS_TIMEOUT_MS, SERVER_REVIEWS_TIMEOUT_MS } from './reviews-api.service';

/** How many check-ins one page of the recipe page's gallery holds. */
export const MADE_ITS_PAGE_SIZE = 6;

/**
 * Community's "I made it" check-ins (CM-04, RP.3.8).
 *
 * The public read runs on the server when the recipe page renders — directly at the origin `server.ts` found by
 * service discovery, with no token, because the route is anonymous and the SSR host never acts as anyone
 * (`.claude/rules/auth.md`) — and in the browser through the gateway, like every other read. It shares the reviews'
 * timeouts: both are sections of the same page, and the recipe is its one required read.
 *
 * The account's own check-in is **only ever** read and written in the browser, through the gateway: the SSR host has
 * no session and nothing personal is rendered on the server (`.claude/rules/seo-ssr.md`).
 */
@Injectable({ providedIn: 'root' })
export class MadeItsApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  /** One recipe's figures and a page of its gallery. */
  getMadeIts(recipeId: string, cursor: string | null = null): Promise<Outcome<RecipeMadeIts>> {
    const query = cursor === null ? '' : `&cursor=${encodeURIComponent(cursor)}`;
    const path = `/api/v1/made-its?recipe=${encodeURIComponent(recipeId)}&limit=${MADE_ITS_PAGE_SIZE}${query}`;

    if (!this.server) {
      return call(
        this.http.get<unknown>(path, { transferCache: false }).pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
        decodeRecipeMadeIts,
      );
    }

    const origin = this.context?.communityApiOrigin;
    if (!origin) return Promise.resolve({ ok: false, problem: NO_ANSWER });

    return call(
      this.http.get<unknown>(`${origin}${path}`, { transferCache: false }).pipe(timeout(SERVER_REVIEWS_TIMEOUT_MS)),
      decodeRecipeMadeIts,
    );
  }

  /** This account's own check-in of one recipe for today. The browser only: the server has no session to ask about. */
  getMyMadeIt(recipeId: string): Promise<Outcome<MyMadeIt>> {
    return call(
      this.http
        .get<unknown>(`/api/v1/me/made-its/${encodeURIComponent(recipeId)}`, { transferCache: false })
        .pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
      decodeMyMadeIt,
    );
  }

  /**
   * Replaces this account's check-in of one recipe for today. One per account per recipe per day, so the replace is
   * the operation: sending it twice leaves the same state.
   */
  writeMyMadeIt(recipeId: string, note: string | null, photoAssetIds: readonly string[]): Promise<Outcome<MyMadeIt>> {
    return call(
      this.http
        .put<unknown>(`/api/v1/me/made-its/${encodeURIComponent(recipeId)}`, { note, photoAssetIds })
        .pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
      decodeMyMadeIt,
    );
  }
}
