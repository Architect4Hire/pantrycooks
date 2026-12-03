import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../models/account.models';
import { PreferenceChoices, Preferences, decodePreferences } from '../../../models/preferences.models';
import { PreferencesApiService } from '../../../services/preferences-api.service';
import { PreferencesComponent } from './preferences.component';

const CHOICES: PreferenceChoices = {
  diets: [
    { key: 'vegetarian', label: 'Vegetarian' },
    { key: 'vegan', label: 'Vegan' },
  ],
  allergens: [
    { key: 'milk', label: 'Milk' },
    { key: 'peanuts', label: 'Peanuts' },
  ],
  skillLevels: [
    { key: 'beginner', label: 'Beginner' },
    { key: 'advanced', label: 'Advanced' },
  ],
  unitSystems: [
    { key: 'us', label: 'US' },
    { key: 'metric', label: 'Metric' },
  ],
  maxDislikes: 2,
  dislikeMaxLength: 10,
  minHouseholdSize: 1,
  maxHouseholdSize: 12,
};

const SAVED: Preferences = {
  version: 3,
  diets: ['vegan'],
  allergens: ['peanuts'],
  dislikes: ['olives'],
  skillLevel: 'beginner',
  unitSystem: 'us',
  householdSize: 2,
};

const ok = <T>(value: T): Outcome<T> => ({ ok: true, value });

function refused(
  status: number,
  code: string,
  title: string,
  fieldErrors: Record<string, string[]> = {},
): Outcome<never> {
  const problem: Problem = { status, code, title, fieldErrors, retry: status === 409 ? 'reread' : 'none' };
  return { ok: false, problem };
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('the preferences page (RP.0.7)', () => {
  let api: jasmine.SpyObj<PreferencesApiService>;
  let harness: RouterTestingHarness;

  const page = () => harness.routeNativeElement as HTMLElement;
  const text = () => page().textContent?.replace(/\s+/g, ' ') ?? '';
  const control = (selector: string) => page().querySelector<HTMLInputElement>(selector)!;
  const render = async () => {
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    await settle();
    harness.detectChanges();
  };
  const open = async () => {
    await harness.navigateByUrl('/account/preferences');
    await render();
  };
  const tick = async (selector: string) => {
    control(selector).click();
    await render();
  };
  const type = async (selector: string, value: string) => {
    const field = control(selector);
    field.value = value;
    field.dispatchEvent(new Event('input'));
    await render();
  };
  const submit = async () => {
    page()
      .querySelector<HTMLFormElement>('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await render();
  };

  beforeEach(async () => {
    api = jasmine.createSpyObj<PreferencesApiService>('PreferencesApiService', [
      'getPreferences',
      'savePreferences',
      'getChoices',
    ]);
    api.getChoices.and.resolveTo(ok(CHOICES));
    api.getPreferences.and.resolveTo(ok(SAVED));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'account/preferences', component: PreferencesComponent }]),
        { provide: PreferencesApiService, useValue: api },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  it('draws the shape of the form while it loads, then the saved answers', async () => {
    let answer!: (value: Outcome<Preferences>) => void;
    api.getPreferences.and.returnValue(new Promise((resolve) => (answer = resolve)));

    await harness.navigateByUrl('/account/preferences');
    harness.detectChanges();
    expect(page().querySelector('[aria-busy="true"] pc-skeleton')).not.toBeNull();
    expect(page().querySelector('form')).toBeNull();

    answer(ok(SAVED));
    await render();

    expect(control('input[value="vegan"]').checked).toBeTrue();
    expect(control('input[value="peanuts"]').checked).toBeTrue();
    expect(control('input[value="beginner"]').checked).toBeTrue();
    expect(control('input[value="us"]').checked).toBeTrue();
    expect(control('#preferences-household-size').value).toBe('2');
    expect(text()).toContain('olives');
    expect(text()).not.toContain('Unsaved changes');
  });

  it('says it could not load, and loads again when asked', async () => {
    api.getPreferences.and.resolveTo(refused(503, 'network.unavailable', 'PantryCooks could not be reached.'));
    await open();

    expect(page().querySelector('[role="alert"]')?.textContent).toContain('PantryCooks could not be reached.');
    expect(page().querySelector('form')).toBeNull();

    api.getPreferences.and.resolveTo(ok(SAVED));
    page().querySelector<HTMLButtonElement>('[role="alert"] button')!.click();
    await render();

    expect(page().querySelector('form')).not.toBeNull();
  });

  it('sends the whole record with the version it was read at, and says when it is saved', async () => {
    api.savePreferences.and.callFake((sent) => Promise.resolve(ok({ ...sent, version: 4 })));
    await open();

    await tick('input[value="milk"]');
    await tick('input[value="metric"]');
    await type('#preferences-household-size', '');
    expect(text()).toContain('Unsaved changes');

    await submit();

    expect(api.savePreferences).toHaveBeenCalledOnceWith({
      version: 3,
      diets: ['vegan'],
      allergens: jasmine.arrayWithExactContents(['peanuts', 'milk']),
      dislikes: ['olives'],
      skillLevel: 'beginner',
      unitSystem: 'metric',
      householdSize: null,
    });
    expect(text()).toContain('Saved.');
    expect(text()).not.toContain('Unsaved changes');
  });

  it('adds a dislike with Enter, refuses a repeat, and removes one by its named button', async () => {
    // Attached, so focus can land on a real element in the document.
    document.body.appendChild(harness.fixture.nativeElement as HTMLElement);
    await open();

    await type('#preferences-dislike', 'Cilantro');
    control('#preferences-dislike').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    await render();
    expect(text()).toContain('Cilantro');
    expect(control('#preferences-dislike').value).toBe('');

    await type('#preferences-dislike', 'OLIVES');
    page().querySelector<HTMLButtonElement>('.pc-actions button[type="button"]')!.click();
    await render();
    expect(text()).toContain('That one is already on your list.');

    page().querySelector<HTMLButtonElement>('button[aria-label="Remove olives"]')!.click();
    await render();
    expect(text()).not.toContain('olives');
    expect(document.activeElement?.id).toBe('preferences-dislike');
    (harness.fixture.nativeElement as HTMLElement).remove();
  });

  it('says the list is full at the limit, and adds nothing more', async () => {
    api.getPreferences.and.resolveTo(ok({ ...SAVED, dislikes: ['olives', 'liver'] }));
    await open();
    expect(text()).toContain('Your list is full.');

    await type('#preferences-dislike', 'tofu');
    control('#preferences-dislike').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    await render();

    expect(text()).not.toContain('tofu');
    expect(page().querySelectorAll('pc-token-chip').length).toBe(2);
  });

  it('puts a refusal on its field and keeps every edit', async () => {
    api.savePreferences.and.resolveTo(
      refused(400, 'account.preferences.invalid', 'Check the highlighted fields.', {
        householdSize: ['Choose between 1 and 12 people.'],
      }),
    );
    await open();

    await type('#preferences-household-size', '40');
    await submit();

    expect(text()).toContain('Choose between 1 and 12 people.');
    expect(text()).toContain('Check the highlighted fields.');
    expect(control('#preferences-household-size').value).toBe('40');
  });

  it('takes the latest version after a stale save and keeps what the person chose', async () => {
    api.savePreferences.and.resolveTo(
      refused(409, 'account.preferences.stale.conflict', 'Your preferences were changed somewhere else.'),
    );
    await open();
    await tick('input[value="milk"]');

    api.getPreferences.and.resolveTo(ok({ ...SAVED, version: 5, diets: ['vegetarian'] }));
    await submit();

    expect(text()).toContain('Your changes are still here');
    expect(control('input[value="milk"]').checked).toBeTrue();
    expect(control('input[value="vegan"]').checked).toBeTrue();

    api.savePreferences.and.callFake((sent) => Promise.resolve(ok({ ...sent, version: 6 })));
    await submit();
    expect(api.savePreferences.calls.mostRecent().args[0].version).toBe(5);
  });

  it('makes a first save from version 0', async () => {
    api.getPreferences.and.resolveTo(
      ok({
        version: 0,
        diets: [],
        allergens: [],
        dislikes: [],
        skillLevel: null,
        unitSystem: 'us',
        householdSize: null,
      }),
    );
    api.savePreferences.and.callFake((sent) => Promise.resolve(ok({ ...sent, version: 1 })));
    await open();

    await tick('input[value="peanuts"]');
    await submit();

    expect(api.savePreferences.calls.mostRecent().args[0]).toEqual(
      jasmine.objectContaining({ version: 0, allergens: ['peanuts'], skillLevel: null, householdSize: null }),
    );
  });

  it('asks for a whole number of people before sending anything', async () => {
    await open();

    await type('#preferences-household-size', '2.5');
    await submit();

    expect(api.savePreferences).not.toHaveBeenCalled();
    expect(text()).toContain('Enter a whole number of people, or leave it empty.');
  });

  it('decodes only a well-formed record', () => {
    expect(decodePreferences({ ...SAVED })).toEqual(SAVED);
    expect(decodePreferences({ ...SAVED, allergens: 'peanuts' })).toBeNull();
    expect(decodePreferences({ ...SAVED, version: '3' })).toBeNull();
    expect(decodePreferences({ version: 3, diets: [], allergens: [], dislikes: [], unitSystem: 'us' })).toBeNull();
    expect(decodePreferences({ ...SAVED, skillLevel: null, householdSize: null })).toEqual({
      ...SAVED,
      skillLevel: null,
      householdSize: null,
    });
  });
});
