import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, computed, effect, inject, signal, untracked } from '@angular/core';

import { NO_ANSWER, Outcome } from '../../models/account.models';
import {
  ConsentDecision,
  ConsentPolicy,
  ConsentPurpose,
  ConsentSource,
  DataRightsCodes,
} from '../../models/consent.models';
import { ConsentApiService } from '../../services/consent-api.service';
import { SessionService } from '../../services/session.service';

/** The first-party cookie this browser's banner answers live in. Strictly necessary: it holds the choice itself. */
export const CONSENT_COOKIE = 'pc-consent';

/** How long a banner answer is remembered before the visitor is asked again. */
const COOKIE_MAX_AGE_SECONDS = 60 * 60 * 24 * 365;

const keyOf = (purpose: Pick<ConsentPurpose, 'key' | 'version'>) => `${purpose.key}.${purpose.version}`;

/**
 * The answers a cookie holds, keyed `purpose.version`: `analytics.1=y&personalization.1=n`. An answer to an older version
 * of a purpose's words keeps its own key, so it is never read as an answer to the new ones.
 */
export function readConsentCookie(cookie: string): Map<string, boolean> {
  const answers = new Map<string, boolean>();
  for (const part of cookie.split(';')) {
    const [name, ...rest] = part.trim().split('=');
    if (name !== CONSENT_COOKIE) continue;
    let value: string;
    try {
      value = decodeURIComponent(rest.join('='));
    } catch {
      continue;
    }
    for (const [key, answer] of new URLSearchParams(value)) {
      if (/^[a-z-]+\.\d+$/.test(key) && (answer === 'y' || answer === 'n')) answers.set(key, answer === 'y');
    }
  }
  return answers;
}

export function consentCookieValue(answers: ReadonlyMap<string, boolean>): string {
  const params = new URLSearchParams();
  for (const [key, granted] of answers) params.set(key, granted ? 'y' : 'n');
  return encodeURIComponent(params.toString());
}

/**
 * This browser's answers to the consent banner (RP.0.8, NF-09), and the account's once someone signs in.
 *
 * - **Signed out**, an answer lives only in the `pc-consent` cookie: no identifier, nothing sent to a server.
 * - **Signed in**, the account's record is the answer. At sign-in, a purpose the account has never answered takes
 *   this visit's answer (recorded as `visit`); one it has answered rewrites the cookie.
 * - **Unanswered is no**: nothing that needs consent may act on a purpose without a `true` here.
 *
 * Browser only. On the server there is no cookie to read (the SSR host gets none) and nothing is asked, so a
 * server-rendered page carries no banner and nothing personal.
 */
@Injectable({ providedIn: 'root' })
export class ConsentService {
  private readonly api = inject(ConsentApiService);
  private readonly session = inject(SessionService);
  private readonly document = inject(DOCUMENT);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));

  private readonly policyState = signal<ConsentPolicy | null>(null);
  private readonly answers = signal<ReadonlyMap<string, boolean>>(new Map());
  private started = false;
  private syncedForSession = false;

  /** What is asked, in the server's words. Null until it has been read. */
  readonly policy = this.policyState.asReadonly();

  /** The purposes the banner asks. */
  readonly bannerPurposes = computed(() =>
    (this.policyState()?.purposes ?? []).filter((purpose) => purpose.askedBy === 'banner'),
  );

  /** Whether the banner has something to ask: a purpose with no answer to its current words. */
  readonly needsAnswer = computed(() => this.bannerPurposes().some((purpose) => this.answerTo(purpose) === undefined));

  /** The browser sends Global Privacy Control: a request not to sell or share the visitor's data. */
  readonly globalPrivacyControl =
    this.browser &&
    (this.document.defaultView?.navigator as (Navigator & { globalPrivacyControl?: boolean }) | undefined)
      ?.globalPrivacyControl === true;

  constructor() {
    if (!this.browser) return;
    effect(() => {
      const status = this.session.session().status;
      const policy = this.policyState();
      if (status !== 'signed-in') {
        if (status === 'signed-out') this.syncedForSession = false;
        return;
      }
      if (policy && !this.syncedForSession) {
        this.syncedForSession = true;
        untracked(() => void this.carryToAccount());
      }
    });
  }

  /** Reads this browser's answers and the policy, and follows the session. Browser only; safe to call twice. */
  start(): void {
    if (!this.browser || this.started) return;
    this.started = true;
    this.answers.set(readConsentCookie(this.document.cookie));
    void this.loadPolicy();
    void this.session.ensureChecked();
  }

  /** True, false, or undefined while this purpose's current words are unanswered (which counts as no). */
  answerTo(purpose: Pick<ConsentPurpose, 'key' | 'version'>): boolean | undefined {
    return this.answers().get(keyOf(purpose));
  }

  /** Whether a purpose may act now: only an explicit yes to its current words. */
  granted(key: string): boolean {
    const purpose = this.policyState()?.purposes.find((candidate) => candidate.key === key);
    return purpose !== undefined && this.answerTo(purpose) === true;
  }

  /**
   * Answers the banner's purposes. The answer holds in this browser at once; for a signed-in person it is also
   * recorded on the account, and a refusal from the server is returned for the page to show.
   */
  async decide(
    choices: Readonly<Record<string, boolean>>,
    source: Extract<ConsentSource, 'banner' | 'settings'>,
  ): Promise<Outcome<void>> {
    const decisions = this.bannerPurposes()
      .filter((purpose) => purpose.key in choices)
      .map((purpose) => ({ purpose: purpose.key, version: purpose.version, granted: choices[purpose.key] }));
    // Nothing to record — the policy never loaded, or nothing asked was answered — is said, never reported as saved.
    if (decisions.length === 0) {
      return {
        ok: false,
        problem: { ...NO_ANSWER, title: 'Your choices could not be saved. Reload the page and try again.' },
      };
    }

    this.remember(decisions.map((decision) => [`${decision.purpose}.${decision.version}`, decision.granted]));

    if (this.session.session().status !== 'signed-in') return { ok: true, value: undefined };
    const recorded = await this.api.recordConsent(source, decisions);
    if (!recorded.ok) {
      if (recorded.problem.code === DataRightsCodes.consentOutdated) await this.loadPolicy();
      return recorded;
    }
    return { ok: true, value: undefined };
  }

  /** The account's answers win; a purpose it never answered takes this visit's. */
  private async carryToAccount(): Promise<void> {
    const account = await this.api.getConsent();
    if (!account.ok) return;

    const toCarry: ConsentDecision[] = [];
    const fromAccount: [string, boolean][] = [];
    for (const purpose of this.bannerPurposes()) {
      const state = account.value.purposes.find((candidate) => candidate.purpose === purpose.key);
      const mine = this.answerTo(purpose);
      if (state && state.state !== 'unset' && state.version === purpose.version) {
        fromAccount.push([keyOf(purpose), state.state === 'granted']);
      } else if (mine !== undefined) {
        toCarry.push({ purpose: purpose.key, version: purpose.version, granted: mine });
      }
    }

    this.remember(fromAccount);
    if (toCarry.length > 0) await this.api.recordConsent('visit', toCarry);
  }

  private async loadPolicy(): Promise<void> {
    const policy = await this.api.getPolicy();
    if (policy.ok) this.policyState.set(policy.value);
  }

  private remember(entries: readonly (readonly [string, boolean])[]): void {
    if (entries.length === 0) return;
    const next = new Map(this.answers());
    for (const [key, granted] of entries) next.set(key, granted);
    this.answers.set(next);

    const secure = this.document.location?.protocol === 'https:' ? '; Secure' : '';
    this.document.cookie = `${CONSENT_COOKIE}=${consentCookieValue(next)}; Path=/; Max-Age=${COOKIE_MAX_AGE_SECONDS}; SameSite=Lax${secure}`;
  }
}
