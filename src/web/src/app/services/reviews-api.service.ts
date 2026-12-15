import { isPlatformServer } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { MyReview, RecipeReviews, decodeMyReview, decodeRecipeReviews } from '../models/review.models';
import { call } from './gateway-call';

/**
 * How long the server waits for Community before the recipe page renders its reviews as a placeholder. Shorter than
 * the recipe's own read: the recipe is the page's one required read, and a section whose service is slow renders a
 * placeholder rather than failing the page (`.claude/rules/seo-ssr.md`, "Rendering").
 */
export const SERVER_REVIEWS_TIMEOUT_MS = 1500;

/** How long the browser waits. Longer than the server's: a phone on a slow network is not a failure. */
export const BROWSER_REVIEWS_TIMEOUT_MS = 10000;

/** How many reviews one page of the recipe page's list holds. */
export const REVIEWS_PAGE_SIZE = 10;

/**
 * Community's ratings and reviews (CM-03, RP.3.7).
 *
 * The public read runs on the server when the recipe page renders — directly at the origin `server.ts` found by
 * service discovery, with no token, because the route is anonymous and the SSR host never acts as anyone
 * (`.claude/rules/auth.md`) — and in the browser through the gateway, like every other read.
 *
 * The account's own rating is **only ever** read and written in the browser, through the gateway: the SSR host has no
 * session and nothing personal is rendered on the server (`.claude/rules/seo-ssr.md`).
 */
@Injectable({ providedIn: 'root' })
export class ReviewsApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  /** One recipe's figures and a page of its published reviews. */
  getReviews(recipeId: string, cursor: string | null = null): Promise<Outcome<RecipeReviews>> {
    const query = cursor === null ? '' : `&cursor=${encodeURIComponent(cursor)}`;
    const path = `/api/v1/reviews?recipe=${encodeURIComponent(recipeId)}&limit=${REVIEWS_PAGE_SIZE}${query}`;

    if (!this.server) {
      return call(
        this.http.get<unknown>(path, { transferCache: false }).pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
        decodeRecipeReviews,
      );
    }

    const origin = this.context?.communityApiOrigin;
    if (!origin) return Promise.resolve({ ok: false, problem: NO_ANSWER });

    return call(
      this.http.get<unknown>(`${origin}${path}`, { transferCache: false }).pipe(timeout(SERVER_REVIEWS_TIMEOUT_MS)),
      decodeRecipeReviews,
    );
  }

  /** This account's own rating of one recipe. The browser only: the server has no session to ask about. */
  getMyReview(recipeId: string): Promise<Outcome<MyReview>> {
    return call(
      this.http
        .get<unknown>(`/api/v1/me/reviews/${encodeURIComponent(recipeId)}`, { transferCache: false })
        .pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
      decodeMyReview,
    );
  }

  /**
   * Replaces this account's rating of one recipe. One per account per recipe, so the replace is the operation: sending
   * it twice leaves the same state.
   */
  writeMyReview(recipeId: string, stars: number, body: string | null): Promise<Outcome<MyReview>> {
    return call(
      this.http
        .put<unknown>(`/api/v1/me/reviews/${encodeURIComponent(recipeId)}`, { stars, body })
        .pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
      decodeMyReview,
    );
  }
}
