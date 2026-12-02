import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { decodeRequestToken } from '../models/account.models';

/** The gateway's route that hands the page a request token, bound to whoever the session says is signing in. */
export const ANTIFORGERY_PATH = '/bff/antiforgery';

/**
 * The request token every unsafe call to the gateway carries in `X-XSRF-TOKEN` (`.claude/rules/auth.md`, "Browser
 * session"). The gateway's antiforgery cookie is `HttpOnly`, so the token is read from the answer's body, never from
 * a cookie, and held in memory only: never in storage, never in a URL.
 */
@Injectable({ providedIn: 'root' })
export class AntiforgeryService {
  private readonly http = inject(HttpClient);
  private token: Promise<string> | null = null;

  /** The token held, or a fresh one. A failed fetch is not remembered, so the next call tries again. */
  getToken(): Promise<string> {
    this.token ??= this.fetch().catch((error: unknown) => {
      this.token = null;
      throw error;
    });
    return this.token;
  }

  /** A token that came with another answer (a sign-in), so no fetch is needed. */
  setToken(token: string): void {
    this.token = Promise.resolve(token);
  }

  /** Forget the token: who it was bound to has changed, or the gateway refused it. */
  invalidate(): void {
    this.token = null;
  }

  private async fetch(): Promise<string> {
    const token = decodeRequestToken(await firstValueFrom(this.http.get<unknown>(ANTIFORGERY_PATH)));
    if (!token) throw new Error('The antiforgery answer was malformed.');
    return token;
  }
}
