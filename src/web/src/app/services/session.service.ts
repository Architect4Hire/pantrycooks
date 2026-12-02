import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';

import { Outcome, decodeSession, decodeSignIn } from '../models/account.models';
import { AntiforgeryService } from './antiforgery.service';
import { anyBody, call } from './gateway-call';

export type SessionState =
  | { readonly status: 'checking' }
  | { readonly status: 'signed-out' }
  | { readonly status: 'signed-in'; readonly displayName: string }
  /** The check itself failed: the page cannot say either way, and says so. */
  | { readonly status: 'degraded' };

/**
 * The browser's view of its session: signed in as a name, or not. The session itself is the gateway's — an
 * `HttpOnly` cookie over a ticket kept on the server — and this is the only code that calls its routes. The page
 * never sees a token, an id or a stamp (`.claude/rules/auth.md`, "Browser session"). Ported from CreatorPantry's
 * `AuthService`.
 */
@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly http = inject(HttpClient);
  private readonly antiforgery = inject(AntiforgeryService);

  private readonly state = signal<SessionState>({ status: 'checking' });
  readonly session = this.state.asReadonly();

  private inFlight: Promise<void> | null = null;
  private generation = 0;

  /**
   * Checks the session once; guards call it together safely. A degraded answer is asked again next time, since a
   * network blip is not an answer.
   */
  ensureChecked(): Promise<void> {
    if (this.inFlight) return this.inFlight;
    const status = this.state().status;
    return status === 'checking' || status === 'degraded' ? this.refresh() : Promise.resolve();
  }

  /** Asks the gateway again. The newest check wins, whichever answers first. */
  async refresh(): Promise<void> {
    const generation = ++this.generation;
    const request = (async () => {
      const answer = await call(this.http.get<unknown>('/bff/session'), decodeSession);
      if (generation !== this.generation) return;
      this.state.set(
        !answer.ok
          ? { status: 'degraded' }
          : answer.value.authenticated
            ? { status: 'signed-in', displayName: answer.value.displayName ?? '' }
            : { status: 'signed-out' },
      );
    })();

    this.inFlight = request;
    try {
      await request;
    } finally {
      if (this.inFlight === request) this.inFlight = null;
    }
  }

  async signIn(email: string, password: string): Promise<Outcome<void>> {
    const answer = await call(this.http.post<unknown>('/bff/sign-in', { email, password }), decodeSignIn);
    if (!answer.ok) return answer;

    // The request token is bound to who the session is; the sign-in hands over the new one.
    this.antiforgery.setToken(answer.value.requestToken);
    this.generation++;
    this.state.set({ status: 'signed-in', displayName: answer.value.displayName });
    return { ok: true, value: undefined };
  }

  /** Signs out. Whatever the gateway answers, this page then treats itself as signed out. */
  async signOut(): Promise<void> {
    await call(this.http.post<unknown>('/bff/sign-out', {}), anyBody);
    this.signedOutElsewhere();
  }

  /** The session ended on the server (a password changed, a reset); the page follows without asking. */
  signedOutElsewhere(): void {
    this.antiforgery.invalidate();
    this.generation++;
    this.state.set({ status: 'signed-out' });
  }
}
