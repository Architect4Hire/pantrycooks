import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../models/account.models';
import { RecipeTest, RecipeTestDesk, RecipeTestSubject } from '../../../models/recipe-test.models';
import { RecipeTestsApiService } from '../../../services/recipe-tests-api.service';
import { TestKitchenComponent } from './test-kitchen/test-kitchen.component';

const TESTED: RecipeTest = {
  recipeId: 'r1',
  recipeTitle: 'Roast chicken with lemon',
  recipeSlug: 'roast-chicken-with-lemon',
  state: 'tested',
  testedAt: '2026-12-10T09:00:00Z',
  notes: 'Dry the skin before it goes in.',
  testerAccountId: 'a1',
  updatedAt: '2026-12-10T09:00:00Z',
  version: 1,
  editable: true,
};

const WITHDRAWN: RecipeTest = {
  ...TESTED,
  recipeId: 'r2',
  recipeTitle: 'Winter stew',
  recipeSlug: 'winter-stew',
  state: 'withdrawn',
  testedAt: null,
  notes: null,
  updatedAt: '2026-12-11T09:00:00Z',
  version: 4,
};

const DESK: RecipeTestDesk = { tests: [WITHDRAWN, TESTED], nextCursor: 'bmV4dA' };

const UNTESTED: RecipeTestSubject = {
  recipeId: 'r3',
  title: 'Rosemary focaccia',
  slug: 'focaccia',
  status: 'published',
  test: null,
  editable: true,
  markedAt: null,
};

const ok = <T>(value: T): Outcome<T> => ({ ok: true, value });

function refused(
  status: number,
  code: string,
  title: string,
  fieldErrors: Record<string, string[]> = {},
): Outcome<never> {
  const retry = status === 409 ? 'reread' : status === 503 ? 'later' : 'none';
  const problem: Problem = { status, code, title, fieldErrors, retry };
  return { ok: false, problem };
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('the test kitchen (ED-01, RP.4.2)', () => {
  let api: jasmine.SpyObj<RecipeTestsApiService>;
  let harness: RouterTestingHarness;

  const page = () => harness.routeNativeElement as HTMLElement;
  const text = () => page().textContent?.replace(/\s+/g, ' ') ?? '';
  const everywhere = () => `${page().textContent ?? ''} ${document.body.textContent ?? ''}`.replace(/\s+/g, ' ');
  const render = async () => {
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    await settle();
    harness.detectChanges();
  };
  const open = async () => {
    await harness.navigateByUrl('/admin/cms/test-kitchen');
    await render();
  };
  /** A drawer moves itself to `<body>`, so its controls are looked for there as well. */
  const button = (label: string) =>
    [...document.querySelectorAll<HTMLButtonElement>('button')].find(
      (candidate) => candidate.textContent?.trim() === label,
    );
  const press = async (label: string) => {
    button(label)!.click();
    await render();
  };
  const type = async (value: string) => {
    const field = document.querySelector<HTMLTextAreaElement>('#kitchen-notes')!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
    await render();
  };
  const search = async (slug: string) => {
    const field = page().querySelector<HTMLInputElement>('input[type="search"]')!;
    field.value = slug;
    field.dispatchEvent(new Event('input'));
    await render();
    await press('Find the recipe');
  };

  beforeEach(async () => {
    api = jasmine.createSpyObj<RecipeTestsApiService>('RecipeTestsApiService', [
      'list',
      'findRecipe',
      'record',
      'withdraw',
    ]);
    api.list.and.resolveTo(ok(DESK));
    api.findRecipe.and.resolveTo(ok(UNTESTED));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'admin/cms/test-kitchen', component: TestKitchenComponent }]),
        { provide: RecipeTestsApiService, useValue: api },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  it('shows every verdict with the state and the date the server gave', async () => {
    await open();

    expect(api.list).toHaveBeenCalledWith(null, null);
    expect(
      [...page().querySelectorAll<HTMLElement>('.verdict-title')].map((entry) => entry.textContent?.trim()),
    ).toEqual(['Winter stew', 'Roast chicken with lemon']);
    expect(text()).toContain('Tested');
    expect(text()).toContain('Withdrawn');
    expect(text()).toContain('Dry the skin before it goes in.');
    expect(text()).toContain('Showing the first 2 recipes.');
  });

  it('narrows to one state, as its own read', async () => {
    await open();

    await press('Tested');
    expect(api.list).toHaveBeenCalledWith('tested', null);

    await press('Everything');
    expect(api.list).toHaveBeenCalledWith(null, null);
  });

  it('finds a recipe by the address on its page and opens it with nothing recorded', async () => {
    await open();
    await search('focaccia');

    expect(api.findRecipe).toHaveBeenCalledWith('focaccia');
    expect(everywhere()).toContain('Rosemary focaccia');
    expect(button('Mark it tested')).toBeTruthy();
    expect(button('Withdraw the verdict')).toBeFalsy();
  });

  it('records the verdict from version 0 for a recipe the kitchen has never recorded', async () => {
    api.record.and.resolveTo(ok({ ...TESTED, recipeId: 'r3', recipeTitle: 'Rosemary focaccia' }));

    await open();
    await search('focaccia');
    await type('A wetter dough than you think.');
    await press('Mark it tested');

    expect(api.record).toHaveBeenCalledWith('r3', 0, 'A wetter dough than you think.');
    expect(text()).toContain('Recorded: Rosemary focaccia is tested.');

    // The list is read again, so the verdict that was just recorded is on it.
    expect(api.list).toHaveBeenCalledTimes(2);
  });

  it('opens a verdict already on the list without asking the recipe library again', async () => {
    await open();
    const asked = api.findRecipe.calls.count();

    await press('Open');

    expect(api.findRecipe.calls.count()).toBe(asked);
    expect(everywhere()).toContain('Winter stew');
  });

  it('offers withdrawing only where the kitchen has a verdict standing', async () => {
    api.withdraw.and.resolveTo(ok({ ...TESTED, state: 'withdrawn', testedAt: null, notes: null, version: 2 }));

    await open();

    // The second card is the tested one; its drawer offers both.
    [...document.querySelectorAll<HTMLButtonElement>('button')]
      .filter((candidate) => candidate.textContent?.trim() === 'Open')[1]
      .click();
    await render();

    expect(button('Withdraw the verdict')).toBeTruthy();
    await press('Withdraw the verdict');

    expect(api.withdraw).toHaveBeenCalledWith('r1', 1);
    expect(text()).toContain('no longer carries the mark');
  });

  it('says what the server refused and keeps the words that were typed', async () => {
    api.record.and.resolveTo(
      refused(400, 'editorial.recipe-test.invalid', 'Those notes are longer than the desk holds.', {
        notes: ['Keep them to 2000 characters.'],
      }),
    );

    await open();
    await search('focaccia');
    await type('Far too long.');
    await press('Mark it tested');

    expect(everywhere()).toContain('Those notes are longer than the desk holds.');
    expect(everywhere()).toContain('Keep them to 2000 characters.');
    expect(document.querySelector<HTMLTextAreaElement>('#kitchen-notes')!.value).toBe('Far too long.');
  });

  it('reads the recipe again when the server says the verdict is stale', async () => {
    api.record.and.resolveTo(
      refused(409, 'editorial.recipe-test.stale.conflict', 'Somebody else changed this verdict.'),
    );

    await open();
    await search('focaccia');
    const asked = api.findRecipe.calls.count();
    await press('Mark it tested');

    // A stale version is a sentence and a way forward: the drawer is read again rather than left a dead end.
    expect(everywhere()).toContain('Somebody else changed this verdict.');
    expect(api.findRecipe.calls.count()).toBe(asked + 1);
  });

  it('tells a recipe nobody has from one the kitchen does not test, in the server’s own words', async () => {
    api.findRecipe.and.resolveTo(
      refused(
        422,
        'editorial.recipe-test.not_testable.unprocessable',
        'A recipe from ‘community’ is not one the test kitchen marks tested.',
      ),
    );

    await open();
    await search('somebody-elses');

    expect(text()).toContain('is not one the test kitchen marks tested');
  });

  it('says when the recipe library cannot be reached, and does not read again', async () => {
    api.findRecipe.and.resolveTo(
      refused(503, 'editorial.recipe-test.recipes.unavailable', 'The recipe library could not be reached.'),
    );

    await open();
    await search('focaccia');

    // `later` is not `reread`: there is nothing to read again, and nothing was written.
    expect(text()).toContain('The recipe library could not be reached.');
    expect(api.record).not.toHaveBeenCalled();
    expect(api.findRecipe).toHaveBeenCalledTimes(1);
  });

  it('says when a recipe already shows the badge with no verdict of ours behind it', async () => {
    api.findRecipe.and.resolveTo(ok({ ...UNTESTED, markedAt: '2026-11-01T00:00:00Z' }));

    await open();
    await search('focaccia');

    expect(everywhere()).toContain('This recipe already shows the badge');
    expect(button('Mark it tested')).toBeTruthy();
  });

  it('says in words that recording is the test kitchen’s when the server refuses the caller', async () => {
    api.findRecipe.and.resolveTo(
      refused(403, 'editorial.item.forbidden', 'Marking a recipe tested is the test kitchen’s.'),
    );

    await open();
    await search('focaccia');

    expect(text()).toContain('Ask a platform administrator for the Test kitchen role.');
  });

  it('shows the kitchen’s words to a member of the desk who may not write them', async () => {
    api.list.and.resolveTo(ok({ tests: [{ ...TESTED, editable: false }], nextCursor: null }));

    await open();
    await press('Read');

    // Readable to the whole desk, writable by the kitchen: the server says which, and the page draws it.
    expect(everywhere()).toContain('Dry the skin before it goes in.');
    expect(button('Mark it tested')).toBeFalsy();
    expect(button('Withdraw the verdict')).toBeFalsy();
    expect(document.querySelector('#kitchen-notes')).toBeNull();
  });

  it('says when the kitchen has cooked nothing yet', async () => {
    api.list.and.resolveTo(ok({ tests: [], nextCursor: null }));

    await open();

    expect(text()).toContain('Nothing cooked yet');
  });

  it('says when the desk itself could not be read, and offers a retry only where one helps', async () => {
    api.list.and.resolveTo(refused(503, 'editorial.recipe-test.recipes.unavailable', 'The desk is not answering.'));

    await open();

    expect(text()).toContain('The desk is not answering.');
    expect(button('Try again')).toBeTruthy();
  });

  it('reads the next page from the cursor the server gave', async () => {
    await open();
    await press('Load more');

    expect(api.list).toHaveBeenCalledWith(null, 'bmV4dA');
  });
});
