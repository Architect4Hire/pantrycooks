import { TestBed } from '@angular/core/testing';

import { Consent, ConsentPolicy } from '../models/consent.models';
import { ConsentApiService } from '../services/consent-api.service';
import { SessionService } from '../services/session.service';
import { ConsentService } from './consent.service';

const OPTIONS = {
  purposes: ['essential', 'analytics', 'advertising', 'marketing-email'],
  optional: ['analytics', 'advertising', 'marketing-email'],
  sources: ['banner', 'settings'],
} as const;

const POLICY: ConsentPolicy = { policyVersion: 1, options: OPTIONS };

function consent(granted: Partial<Record<string, boolean>>, answered: boolean, policyVersion = 1): Consent {
  return {
    policyVersion,
    answered,
    decisions: [
      { purpose: 'essential', granted: true, required: true, decidedAt: null, source: null },
      ...OPTIONS.optional.map((purpose) => ({
        purpose,
        granted: granted[purpose] === true,
        required: false,
        decidedAt: answered ? '2026-12-02T12:00:00Z' : null,
        source: answered ? 'banner' : null,
      })),
    ],
    options: OPTIONS,
  };
}

describe('the consent service (RP.0.8)', () => {
  let api: jasmine.SpyObj<ConsentApiService>;
  let session: jasmine.SpyObj<SessionService>;
  let service: ConsentService;

  /** A session in whichever state the test needs. */
  const signedIn = (yes: boolean) =>
    session.session.and.returnValue(yes ? { status: 'signed-in', displayName: 'Sam' } : { status: 'signed-out' });

  beforeEach(() => {
    localStorage.removeItem('pc.consent');

    api = jasmine.createSpyObj<ConsentApiService>('ConsentApiService', ['getPolicy', 'getConsent', 'saveConsent']);
    api.getPolicy.and.resolveTo({ ok: true, value: POLICY });

    session = jasmine.createSpyObj<SessionService>('SessionService', ['ensureChecked', 'session']);
    session.ensureChecked.and.resolveTo();
    signedIn(false);

    TestBed.configureTestingModule({
      providers: [
        { provide: ConsentApiService, useValue: api },
        { provide: SessionService, useValue: session },
      ],
    });
    service = TestBed.inject(ConsentService);
  });

  afterEach(() => localStorage.removeItem('pc.consent'));

  it('asks a visitor who has answered nothing, and grants nothing meanwhile', async () => {
    await service.ensureRead();

    expect(service.asks()).toBe(true);
    expect(service.allows('analytics')).toBe(false);
    expect(service.purposes()).toEqual(OPTIONS.optional);

    // No account, so nothing was recorded against anyone.
    expect(api.getConsent).not.toHaveBeenCalled();
    expect(api.saveConsent).not.toHaveBeenCalled();
  });

  it('keeps a visitor’s own answer in this browser, with no identifier in it', async () => {
    await service.ensureRead();
    await service.acceptAll(service.purposes(), 'banner');

    expect(service.asks()).toBe(false);
    expect(service.allows('analytics')).toBe(true);

    const stored = JSON.parse(localStorage.getItem('pc.consent')!);
    expect(stored.policyVersion).toBe(1);
    expect(stored.granted).toEqual({ analytics: true, advertising: true, 'marketing-email': true });
    expect(Object.keys(stored)).toEqual(['policyVersion', 'granted', 'decidedAt']);
  });

  it('does not ask again once this browser has an answer under the current policy', async () => {
    await service.ensureRead();
    await service.rejectAll(service.purposes(), 'banner');

    const again = TestBed.inject(ConsentService);
    await again.refresh();

    expect(again.asks()).toBe(false);
    expect(again.allows('analytics')).toBe(false);
  });

  it('asks again when the policy version has moved on', async () => {
    localStorage.setItem(
      'pc.consent',
      JSON.stringify({ policyVersion: 0, granted: { analytics: true }, decidedAt: '2026-01-01T00:00:00Z' }),
    );

    await service.ensureRead();

    // An answer given about an older policy is not an answer about this one.
    expect(service.asks()).toBe(true);
    expect(service.allows('analytics')).toBe(false);
  });

  it('ignores a stored value it did not write', async () => {
    localStorage.setItem('pc.consent', '{"granted":"yes please"}');

    await service.ensureRead();

    expect(service.asks()).toBe(true);
    expect(service.allows('analytics')).toBe(false);
  });

  it('reads a signed-in account’s own record, and mirrors it into this browser', async () => {
    signedIn(true);
    api.getConsent.and.resolveTo({ ok: true, value: consent({ analytics: true }, true) });

    await service.ensureRead();

    expect(service.asks()).toBe(false);
    expect(service.allows('analytics')).toBe(true);
    expect(service.allows('advertising')).toBe(false);
    expect(JSON.parse(localStorage.getItem('pc.consent')!).granted.analytics).toBe(true);
  });

  it('offers an answer made before signing in to an account that has none', async () => {
    await service.ensureRead();
    await service.acceptAll(service.purposes(), 'banner');

    signedIn(true);
    api.getConsent.and.resolveTo({ ok: true, value: consent({}, false) });
    api.saveConsent.and.resolveTo({
      ok: true,
      value: consent({ analytics: true, advertising: true, 'marketing-email': true }, true),
    });

    await service.refresh();

    // Asked once, not twice: the answer this browser already holds is saved to the account.
    expect(api.saveConsent).toHaveBeenCalledTimes(1);
    expect(api.saveConsent.calls.mostRecent().args[0].decisions).toEqual([
      { purpose: 'analytics', granted: true },
      { purpose: 'advertising', granted: true },
      { purpose: 'marketing-email', granted: true },
    ]);
    expect(service.asks()).toBe(false);
  });

  it('lets the account’s own record win over this browser’s', async () => {
    await service.ensureRead();
    await service.acceptAll(service.purposes(), 'banner');

    signedIn(true);
    api.getConsent.and.resolveTo({ ok: true, value: consent({}, true) });

    await service.refresh();

    // The account's answer is the one the person can see, export and withdraw, so it is the one that holds.
    expect(api.saveConsent).not.toHaveBeenCalled();
    expect(service.allows('analytics')).toBe(false);
  });

  it('states every optional purpose on a save, including the ones refused', async () => {
    signedIn(true);
    api.getConsent.and.resolveTo({ ok: true, value: consent({}, true) });
    api.saveConsent.and.resolveTo({ ok: true, value: consent({ analytics: true }, true) });
    await service.ensureRead();

    expect(await service.save({ analytics: true }, 'settings')).toBe(true);

    // A purpose left out would be refused by the server, and silence is not a refusal.
    expect(api.saveConsent.calls.mostRecent().args[0]).toEqual({
      decisions: [
        { purpose: 'analytics', granted: true },
        { purpose: 'advertising', granted: false },
        { purpose: 'marketing-email', granted: false },
      ],
      source: 'settings',
    });
  });

  it('grants nothing when the account’s record cannot be read, and does not ask', async () => {
    signedIn(true);
    api.getConsent.and.resolveTo({
      ok: false,
      problem: { status: 503, code: 'x', title: 'No', fieldErrors: {}, retry: 'later' },
    });

    await service.ensureRead();

    // Asking a signed-in person a question their account may already have answered would be worse than waiting.
    expect(service.asks()).toBe(false);
    expect(service.allows('analytics')).toBe(false);
  });

  it('forgets the account’s answer, and this browser’s copy of it, when the account goes', async () => {
    signedIn(true);
    api.getConsent.and.resolveTo({ ok: true, value: consent({ analytics: true }, true) });
    await service.ensureRead();
    expect(localStorage.getItem('pc.consent')).not.toBeNull();

    service.forgetAccount();

    // The next person at this keyboard has answered nothing and inherits nobody's choices.
    expect(localStorage.getItem('pc.consent')).toBeNull();
    expect(service.allows('analytics')).toBe(false);
    expect(service.asks()).toBe(false);
  });

  it('says a refused save was refused, and records nothing', async () => {
    signedIn(true);
    api.getConsent.and.resolveTo({ ok: true, value: consent({}, true) });
    api.saveConsent.and.resolveTo({
      ok: false,
      problem: { status: 400, code: 'account.consent.invalid', title: 'No', fieldErrors: {}, retry: 'none' },
    });
    await service.ensureRead();

    expect(await service.save({ analytics: true }, 'settings')).toBe(false);
    expect(service.allows('analytics')).toBe(false);
  });
});
