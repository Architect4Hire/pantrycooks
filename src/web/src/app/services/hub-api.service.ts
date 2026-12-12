import { isPlatformServer } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { HubDirectory, RecipeHub, decodeHubDirectory, decodeRecipeHub } from '../models/hub.models';
import { BROWSER_READ_TIMEOUT_MS, SERVER_READ_TIMEOUT_MS } from './recipes-api.service';
import { call } from './gateway-call';

/**
 * Search's hub reads (RP.1.18), for the hub pages and the browse page. On the server it calls Search directly, at the
 * origin `server.ts` found by service discovery, with no token: both routes are `[AllowAnonymous]` and the SSR host
 * never acts as anyone (`.claude/rules/auth.md`). In the browser it calls the gateway.
 *
 * Neither answer goes into Angular's HTTP transfer cache: the page hands its decoded outcome to the browser itself,
 * as the recipe, search and home pages do (PC-157).
 */
@Injectable({ providedIn: 'root' })
export class HubApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  /** One hub, by its kind and its key — the two segments of its own address. */
  hub(kind: string, key: string): Promise<Outcome<RecipeHub>> {
    return this.read(`/api/v1/search/hubs/${encodeURIComponent(kind)}/${encodeURIComponent(key)}`, decodeRecipeHub);
  }

  /** Every hub there is: the browse page's list, and what the sitemap is written from. */
  directory(): Promise<Outcome<HubDirectory>> {
    return this.read('/api/v1/search/hubs', decodeHubDirectory);
  }

  private read<T>(path: string, decode: (body: unknown) => T | null): Promise<Outcome<T>> {
    if (!this.server) {
      return call(
        this.http.get<unknown>(path, { transferCache: false }).pipe(timeout(BROWSER_READ_TIMEOUT_MS)),
        decode,
      );
    }

    const origin = this.context?.searchApiOrigin;
    if (!origin) return Promise.resolve({ ok: false, problem: NO_ANSWER });
    return call(
      this.http.get<unknown>(`${origin}${path}`, { transferCache: false }).pipe(timeout(SERVER_READ_TIMEOUT_MS)),
      decode,
    );
  }
}
