import { isPlatformServer } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { AdPage, AdSlot, decodeAdSlots } from '../models/ad.models';
import { call } from './gateway-call';

/**
 * How long a page waits to be told its ad slots, on the server and in the browser: a third of what it gives a part of the
 * page somebody came for. Commerce answers from configuration, so one that takes longer is in trouble.
 */
export const AD_READ_TIMEOUT_MS = 1000;

/**
 * Commerce's public read of a page's ad slots (MN-01, RP.4.7): asked which kind of page this is, and nothing about the
 * page or its reader. Read before the page renders, so the space each slot takes is in the server's HTML. A Commerce that
 * did not answer is a page without ads.
 */
@Injectable({ providedIn: 'root' })
export class AdsApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  slots(page: AdPage): Promise<Outcome<readonly AdSlot[]>> {
    const origin = this.server ? this.context?.commerceApiOrigin : '';
    if (origin === null || origin === undefined) return Promise.resolve({ ok: false, problem: NO_ANSWER });
    return call(
      this.http
        .get<unknown>(`${origin}/api/v1/ads/slots`, {
          params: new HttpParams().set('page', page),
          transferCache: false,
        })
        .pipe(timeout(AD_READ_TIMEOUT_MS)),
      decodeAdSlots,
    );
  }
}
