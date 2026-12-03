import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { ConsentService } from '../../../core/consent/consent.service';
import { Outcome, Problem } from '../../../models/account.models';
import { AccountConsent, ConsentPolicy, DataExport, decodeDataExport } from '../../../models/consent.models';
import { ConsentApiService } from '../../../services/consent-api.service';
import { SessionService } from '../../../services/session.service';
import { PrivacyComponent } from './privacy.component';

const ok = <T>(value: T): Outcome<T> => ({ ok: true, value });

function refused(
  status: number,
  code: string,
  title: string,
  fieldErrors: Record<string, string[]> = {},
): Outcome<never> {
  const problem: Problem = { status, code, title, fieldErrors, retry: 'none' };
  return { ok: false, problem };
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

const POLICY: ConsentPolicy = {
  purposes: [
    {
      key: 'analytics',
      version: 1,
      askedBy: 'banner',
      label: 'Measure how PantryCooks is used',
      description: 'Count it.',
    },
    {
      key: 'personalization',
      version: 1,
      askedBy: 'banner',
      label: 'Recipes picked for you',
      description: 'Pick recipes.',
    },
    { key: 'sensitive-preferences', version: 1, askedBy: 'preferences', label: 'Keep diets', description: 'Keep.' },
  ],
};

const CONSENT: AccountConsent = {
  purposes: [
    { purpose: 'analytics', version: 1, state: 'granted', decidedAt: '2026-11-30T09:00:00Z' },
    { purpose: 'personalization', version: 1, state: 'unset', decidedAt: null },
    { purpose: 'sensitive-preferences', version: 1, state: 'granted', decidedAt: '2026-11-30T09:00:00Z' },
  ],
};

const READY: DataExport = {
  id: '0193a6c0-0000-7000-8000-00000000abcd',
  status: 'ready',
  requestedAt: '2026-12-01T12:00:00Z',
  expiresAt: '2026-12-08T12:00:00Z',
};

describe('the privacy page (RP.0.8)', () => {
  let api: jasmine.SpyObj<ConsentApiService>;
  let consent: jasmine.SpyObj<ConsentService>;
  let session: jasmine.SpyObj<SessionService>;
  let harness: RouterTestingHarness;

  const page = () => harness.routeNativeElement as HTMLElement;
  const text = () => page().textContent?.replace(/\s+/g, ' ') ?? '';
  const button = (words: string) =>
    [...page().querySelectorAll<HTMLButtonElement>('button')].find(
      (candidate) => candidate.textContent?.trim() === words,
    )!;
  const render = async () => {
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    await settle();
    harness.detectChanges();
  };
  const open = async () => {
    await harness.navigateByUrl('/account/privacy');
    await render();
  };
  const type = async (selector: string, value: string) => {
    const field = page().querySelector<HTMLInputElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
    await render();
  };
  const submitDelete = async () => {
    page()
      .querySelector<HTMLFormElement>('.delete-form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await render();
  };

  beforeEach(async () => {
    api = jasmine.createSpyObj<ConsentApiService>('ConsentApiService', [
      'getPolicy',
      'getConsent',
      'listExports',
      'requestExport',
      'deleteAccount',
    ]);
    api.getPolicy.and.resolveTo(ok(POLICY));
    api.getConsent.and.resolveTo(ok(CONSENT));
    api.listExports.and.resolveTo(ok([]));
    consent = jasmine.createSpyObj<ConsentService>('ConsentService', ['decide']);
    consent.decide.and.resolveTo({ ok: true, value: undefined });
    session = jasmine.createSpyObj<SessionService>('SessionService', ['signOut']);
    session.signOut.and.resolveTo();

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'account/privacy', component: PrivacyComponent }]),
        { provide: ConsentApiService, useValue: api },
        { provide: ConsentService, useValue: consent },
        { provide: SessionService, useValue: session },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  it('shows each banner purpose as a switch at the account’s answer, and the diets consent as a word', async () => {
    await open();

    const switches = [...page().querySelectorAll<HTMLButtonElement>('pc-switch [role="switch"]')];
    expect(switches.map((control) => control.getAttribute('aria-checked'))).toEqual(['true', 'false']);
    expect(text()).toContain('Keep my diets and allergies: yes');
    expect(page().querySelector('a[href="/account/preferences"]')).not.toBeNull();
  });

  it('saves the choices from the settings page', async () => {
    await open();

    page().querySelectorAll<HTMLButtonElement>('pc-switch [role="switch"]')[1].click();
    await render();
    button('Save my choices').click();
    await render();

    expect(consent.decide).toHaveBeenCalledOnceWith({ analytics: true, personalization: true }, 'settings');
    expect(text()).toContain('Saved.');
  });

  it('says a save that recorded nothing failed, never that it was saved', async () => {
    consent.decide.and.resolveTo({
      ok: false,
      problem: {
        status: 0,
        code: 'network.unavailable',
        title: 'Your choices could not be saved.',
        fieldErrors: {},
        retry: 'later',
      },
    });
    await open();

    button('Save my choices').click();
    await render();

    expect(text()).toContain('Your choices could not be saved.');
    expect(text()).not.toContain('Saved.');
  });

  it('says it could not load, and loads again when asked', async () => {
    api.listExports.and.resolveTo(refused(503, 'network.unavailable', 'PantryCooks could not be reached.'));
    await open();

    expect(page().querySelector('[role="alert"]')?.textContent).toContain('PantryCooks could not be reached.');

    api.listExports.and.resolveTo(ok([]));
    page().querySelector<HTMLButtonElement>('[role="alert"] button')!.click();
    await render();
    expect(page().querySelector('form')).not.toBeNull();
  });

  it('asks for a copy, then offers it as a plain download link with its expiry', async () => {
    api.requestExport.and.resolveTo(ok(READY));
    await open();

    expect(page().querySelector('a[download]')).toBeNull();
    button('Get a copy of your data').click();
    await render();

    const link = page().querySelector<HTMLAnchorElement>('a[download]')!;
    expect(link.getAttribute('href')).toBe(`/api/v1/me/data-exports/${READY.id}/archive`);
    expect(link.textContent?.trim()).toBe('Download your data');
    expect(text()).toContain('can be downloaded until');
  });

  it('offers an expired copy no more, only a new one', async () => {
    api.listExports.and.resolveTo(ok([{ ...READY, status: 'expired' }]));
    await open();

    expect(page().querySelector('a[download]')).toBeNull();
    expect(button('Get a copy of your data')).toBeDefined();
  });

  it('deletes nothing without the password and the box ticked', async () => {
    await open();

    await submitDelete();
    expect(text()).toContain('Enter your password to delete your account.');

    await type('#privacy-delete-password', 'correct horse battery');
    await submitDelete();
    expect(text()).toContain('Tick the box to say you understand this cannot be undone.');

    expect(api.deleteAccount).not.toHaveBeenCalled();
  });

  it('puts a wrong password on its field and deletes nothing', async () => {
    api.deleteAccount.and.resolveTo(
      refused(400, 'account.deletion.invalid', 'Your password is not right. Nothing was deleted.', {
        currentPassword: ['Your password is not right. Nothing was deleted.'],
      }),
    );
    await open();

    await type('#privacy-delete-password', 'wrong');
    page().querySelector<HTMLInputElement>('#privacy-delete-understood')!.click();
    await render();
    await submitDelete();

    expect(api.deleteAccount).toHaveBeenCalledOnceWith('wrong');
    expect(session.signOut).not.toHaveBeenCalled();
    expect(text()).toContain('Your password is not right.');
  });

  it('deletes the account, signs this browser out and says so', async () => {
    api.deleteAccount.and.resolveTo(ok(true));
    await open();

    await type('#privacy-delete-password', 'correct horse battery');
    page().querySelector<HTMLInputElement>('#privacy-delete-understood')!.click();
    await render();
    await submitDelete();

    expect(api.deleteAccount).toHaveBeenCalledOnceWith('correct horse battery');
    expect(session.signOut).toHaveBeenCalled();
    expect(text()).toContain('Your account and everything PantryCooks held about it are deleted.');
    expect(page().querySelector('form')).toBeNull();
  });

  it('decodes only a well-formed export', () => {
    expect(decodeDataExport({ ...READY })).toEqual(READY);
    expect(decodeDataExport({ ...READY, status: 'done' })).toBeNull();
    expect(decodeDataExport({ ...READY, id: 3 })).toBeNull();
  });
});
