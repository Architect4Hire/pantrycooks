import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  AccountConsent,
  ConsentDecision,
  ConsentPolicy,
  ConsentSource,
  DataExport,
  decodeAccountConsent,
  decodeConsentPolicy,
  decodeDataExport,
  decodeDataExports,
} from '../models/consent.models';
import { anyBody, call } from './gateway-call';

/**
 * Identity's consent and data-rights routes, through the gateway (RP.0.8). The policy is read by anyone, signed in or
 * not; everything else acts for the session's account, which the gateway — never this page — names.
 */
@Injectable({ providedIn: 'root' })
export class ConsentApiService {
  private readonly http = inject(HttpClient);

  getPolicy(): Promise<Outcome<ConsentPolicy>> {
    return call(this.http.get<unknown>('/api/v1/account/consent-policy'), decodeConsentPolicy);
  }

  getConsent(): Promise<Outcome<AccountConsent>> {
    return call(this.http.get<unknown>('/api/v1/me/consent'), decodeAccountConsent);
  }

  /** Records decisions, each naming the version of the words the person was shown. */
  recordConsent(source: ConsentSource, decisions: readonly ConsentDecision[]): Promise<Outcome<AccountConsent>> {
    return call(this.http.put<unknown>('/api/v1/me/consent', { source, decisions }), decodeAccountConsent);
  }

  requestExport(): Promise<Outcome<DataExport>> {
    return call(this.http.post<unknown>('/api/v1/me/data-exports', {}), decodeDataExport);
  }

  listExports(): Promise<Outcome<DataExport[]>> {
    return call(this.http.get<unknown>('/api/v1/me/data-exports'), decodeDataExports);
  }

  /** Erases the account; the password is the confirmation. */
  deleteAccount(currentPassword: string): Promise<Outcome<true>> {
    return call(this.http.post<unknown>('/api/v1/account/deletions', { currentPassword }), anyBody);
  }
}
