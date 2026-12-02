import { WritableSignal, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { ConsentService } from '../../../core/consent.service';
import { Outcome, Problem } from '../../../models/account.models';
import { Consent } from '../../../models/consent.models';
import { AccountDataGroup, AccountExport } from '../../../models/data-rights.models';
import { DataRightsApiService } from '../../../services/data-rights-api.service';
import { SessionService } from '../../../services/session.service';
import { PrivacyComponent } from './privacy.component';

const OPTIONS = {
  purposes: ['essential', 'analytics', 'advertising', 'marketing-email'],
  optional: ['analytics', 'advertising', 'marketing-email'],
  sources: ['banner', 'settings'],
} as const;

function consent(granted: Partial<Record<string, boolean>> = {}): Consent {
  return {
    policyVersion: 1,
    answered: true,
    decisions: [
      { purpose: 'essential', granted: true, required: true, decidedAt: null, source: null },
      ...OPTIONS.optional.map((purpose) => ({
        purpose,
        granted: granted[purpose] === true,
        required: false,
        decidedAt: '2026-12-02T12:00:00Z',
        source: 'settings',
      })),
    ],
    options: OPTIONS,
  };
}

const CONTENTS: readonly AccountDataGroup[] = [
  {
    name: 'Accounts',
    holds: 'Your email address and the name you chose.',
    disposition: 'tombstoned',
    file: 'account.json',
  },
  { name: 'AccountPreferences', holds: 'Your diets and allergens.', disposition: 'erased', file: 'preferences.json' },
];

const ERASED: readonly AccountDataGroup[] = [
  ...CONTENTS,
  { name: 'AccountExports', holds: 'The record of each export you asked for.', disposition: 'erased', file: null },
];

function exported(overrides: Partial<AccountExport> = {}): AccountExport {
  return {
    exportId: '0193a6c0-0000-7000-8000-00000000abcd',
    status: 'ready',
    requestedAt: '2026-12-02T12:00:00Z',
    readyAt: '2026-12-02T12:00:00Z',
    expiresAt: '2026-12-04T12:00:00Z',
    downloads: 0,
    fileName: 'pantrycooks-export-0193a6c0000070008000000000abcd.zip',
    contents: CONTENTS,
    ...overrides,
  };
}

function refused(code: string, title: string, fieldErrors: Record<string, string[]> = {}): Outcome<never> {
  const problem: Problem = { status: 400, code, title, fieldErrors, retry: 'none' };
  return { ok: false, problem };
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('the privacy page (RP.0.8)', () => {
  let api: jasmine.SpyObj<DataRightsApiService>;
  let session: jasmine.SpyObj<SessionService>;
  let harness: RouterTestingHarness;

  /** The account's record as the service holds it: a real signal, because the page reads it as one. */
  let record: WritableSignal<Consent | null>;
  let save: jasmine.Spy<(granted: Record<string, boolean>, source: 'banner' | 'settings') => Promise<boolean>>;
  let forgetAccount: jasmine.Spy<() => void>;

  const page = () => harness.routeNativeElement as HTMLElement;
  const text = () => (page().textContent ?? '').replace(/\s+/g, ' ');
  const choice = (value: string) => page().querySelector<HTMLInputElement>(`input[value="${value}"]`)!;

  /**
   * The page's own buttons and the dialog's are looked up apart, because "Delete my account" names both: the
   * one that opens the dialog, and the one inside it that does it.
   */
  const within = (root: ParentNode, words: string) => {
    const found = [...root.querySelectorAll<HTMLButtonElement>('button')].find((candidate) =>
      candidate.textContent?.includes(words),
    );
    if (!found) throw new Error(`No button says "${words}".`);
    return found;
  };

  const dialog = () => page().querySelector('pc-dialog')!;

  const button = (words: string) => within(dialog().querySelector('[role="dialog"]') ?? page(), words);

  const settled = async () => {
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  };

  /** A button on the page itself, never one in the open dialog. */
  const press = async (words: string) => {
    const open = dialog().querySelector('[role="dialog"]');
    const roots = [...page().children].filter((child) => child.tagName !== 'PC-DIALOG');
    const found = roots
      .map((root) => {
        try {
          return within(root, words);
        } catch {
          return null;
        }
      })
      .find((candidate) => candidate !== null);
    if (!found) throw new Error(`No page button says "${words}".`);
    if (open && open.contains(found)) throw new Error(`"${words}" is the dialog's button, not the page's.`);

    found.click();
    await settled();
  };

  /** A button inside the open dialog. */
  const pressInDialog = async (words: string) => {
    button(words).click();
    await settled();
  };

  const type = async (id: string, value: string) => {
    const input = page().querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await settle();
    harness.detectChanges();
  };

  const open = async () => {
    await harness.navigateByUrl('/account/privacy');
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  };

  beforeEach(async () => {
    record = signal<Consent | null>(consent({ analytics: true }));

    api = jasmine.createSpyObj<DataRightsApiService>('DataRightsApiService', [
      'requestExport',
      'getExport',
      'downloadExport',
      'deleteAccount',
    ]);
    api.requestExport.and.resolveTo({ ok: true, value: exported() });
    api.getExport.and.resolveTo({ ok: true, value: exported({ downloads: 1 }) });
    api.downloadExport.and.resolveTo({
      ok: true,
      value: { blob: new Blob(['PK'], { type: 'application/zip' }), fileName: 'pantrycooks-export.zip' },
    });
    api.deleteAccount.and.resolveTo({ ok: true, value: { status: 'deleted', erased: ERASED } });

    save = jasmine.createSpy('save').and.resolveTo(true);
    forgetAccount = jasmine.createSpy('forgetAccount');
    const consentService = {
      refresh: () => Promise.resolve(),
      record: record.asReadonly(),
      save,
      forgetAccount,
    } as unknown as ConsentService;

    session = jasmine.createSpyObj<SessionService>('SessionService', ['signOut']);
    session.signOut.and.resolveTo();

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'account/privacy', component: PrivacyComponent }]),
        { provide: DataRightsApiService, useValue: api },
        { provide: ConsentService, useValue: consentService },
        { provide: SessionService, useValue: session },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  afterEach(() => document.body.querySelectorAll('pc-dialog').forEach((dialog) => dialog.remove()));

  it('draws its purposes from the server’s list and shows what is already allowed', async () => {
    await open();

    expect(choice('analytics').checked).toBe(true);
    expect(choice('advertising').checked).toBe(false);
    expect(choice('marketing-email').checked).toBe(false);

    // Essential is said, never offered as a choice.
    expect(page().querySelector('input[value="essential"]')).toBeNull();
    expect(text()).toContain('Keeping you signed in');
  });

  it('says so when the choices cannot be read, and reads again when asked', async () => {
    record.set(null);
    await open();

    expect(text()).toContain('could not read your privacy choices');

    record.set(consent());
    await press('Try again');
    expect(choice('analytics')).toBeTruthy();
  });

  it('states every purpose on a save, including the ones refused', async () => {
    await open();

    choice('advertising').click();
    await settle();
    harness.detectChanges();

    page()
      .querySelector<HTMLFormElement>('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();

    expect(save).toHaveBeenCalledWith({ analytics: true, advertising: true, 'marketing-email': false }, 'settings');
    expect(text()).toContain('Saved');
  });

  it('says a refused save was refused', async () => {
    save.and.resolveTo(false);
    await open();

    page()
      .querySelector<HTMLFormElement>('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();

    expect(text()).toContain('could not be saved');
  });

  it('asks for an export and lists what the server says it holds', async () => {
    await open();
    await press('Ask for my data');

    expect(api.requestExport).toHaveBeenCalled();
    expect(text()).toContain('Your export is ready');

    // The words are the server's: the page keeps no list of what an export carries.
    expect(text()).toContain('account.json');
    expect(text()).toContain('Your diets and allergens.');
  });

  it('downloads the archive through the session rather than sending the browser to its address', async () => {
    await open();
    await press('Ask for my data');
    await press('Download the archive');

    expect(api.downloadExport).toHaveBeenCalledWith(
      '0193a6c0-0000-7000-8000-00000000abcd',
      'pantrycooks-export-0193a6c0000070008000000000abcd.zip',
    );

    // Read again afterwards, so the count the page shows is the server's.
    expect(api.getExport).toHaveBeenCalled();
    expect(text()).toContain('1');
  });

  it('says an expired export has expired and offers a fresh one', async () => {
    await open();
    await press('Ask for my data');

    api.downloadExport.and.resolveTo(refused('account.export.gone', 'This export has expired.'));
    api.getExport.and.resolveTo({ ok: true, value: exported({ status: 'expired' }) });
    await press('Download the archive');

    expect(text()).toContain('has expired');
    expect(button('Ask for my data')).toBeTruthy();
  });

  it('says when the account has asked for as many exports as it may', async () => {
    api.requestExport.and.resolveTo(refused('account.export.exhausted', 'You have asked for 10 exports today.'));
    await open();
    await press('Ask for my data');

    expect(text()).toContain('10 exports today');
  });

  it('deletes nothing until the password and the phrase are both given', async () => {
    await open();
    await press('Delete my account');

    expect(button('Delete my account').disabled).toBe(true);

    await type('delete-account-password', 'correct horse battery');
    expect(button('Delete my account').disabled).toBe(true);

    await type('delete-account-confirmation', 'delete my account');
    expect(button('Delete my account').disabled).toBe(false);

    expect(api.deleteAccount).not.toHaveBeenCalled();
  });

  it('deletes the account, says what was erased, forgets its choices and signs out', async () => {
    await open();
    await press('Delete my account');
    await type('delete-account-password', 'correct horse battery');
    await type('delete-account-confirmation', ' Delete My Account ');
    await pressInDialog('Delete my account');

    expect(api.deleteAccount).toHaveBeenCalledWith('correct horse battery');

    // The list shown afterwards is the server's own, not one the page wrote.
    expect(text()).toContain('has been deleted');
    expect(text()).toContain('The record of each export you asked for.');
    expect(forgetAccount).toHaveBeenCalled();
    expect(session.signOut).toHaveBeenCalled();
  });

  it('puts a refused deletion on the password field and keeps the account', async () => {
    api.deleteAccount.and.resolveTo(
      refused('account.deletion.invalid', 'That password is not right.', {
        currentPassword: ['That password is not right.'],
      }),
    );
    await open();
    await press('Delete my account');
    await type('delete-account-password', 'not it');
    await type('delete-account-confirmation', 'delete my account');
    await pressInDialog('Delete my account');

    expect(text()).toContain('That password is not right.');
    expect(session.signOut).not.toHaveBeenCalled();
    expect(text()).not.toContain('has been deleted');
  });
});
