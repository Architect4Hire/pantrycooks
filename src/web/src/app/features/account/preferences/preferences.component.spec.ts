import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../models/account.models';
import { PreferenceCodes, Preferences } from '../../../models/preferences.models';
import { PreferencesApiService } from '../../../services/preferences-api.service';
import { PreferencesComponent } from './preferences.component';

const OPTIONS = {
  diets: ['vegetarian', 'gluten-free'],
  allergens: ['peanuts', 'tree-nuts'],
  units: ['us', 'metric'],
  skillLevels: ['beginner', 'confident', 'experienced'],
  maxDislikes: 30,
  dislikeMaxLength: 80,
  minHouseholdSize: 1,
  maxHouseholdSize: 20,
  storeNameMaxLength: 100,
} as const;

function preferences(overrides: Partial<Preferences> = {}): Preferences {
  return {
    diets: [],
    allergens: [],
    dislikes: [],
    units: 'us',
    skill: 'beginner',
    householdSize: null,
    defaultStoreName: null,
    version: '',
    updatedAt: null,
    options: OPTIONS,
    ...overrides,
  };
}

function refused(code: string, title: string, fieldErrors: Record<string, string[]> = {}): Outcome<never> {
  const problem: Problem = { status: 400, code, title, fieldErrors, retry: 'none' };
  return { ok: false, problem };
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('the preferences page (RP.0.7)', () => {
  let api: jasmine.SpyObj<PreferencesApiService>;
  let harness: RouterTestingHarness;

  const page = () => harness.routeNativeElement as HTMLElement;
  const text = () => page().textContent?.replace(/\s+/g, ' ') ?? '';
  const choice = (value: string) => page().querySelector<HTMLInputElement>(`input[value="${value}"]`)!;
  /** Every live region's words together: the page has a hidden status for its read and one for the save. */
  const announced = () =>
    [...page().querySelectorAll('[role="status"], [role="alert"]')].map((region) => region.textContent ?? '').join(' ');
  const press = (words: string) => {
    const button = [...page().querySelectorAll<HTMLButtonElement>('button')].find((candidate) =>
      candidate.textContent?.includes(words),
    );
    if (!button) throw new Error(`No button says "${words}".`);
    button.click();
  };

  const open = async () => {
    await harness.navigateByUrl('/account/preferences');
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  };

  const save = async () => {
    page()
      .querySelector<HTMLFormElement>('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    await settle();
    harness.detectChanges();
  };

  beforeEach(async () => {
    api = jasmine.createSpyObj<PreferencesApiService>('PreferencesApiService', ['getPreferences', 'savePreferences']);
    api.getPreferences.and.resolveTo({ ok: true, value: preferences() });

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'account/preferences', component: PreferencesComponent }]),
        { provide: PreferencesApiService, useValue: api },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  it('draws its choices from the server’s lists and from no list of its own', async () => {
    await open();

    expect(choice('vegetarian')).toBeTruthy();
    expect(choice('gluten-free')).toBeTruthy();
    expect(choice('peanuts')).toBeTruthy();

    // A key the server did not send is not on the page, so nothing here is hard-coded.
    expect(page().querySelector('input[value="keto"]')).toBeNull();
    expect(text()).toContain('Gluten free');
    expect(text()).toContain('Tree nuts');
  });

  it('says what an allergen does and does not promise', async () => {
    await open();

    expect(text()).toContain('never tells you a recipe is free of anything');
  });

  it('sends the whole record, with the version it read, and says it saved', async () => {
    api.getPreferences.and.resolveTo({
      ok: true,
      value: preferences({ version: 'a-version', dislikes: ['coriander'], householdSize: 2 }),
    });
    api.savePreferences.and.resolveTo({ ok: true, value: preferences({ version: 'a-newer-version' }) });
    await open();

    choice('metric').click();
    choice('peanuts').click();
    harness.detectChanges();
    await save();

    expect(api.savePreferences).toHaveBeenCalledTimes(1);
    const sent = api.savePreferences.calls.mostRecent().args[0];
    expect(sent.units).toBe('metric');
    expect(sent.allergens).toEqual(['peanuts']);
    expect(sent.dislikes).toEqual(['coriander']);
    expect(sent.householdSize).toBe(2);
    expect(sent.version).toBe('a-version');
    expect(announced()).toContain('Saved.');
  });

  it('keeps the version the save returned, so the next save is not refused', async () => {
    api.getPreferences.and.resolveTo({ ok: true, value: preferences({ version: 'first' }) });
    api.savePreferences.and.resolveTo({ ok: true, value: preferences({ version: 'second' }) });
    await open();

    await save();
    await save();

    expect(api.savePreferences.calls.first().args[0].version).toBe('first');
    expect(api.savePreferences.calls.mostRecent().args[0].version).toBe('second');
  });

  it('puts a field error on its field and keeps what the person had typed', async () => {
    api.savePreferences.and.resolveTo(
      refused(PreferenceCodes.invalid, 'Check the highlighted fields.', {
        householdSize: ['Enter a number between 1 and 20, or leave it empty.'],
      }),
    );
    await open();

    choice('vegetarian').click();
    harness.detectChanges();
    await save();

    expect(text()).toContain('Enter a number between 1 and 20');
    expect(announced()).toContain('Check the highlighted fields.');

    // The edit survives the refusal.
    expect(choice('vegetarian').checked).toBeTrue();
  });

  it('keeps the edits when the record was saved somewhere else, and says what saving again will do', async () => {
    api.getPreferences.and.resolveTo({ ok: true, value: preferences({ version: 'first' }) });
    api.savePreferences.and.resolveTo(
      refused(PreferenceCodes.conflict, 'Your preferences were saved somewhere else since this page read them.'),
    );
    await open();

    choice('peanuts').click();
    harness.detectChanges();
    await save();

    expect(text()).toContain('Nothing on this page has been lost');

    // The edit is still on the form after the refusal: an unsaved edit survives a recoverable error.
    expect(choice('peanuts').checked).toBeTrue();

    // "Keep my changes" takes the newer version and leaves every field alone, so the next save is accepted.
    api.getPreferences.and.resolveTo({ ok: true, value: preferences({ version: 'newer', diets: ['vegetarian'] }) });
    api.savePreferences.and.resolveTo({ ok: true, value: preferences({ version: 'newest', allergens: ['peanuts'] }) });
    press('Keep my changes');
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();

    expect(choice('peanuts').checked).toBeTrue();
    expect(choice('vegetarian').checked).toBeFalse();
    expect(text()).not.toContain('Nothing on this page has been lost');

    await save();
    const sent = api.savePreferences.calls.mostRecent().args[0];
    expect(sent.version).toBe('newer');
    expect(sent.allergens).toEqual(['peanuts']);
  });

  it('shows the latest and drops the edits only when asked to', async () => {
    api.savePreferences.and.resolveTo(refused(PreferenceCodes.conflict, 'Saved somewhere else.'));
    await open();

    choice('peanuts').click();
    harness.detectChanges();
    await save();

    api.getPreferences.and.resolveTo({ ok: true, value: preferences({ version: 'reloaded', diets: ['vegetarian'] }) });
    press('Discard mine and show the latest');
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();

    expect(choice('vegetarian').checked).toBeTrue();
    expect(choice('peanuts').checked).toBeFalse();
  });

  it('refuses a household size that is not a whole number, and sends nothing', async () => {
    // householdSize is an int on the wire, so a fraction could not be refused by field: the body itself would
    // not deserialize and the answer would be about the body rather than about this control.
    await open();

    const size = page().querySelector<HTMLInputElement>('#preferences-household-size')!;
    size.value = '2.5';
    size.dispatchEvent(new Event('input'));
    harness.detectChanges();
    await save();

    expect(api.savePreferences).not.toHaveBeenCalled();
    expect(text()).toContain('Enter a whole number of people.');
  });

  it('says it is reading before the record arrives, and never says so visibly', async () => {
    let answer: (value: Outcome<Preferences>) => void = () => undefined;
    api.getPreferences.and.returnValue(new Promise((resolve) => (answer = resolve)));

    await harness.navigateByUrl('/account/preferences');
    harness.detectChanges();

    const status = page().querySelector('[role="status"]')!;
    expect(status.textContent).toContain('Reading your preferences.');
    expect(status.classList).toContain('pc-sr-only');
    expect(page().querySelector('pc-skeleton')).toBeTruthy();
    expect(page().querySelector('form')).toBeNull();

    answer({ ok: true, value: preferences() });
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();

    expect(page().querySelector('form')).toBeTruthy();
  });

  it('offers to try again when it could not read at all, and shows no form', async () => {
    api.getPreferences.and.resolveTo(refused('network.unavailable', 'PantryCooks could not be reached.'));
    await open();

    expect(page().querySelector('[role="alert"]')?.textContent).toContain('could not read your preferences');
    expect(page().querySelector('form')).toBeNull();

    api.getPreferences.and.resolveTo({ ok: true, value: preferences() });
    page().querySelector<HTMLButtonElement>('[role="alert"] button')!.click();
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();

    expect(page().querySelector('form')).toBeTruthy();
  });

  it('sends nothing while a save is in flight', async () => {
    let answer: (value: Outcome<Preferences>) => void = () => undefined;
    api.savePreferences.and.returnValue(new Promise((resolve) => (answer = resolve)));
    await open();

    page()
      .querySelector<HTMLFormElement>('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    harness.detectChanges();
    page()
      .querySelector<HTMLFormElement>('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    harness.detectChanges();

    expect(api.savePreferences).toHaveBeenCalledTimes(1);
    expect(page().querySelector('button[type="submit"]')?.getAttribute('aria-busy')).toBe('true');

    answer({ ok: true, value: preferences({ version: 'saved' }) });
    await settle();
    harness.detectChanges();
  });
});
