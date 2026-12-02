import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import { Consent, ConsentEdit, ConsentPolicy, decodeConsent, decodePolicy } from '../models/consent.models';
import { call } from './gateway-call';

const ROUTE = '/api/v1/me/consent';
const POLICY = '/api/v1/consent-policy';

/**
 * The signed-in account's privacy choices, through the gateway (RP.0.8). Both calls are to one path with no
 * query string: a privacy choice never travels in a URL (NF-09).
 */
@Injectable({ providedIn: 'root' })
export class ConsentApiService {
  private readonly http = inject(HttpClient);

  /** The policy's version and purposes. No session needed: the same answer for every visitor. */
  getPolicy(): Promise<Outcome<ConsentPolicy>> {
    return call(this.http.get<unknown>(POLICY), decodePolicy);
  }

  getConsent(): Promise<Outcome<Consent>> {
    return call(this.http.get<unknown>(ROUTE), decodeConsent);
  }

  /** Replaces every optional purpose's answer. One left out is refused, not read as a refusal. */
  saveConsent(edit: ConsentEdit): Promise<Outcome<Consent>> {
    return call(this.http.put<unknown>(ROUTE, edit), decodeConsent);
  }
}
