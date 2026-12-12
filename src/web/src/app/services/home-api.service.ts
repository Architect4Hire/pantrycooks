import { isPlatformServer } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { HomeFeed, decodeHomeFeed } from '../models/home.models';
import { BROWSER_READ_TIMEOUT_MS, SERVER_READ_TIMEOUT_MS } from './recipes-api.service';
import { call } from './gateway-call';

/**
 * Search's home feed (RP.1.17), for the home page. On the server it calls Search directly, at the origin `server.ts`
 * found by service discovery, with no token: the route is `[AllowAnonymous]` and the SSR host never acts as anyone
 * (`.claude/rules/auth.md`). In the browser it calls the gateway, which is the only way the visitor's own first row
 * can be asked for at all.
 *
 * Neither answer goes into Angular's HTTP transfer cache: the page hands its decoded outcome to the browser itself,
 * as the recipe and search pages do (PC-157).
 */
@Injectable({ providedIn: 'root' })
export class HomeApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  /**
   * The feed's rows.
   *
   * @param forYou Whether to ask for the visitor's own first row. Only the browser may: the server-rendered page
   * says nothing personal, and the gateway is what carries who is asking (`.claude/rules/seo-ssr.md`).
   */
  feed(forYou = false): Promise<Outcome<HomeFeed>> {
    const path = '/api/v1/search/home';
    const params = forYou ? new HttpParams().set('forYou', 'true') : new HttpParams();

    if (!this.server) {
      return call(
        this.http.get<unknown>(path, { params, transferCache: false }).pipe(timeout(BROWSER_READ_TIMEOUT_MS)),
        decodeHomeFeed,
      );
    }

    const origin = this.context?.searchApiOrigin;
    if (!origin) return Promise.resolve({ ok: false, problem: NO_ANSWER });
    return call(
      this.http.get<unknown>(`${origin}${path}`, { transferCache: false }).pipe(timeout(SERVER_READ_TIMEOUT_MS)),
      decodeHomeFeed,
    );
  }
}
