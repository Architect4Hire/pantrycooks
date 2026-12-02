import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Account, Outcome, decodeAccount } from '../models/account.models';
import { anyBody, call } from './gateway-call';

const BASE = '/api/v1/account';

/**
 * Identity's account routes, through the gateway (RP.0.5). Every answer is an `Outcome`; a page shows a problem's
 * own words and puts a field's message on that field.
 */
@Injectable({ providedIn: 'root' })
export class AccountApiService {
  private readonly http = inject(HttpClient);

  /** Always the same answer for a valid request, whether or not the address has an account. */
  register(email: string, password: string, displayName: string): Promise<Outcome<true>> {
    return call(this.http.post<unknown>(`${BASE}/registrations`, { email, password, displayName }), anyBody);
  }

  confirmEmail(email: string, token: string): Promise<Outcome<true>> {
    return call(this.http.post<unknown>(`${BASE}/email-confirmations`, { email, token }), anyBody);
  }

  /** Sends an unconfirmed address another link; the same answer for any address. */
  resendConfirmation(email: string): Promise<Outcome<true>> {
    return call(this.http.post<unknown>(`${BASE}/email-confirmation-requests`, { email }), anyBody);
  }

  /** Sends a confirmed address a reset link; the same answer for any address. */
  requestPasswordReset(email: string): Promise<Outcome<true>> {
    return call(this.http.post<unknown>(`${BASE}/password-reset-requests`, { email }), anyBody);
  }

  resetPassword(email: string, token: string, newPassword: string): Promise<Outcome<true>> {
    return call(this.http.post<unknown>(`${BASE}/password-resets`, { email, token, newPassword }), anyBody);
  }

  /** Ends every session, this one included. */
  changePassword(currentPassword: string, newPassword: string): Promise<Outcome<true>> {
    return call(this.http.post<unknown>(`${BASE}/password-changes`, { currentPassword, newPassword }), anyBody);
  }

  getAccount(): Promise<Outcome<Account>> {
    return call(this.http.get<unknown>(BASE), decodeAccount);
  }
}
