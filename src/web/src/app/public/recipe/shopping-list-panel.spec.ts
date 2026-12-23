import { Component, PLATFORM_ID, signal } from '@angular/core';
import { ComponentFixture } from '@angular/core/testing';
import { TestBed } from '@angular/core/testing';

import { LastHousehold } from '../../core/household/last-household';
import { NO_ANSWER, Outcome, Problem } from '../../models/account.models';
import { RecipeLine } from '../../models/recipe.models';
import { AddedToList, ShoppingList } from '../../models/shopping-list.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';
import { pressKey } from '../../core/household/press-key';
import { ShoppingListPanelComponent, shownWords, toBuyWords } from './shopping-list-panel.component';

const LINES: readonly RecipeLine[] = [
  {
    id: 'l1',
    text: '2 cups milk',
    scaled: { state: 'scaled', amount: '720 ml', rest: 'milk', notes: [] },
    ingredientKey: 'milk',
    optional: false,
  },
  { id: 'l2', text: '3 eggs', scaled: null, ingredientKey: 'egg', optional: false },
  { id: 'l3', text: '1 tbsp chives', scaled: null, ingredientKey: 'chives', optional: true },
];

function list(over: Partial<ShoppingList> = {}): ShoppingList {
  return {
    id: 'list-1',
    name: 'Shopping list',
    toBuy: 0,
    ticked: 0,
    maxLines: 500,
    lines: [],
    recipes: [],
    items: [],
    store: null,
    aisles: [],
    ...over,
  };
}

const ok = <T>(value: T): Promise<Outcome<T>> => Promise.resolve({ ok: true, value });

@Component({
  imports: [ShoppingListPanelComponent],
  template: `<pc-shopping-list-panel
    recipeId="r1"
    title="Pancakes"
    [lines]="lines"
    [servings]="servings()"
    [units]="units()"
  />`,
})
class Host {
  readonly lines = LINES;
  readonly servings = signal<number | null>(6);
  readonly units = signal<'us' | 'metric' | null>('metric');
}

describe('ShoppingListPanelComponent (SL-01, RP.5.2)', () => {
  let session: ReturnType<typeof signal<SessionState>>;
  let households: jasmine.SpyObj<HouseholdsApiService>;
  let lists: jasmine.SpyObj<ShoppingListsApiService>;
  let remembered: string | null;
  let fixture: ComponentFixture<Host>;

  async function render(status: SessionState['status'] = 'signed-in', platform = 'browser'): Promise<HTMLElement> {
    session = signal<SessionState>(
      status === 'signed-in' ? { status, displayName: 'Robert' } : ({ status } as SessionState),
    );
    TestBed.configureTestingModule({
      imports: [Host],
      providers: [
        { provide: PLATFORM_ID, useValue: platform },
        { provide: SessionService, useValue: { session, ensureChecked: () => Promise.resolve() } },
        { provide: HouseholdsApiService, useValue: households },
        { provide: ShoppingListsApiService, useValue: lists },
        { provide: LastHousehold, useValue: { get: () => remembered, set: (slug: string) => (remembered = slug) } },
      ],
    });
    fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    for (let i = 0; i < 8; i++) {
      await fixture.whenStable();
      fixture.detectChanges();
    }
    return fixture.nativeElement as HTMLElement;
  }

  const said = (el: Element): string => (el.textContent ?? '').replace(/\s+/g, ' ');
  const button = (words: string): HTMLButtonElement =>
    [...document.querySelectorAll<HTMLButtonElement>('button')].find(
      (item) => (item.textContent ?? '').replace(/\s+/g, ' ').trim() === words,
    )!;

  async function settle(): Promise<void> {
    for (let i = 0; i < 8; i++) {
      await fixture.whenStable();
      fixture.detectChanges();
    }
  }

  beforeEach(() => {
    remembered = null;
    households = jasmine.createSpyObj<HouseholdsApiService>('HouseholdsApiService', ['list']);
    lists = jasmine.createSpyObj<ShoppingListsApiService>('ShoppingListsApiService', ['lists', 'get', 'addRecipe']);
    households.list.and.returnValue(
      ok({
        households: [
          { slug: 'mine', name: 'My kitchen', kind: 'personal', role: 'owner', memberCount: 1 },
          { slug: 'felkins', name: 'The Felkins', kind: 'shared', role: 'member', memberCount: 3 },
        ],
        mayAddMore: true,
      }),
    );
    // My kitchen keeps one list; The Felkins keep two (RP.5.5).
    lists.lists.and.callFake((slug) =>
      ok(
        slug === 'mine'
          ? [{ id: 'list-1', name: 'Shopping list', toBuy: 0, ticked: 0 }]
          : [
              { id: 'list-2', name: 'Shopping list', toBuy: 0, ticked: 0 },
              { id: 'list-3', name: 'Costco', toBuy: 0, ticked: 0 },
            ],
      ),
    );
    lists.get.and.callFake((_slug, listId) =>
      ok(list({ id: listId, name: listId === 'list-3' ? 'Costco' : 'Shopping list', toBuy: 12 })),
    );
  });

  it('says its words for words: the line as the page shows it, and the count', () => {
    expect(shownWords(LINES[0])).toBe('720 ml milk');
    expect(shownWords(LINES[1])).toBe('3 eggs');
    expect(toBuyWords(0)).toBe('Nothing to buy yet');
    expect(toBuyWords(1)).toBe('1 thing to buy');
  });

  it('asks a visitor to sign in and reads nothing', async () => {
    const el = await render('signed-out');

    expect(said(el)).toContain('Sign in to put what you need');
    expect(households.list).not.toHaveBeenCalled();
  });

  it('reads nothing on the server, signed in or not', async () => {
    await render('signed-in', 'server');

    expect(households.list).not.toHaveBeenCalled();
  });

  it('starts on the list used last on this browser, and says what is on it', async () => {
    remembered = 'felkins/list-3';
    lists.get.and.returnValue(
      ok(
        list({
          id: 'list-3',
          name: 'Costco',
          toBuy: 12,
          recipes: [{ recipeId: 'r1', title: 'Pancakes', slug: 'p', lines: 2 }],
        }),
      ),
    );
    const el = await render();

    expect(lists.get).toHaveBeenCalledOnceWith('felkins', 'list-3');
    expect(said(el)).toContain('12 things to buy on Costco for The Felkins.');
    expect(said(el)).toContain('2 from this recipe are on it already.');
    expect(el.querySelector('a[href="/app/households/felkins/shopping-lists/list-3"]')).not.toBeNull();
  });

  it('takes a household remembered from before named lists as that household’s first list', async () => {
    remembered = 'felkins';
    await render();

    expect(lists.get).toHaveBeenCalledOnceWith('felkins', 'list-2');
  });

  it('offers every list, grouped by household', async () => {
    await render();
    button('Add ingredients').click();
    await settle();

    const select = document.querySelector<HTMLSelectElement>('#list-choice')!;
    expect([...select.querySelectorAll('optgroup')].map((group) => group.label)).toEqual(['My kitchen', 'The Felkins']);
    expect([...select.options].map((option) => option.textContent!.trim())).toEqual([
      'Shopping list',
      'Shopping list',
      'Costco',
    ]);
    expect(select.value).toBe('mine/list-1');
  });

  it('opens with every line ticked but the optional ones, and sends the page’s count, its units and the ticks', async () => {
    const added: AddedToList = { added: 1, list: list({ toBuy: 13 }) };
    lists.addRecipe.and.returnValue(ok(added));
    const el = await render();

    button('Add ingredients').click();
    await settle();
    const boxes = [...document.querySelectorAll<HTMLInputElement>('[role="dialog"] input[type="checkbox"]')];
    expect(boxes.map((box) => box.checked)).toEqual([true, true, false]);
    expect(said(document.body)).toContain('1 tbsp chives (optional)');
    expect(button('Add 2 to the list')).toBeDefined();

    // Untick the eggs; send.
    boxes[1].click();
    await settle();
    button('Add 1 to the list').click();
    await settle();

    const [slug, listId, sent, key] = lists.addRecipe.calls.mostRecent().args;
    expect([slug, listId]).toEqual(['mine', 'list-1']);
    expect(sent).toEqual({ recipeId: 'r1', servings: 6, units: 'metric', lineIds: ['l1'] });
    expect(key).toMatch(/^[0-9a-f-]{36}$/);
    expect(said(el)).toContain('Added 1 to Shopping list.');
    expect(remembered).toBe('mine/list-1');
  });

  it('keeps the drawer and the ticks when the recipe changed under it, and says so', async () => {
    const changed: Problem = {
      ...NO_ANSWER,
      status: 409,
      code: 'household.recipe.changed.conflict',
      title: 'This recipe has changed.',
    };
    lists.addRecipe.and.resolveTo({ ok: false, problem: changed });
    await render();

    button('Add ingredients').click();
    await settle();
    button('Add 2 to the list').click();
    await settle();

    expect(said(document.querySelector('[role="dialog"]')!)).toContain('This recipe has changed.');
    expect(
      [...document.querySelectorAll<HTMLInputElement>('[role="dialog"] input[type="checkbox"]')].map(
        (box) => box.checked,
      ),
    ).toEqual([true, true, false]);
  });

  it('says so, and offers to try again, when the list cannot be read', async () => {
    households.list.and.resolveTo({ ok: false, problem: NO_ANSWER });
    const el = await render();

    expect(said(el)).toContain('Your shopping list couldn’t be opened.');
    households.list.and.returnValue(
      ok({
        households: [{ slug: 'mine', name: 'My kitchen', kind: 'personal', role: 'owner', memberCount: 1 }],
        mayAddMore: true,
      }),
    );
    button('Try again').click();
    await settle();
    expect(said(el)).toContain('12 things to buy');
  });

  it('reads the list when a cook signs in after the page was drawn', async () => {
    const el = await render('signed-out');
    session.set({ status: 'signed-in', displayName: 'Robert' });
    await settle();
    TestBed.tick();
    await settle();

    expect(households.list).toHaveBeenCalled();
    expect(said(el)).not.toContain('Sign in to put what you need');
  });

  it('offers no list while another is being read, and a press then adds nowhere', async () => {
    let answer!: (value: Outcome<ShoppingList>) => void;
    await render();
    button('Add ingredients').click();
    await settle();

    lists.get.and.returnValue(new Promise((resolve) => (answer = resolve)));
    const select = document.querySelector<HTMLSelectElement>('#list-choice')!;
    select.value = 'felkins/list-3';
    select.dispatchEvent(new Event('change'));
    await settle();

    // Pressed from the keyboard, which aria-disabled does not stop.
    document.querySelector<HTMLFormElement>('#add-to-list')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    expect(lists.addRecipe).not.toHaveBeenCalled();
    expect(button('Add 2 to the list').getAttribute('aria-disabled')).toBe('true');

    // And a list that could not be opened stays chosen, with nothing to add to.
    answer({ ok: false, problem: NO_ANSWER });
    await settle();
    document.querySelector<HTMLFormElement>('#add-to-list')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    expect(lists.addRecipe).not.toHaveBeenCalled();
    expect(said(document.querySelector('[role="dialog"]')!)).toContain('could not be opened');
  });

  it('starts on the remembered household’s first list when the remembered list has gone', async () => {
    remembered = 'felkins/deleted';
    await render();

    expect(lists.get).toHaveBeenCalledOnceWith('felkins', 'list-2');
  });

  it('says so when a household’s lists could not be read, and offers the rest', async () => {
    lists.lists.and.callFake((slug) =>
      slug === 'mine'
        ? Promise.resolve({ ok: false as const, problem: NO_ANSWER })
        : ok([{ id: 'list-2', name: 'Shopping list', toBuy: 0, ticked: 0 }]),
    );
    await render();
    button('Add ingredients').click();
    await settle();

    expect(said(document.querySelector('[role="dialog"]')!)).toContain('couldn’t be read just now');
    expect(lists.get).toHaveBeenCalledOnceWith('felkins', 'list-2');
  });

  it('sends a new key once the list or the ticks change after a press that failed', async () => {
    lists.addRecipe.and.resolveTo({ ok: false, problem: NO_ANSWER });
    await render();
    button('Add ingredients').click();
    await settle();
    button('Add 2 to the list').click();
    await settle();
    const first = lists.addRecipe.calls.mostRecent().args[3];

    // The same press again is the same request: the same key, so a press that reached the server adds nothing more.
    button('Add 2 to the list').click();
    await settle();
    expect(lists.addRecipe.calls.mostRecent().args[3]).toBe(first);

    const select = document.querySelector<HTMLSelectElement>('#list-choice')!;
    select.value = 'felkins/list-3';
    select.dispatchEvent(new Event('change'));
    await settle();
    button('Add 2 to the list').click();
    await settle();
    const second = lists.addRecipe.calls.mostRecent().args[3];
    expect(second).not.toBe(first);

    document.querySelectorAll<HTMLInputElement>('[role="dialog"] input[type="checkbox"]')[1].click();
    await settle();
    button('Add 1 to the list').click();
    await settle();
    expect(lists.addRecipe.calls.mostRecent().args[3]).not.toBe(second);
  });

  it('makes a key on an origin with no randomUUID', () => {
    const original = globalThis.crypto.randomUUID;
    Object.defineProperty(globalThis.crypto, 'randomUUID', { value: undefined, configurable: true });
    try {
      expect(pressKey()).toMatch(/^[0-9a-f]{32}$/);
    } finally {
      Object.defineProperty(globalThis.crypto, 'randomUUID', { value: original, configurable: true });
    }
  });
});
