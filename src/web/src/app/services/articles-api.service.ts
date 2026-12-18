import { isPlatformServer } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { PublicArticle, decodePublicArticle } from '../models/article.models';
import { call } from './gateway-call';
import { BROWSER_REVIEWS_TIMEOUT_MS, SERVER_REVIEWS_TIMEOUT_MS } from './reviews-api.service';

/**
 * An article's public page (ED-02, RP.4.4): its title, its standfirst, the names under it, and the blocks it is
 * built from.
 *
 * It runs on the server when the page renders — directly at the origin `server.ts` found by service discovery, with
 * no token, because the route is anonymous and the SSR host never acts as anyone (`.claude/rules/auth.md`) — and in
 * the browser through the gateway, like every other read.
 *
 * The **cards** for the recipes it embeds are Search's (`SearchApiService.cards`), read beside this one.
 */
@Injectable({ providedIn: 'root' })
export class ArticlesApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  /** The article whose published page is read at that address. */
  getArticle(slug: string): Promise<Outcome<PublicArticle>> {
    const path = `/api/v1/articles/${encodeURIComponent(slug)}`;

    if (!this.server) {
      return call(
        this.http.get<unknown>(path, { transferCache: false }).pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
        decodePublicArticle,
      );
    }

    const origin = this.context?.editorialApiOrigin;
    if (!origin) return Promise.resolve({ ok: false, problem: NO_ANSWER });

    return call(
      this.http.get<unknown>(`${origin}${path}`, { transferCache: false }).pipe(timeout(SERVER_REVIEWS_TIMEOUT_MS)),
      decodePublicArticle,
    );
  }
}
