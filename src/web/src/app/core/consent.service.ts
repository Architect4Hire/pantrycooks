import { PLATFORM_ID, Injectable, computed, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';

import { Consent, ConsentEdit, ConsentPolicy, ConsentSource } from '../models/consent.models';
import { ConsentApiService } from '../services/consent-api.service';
import { SessionService } from '../services/session.service';

/** What the visitor has decided, and whether the banner still has a question to ask. */
export type ConsentState =
  /** Not read yet. On the server this is where it stays: the banner draws nothing during SSR. */
  | { readonly status: 'unknown' }
  /** Nothing has been answered under the current policy version, so the banner asks. */
  | { readonly status: 'unanswered'; readonly policyVersion: number }
  | {
      readonly status: 'answered';
      readonly granted: Readonly<Record<string, boolean>>;
      readonly policyVersion: number;
    };

/** What is kept in the browser for a visitor with no account. No identifier, and nothing about a person. */
interface StoredConsent {
  readonly policyVersion: number;
  readonly granted: Record<string, boolean>;
  readonly decidedAt: string;
}

const STORAGE_KEY = 'pc.consent';

/**
 * The visitor's privacy choices, wherever they are (RP.0.8, AC-05, NF-09).
 *
 * **Two homes, one answer.** A signed-in account's choices are Identity's, and they are the record of record:
 * they are what an export carries and what a deletion erases. A visitor with no account has no row anywhere —
 * nothing is recorded against a person who has not signed up — so their answer is kept in this browser, under
 * one key, holding the purposes and the policy version and no identifier of any kind.
 *
 * **Why the browser at all.** Public pages are server-rendered with no session, and the gateway forwards no
 * cookie to the SSR host (`.claude/rules/gateway.md`), so the server cannot know what this visitor chose and
 * must not: a page that varied by choice could not be cached for everyone. The banner therefore draws nothing
 * on the server and asks, or stays away, once the browser has read the answer.
 *
 * **Signing in reconciles the two.** The account's answer wins where it has one, because it is the one a person
 * can see, export and withdraw; where it has none, the answer made in this browser is offered to the account, so
 * nobody is asked the same question twice.
 *
 * **No answer is a refusal.** Until a purpose is granted under the current policy version, {@link allows} is
 * false for it. Nothing acts on silence, on a page view, or on a banner the visitor scrolled past.
 */
@Injectable({ providedIn: 'root' })
export class ConsentService {
  private readonly api = inject(ConsentApiService);
  private readonly session = inject(SessionService);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  private readonly state = signal<ConsentState>({ status: 'unknown' });
  readonly consent = this.state.asReadonly();

  /** The account's own record, once read. Null for a visitor with no account, or before the first read. */
  private readonly accountConsent = signal<Consent | null>(null);
  readonly record = this.accountConsent.asReadonly();

  /** The policy as the server states it. Read for a visitor with no account; the record carries it otherwise. */
  private readonly policy = signal<ConsentPolicy | null>(null);

  /** The purposes a visitor may answer, from whichever the browser has read. */
  readonly purposes = computed<readonly string[]>(
    () => this.accountConsent()?.options.optional ?? this.policy()?.options.optional ?? [],
  );

  /** The banner has a question: the browser has read an answer and it is not a complete one. */
  readonly asks = computed(() => this.state().status === 'unanswered');

  private read: Promise<void> | null = null;

  /** Whether a purpose may be acted on. False for anything not granted under the current policy version. */
  allows(purpose: string): boolean {
    const state = this.state();
    return state.status === 'answered' && state.granted[purpose] === true;
  }

  /**
   * Reads the answer once: the account's when there is a session, this browser's otherwise. Safe to call from
   * several places; on the server it does nothing at all.
   */
  ensureRead(): Promise<void> {
    if (!this.isBrowser) return Promise.resolve();
    this.read ??= this.refresh();
    return this.read;
  }

  /** Asks again — after signing in or out, or after the privacy page has saved. */
  async refresh(): Promise<void> {
    if (!this.isBrowser) return;

    await this.session.ensureChecked();
    if (this.session.session().status !== 'signed-in') {
      this.accountConsent.set(null);

      // The policy's version is the server's, even for a visitor with no account: an answer is recorded against
      // the version the person was shown, and a browser keeping its own copy of the number would read an answer
      // taken under the old policy as current the first time the policy changed.
      const policy = await this.api.getPolicy();
      if (!policy.ok) {
        // The policy could not be read, so the banner has nothing honest to ask about and nothing is granted.
        this.state.set({ status: 'answered', granted: {}, policyVersion: 0 });
        return;
      }

      this.policy.set(policy.value);
      const stored = this.stored();
      this.state.set(
        stored && stored.policyVersion === policy.value.policyVersion
          ? { status: 'answered', granted: stored.granted, policyVersion: stored.policyVersion }
          : { status: 'unanswered', policyVersion: policy.value.policyVersion },
      );
      return;
    }

    const outcome = await this.api.getConsent();
    if (!outcome.ok) {
      // The account's answer could not be read. The banner stays away rather than asking a signed-in person a
      // question their account may already have answered, and nothing is granted meanwhile.
      this.accountConsent.set(null);
      this.state.set({ status: 'answered', granted: {}, policyVersion: 0 });
      return;
    }

    this.accountConsent.set(outcome.value);
    if (outcome.value.answered) {
      this.state.set(fromRecord(outcome.value));
      // The browser mirrors the account's answer, so a public page honours it before any call is made.
      this.store(outcome.value);
      return;
    }

    // The account has not answered. An answer made in this browser before signing in is offered to it, so the
    // person is not asked twice; otherwise the banner asks.
    const stored = this.stored();
    if (stored && stored.policyVersion === outcome.value.policyVersion) {
      await this.save(stored.granted, 'banner');
      return;
    }

    this.state.set({ status: 'unanswered', policyVersion: outcome.value.policyVersion });
  }

  /**
   * Records an answer: on the account when there is one, and in this browser either way. Returns false when the
   * account refused it, in which case nothing was stored.
   */
  async save(granted: Readonly<Record<string, boolean>>, source: ConsentSource): Promise<boolean> {
    if (!this.isBrowser) return false;

    const record = this.accountConsent();
    if (record) {
      const edit: ConsentEdit = {
        decisions: record.options.optional.map((purpose) => ({ purpose, granted: granted[purpose] === true })),
        source,
      };

      const outcome = await this.api.saveConsent(edit);
      if (!outcome.ok) return false;

      this.accountConsent.set(outcome.value);
      this.state.set(fromRecord(outcome.value));
      this.store(outcome.value);
      return true;
    }

    // No account: this browser is the only place the answer can live.
    const policyVersion = this.policy()?.policyVersion ?? policyVersionOf(this.state());
    const kept: StoredConsent = { policyVersion, granted: { ...granted }, decidedAt: new Date().toISOString() };
    this.write(kept);
    this.state.set({ status: 'answered', granted: kept.granted, policyVersion: kept.policyVersion });
    return true;
  }

  /** Every purpose refused, as the banner's "Reject all" leaves it. */
  async rejectAll(purposes: readonly string[], source: ConsentSource): Promise<boolean> {
    return this.save(Object.fromEntries(purposes.map((purpose) => [purpose, false])), source);
  }

  /** Every purpose granted. */
  async acceptAll(purposes: readonly string[], source: ConsentSource): Promise<boolean> {
    return this.save(Object.fromEntries(purposes.map((purpose) => [purpose, true])), source);
  }

  /**
   * After signing out, and after deleting the account: the account's record is not ours to hold, and neither is
   * the copy of it in this browser — the next person at this keyboard has not answered anything, and must not
   * inherit someone else's choices. Nothing is granted until the next read, because `unknown` allows nothing.
   */
  forgetAccount(): void {
    this.accountConsent.set(null);
    this.policy.set(null);
    this.read = null;
    this.state.set({ status: 'unknown' });

    try {
      localStorage.removeItem(STORAGE_KEY);
    } catch {
      // A browser that refuses storage had nothing to forget.
    }
  }

  private stored(): StoredConsent | null {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (!raw) return null;

      const parsed: unknown = JSON.parse(raw);
      return decodeStored(parsed);
    } catch {
      // A browser that refuses storage, or a value somebody else wrote: the visitor is simply asked again.
      return null;
    }
  }

  private store(consent: Consent): void {
    this.write({
      policyVersion: consent.policyVersion,
      granted: Object.fromEntries(
        consent.decisions
          .filter((decision) => !decision.required)
          .map((decision) => [decision.purpose, decision.granted]),
      ),
      decidedAt: new Date().toISOString(),
    });
  }

  private write(stored: StoredConsent): void {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(stored));
    } catch {
      // Private browsing, or storage full. The answer still holds for this page; the visitor is asked again next
      // time, which is the safe way round.
    }
  }
}

function decodeStored(value: unknown): StoredConsent | null {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) return null;

  const body = value as Record<string, unknown>;
  const { policyVersion, granted, decidedAt } = body;
  if (typeof policyVersion !== 'number' || !Number.isInteger(policyVersion)) return null;
  if (typeof decidedAt !== 'string') return null;
  if (typeof granted !== 'object' || granted === null || Array.isArray(granted)) return null;
  if (!Object.values(granted).every((answer) => typeof answer === 'boolean')) return null;

  return { policyVersion, granted: granted as Record<string, boolean>, decidedAt };
}

function fromRecord(consent: Consent): ConsentState {
  return {
    status: 'answered',
    granted: Object.fromEntries(consent.decisions.map((decision) => [decision.purpose, decision.granted])),
    policyVersion: consent.policyVersion,
  };
}

function policyVersionOf(state: ConsentState): number {
  return state.status === 'unknown' ? 0 : state.policyVersion;
}
