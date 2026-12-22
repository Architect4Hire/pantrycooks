import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER, Outcome } from '../../models/account.models';
import {
  ShoppingList,
  ShoppingListItem,
  decodeAddedToList,
  decodeShoppingList,
  decodeShoppingLists,
} from '../../models/shopping-list.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';
import { ShoppingListComponent } from './shopping-list.component';

const PANCAKES = { recipeId: 'r1', title: 'Pancakes', slug: 'pancakes' };
const CREPES = { recipeId: 'r2', title: 'Crepes', slug: 'crepes' };

/** Milk from two recipes, one line on the list: the server's total, and each recipe's own amount (RP.5.3). */
const MILK: ShoppingListItem = {
  key: 'i:milk',
  name: 'Milk',
  entries: [
    {
      key: 'i:milk/volume/to-buy',
      words: null,
      amount: '950 ml',
      about: false,
      checked: false,
      from: [
        { lineId: 'a', amount: '480 ml', recipe: PANCAKES },
        { lineId: 'c', amount: '2 cups', recipe: CREPES },
      ],
    },
  ],
};
/** Flour two ways, which a list cannot add up: two lines under one name. */
const FLOUR: ShoppingListItem = {
  key: 'i:flour',
  name: 'Flour',
  entries: [
    {
      key: 'i:flour/volume/to-buy',
      words: null,
      amount: '1 cup',
      about: true,
      checked: false,
      from: [{ lineId: 'b', amount: '1 cup', recipe: PANCAKES }],
    },
    {
      key: 'i:flour/weight/to-buy',
      words: null,
      amount: '200 g',
      about: false,
      checked: false,
      from: [{ lineId: 'd', amount: '200 g', recipe: CREPES }],
    },
  ],
};
const SALT: ShoppingListItem = {
  key: 'i:salt',
  name: 'Salt',
  entries: [
    {
      key: 'i:salt/e/to-buy',
      words: 'Salt, to taste',
      amount: null,
      about: false,
      checked: false,
      from: [{ lineId: 'e', amount: null, recipe: null }],
    },
  ],
};

function list(items: readonly ShoppingListItem[]): ShoppingList {
  const entries = items.flatMap((item) => item.entries);
  const ticked = entries.filter((entry) => entry.checked).length;
  return {
    id: 'list-1',
    name: 'Shopping list',
    toBuy: entries.length - ticked,
    ticked,
    maxLines: 500,
    lines: [],
    recipes: [],
    items,
  };
}

const ticked = (item: ShoppingListItem): ShoppingListItem => ({
  ...item,
  entries: item.entries.map((entry) => ({ ...entry, checked: true, key: entry.key.replace('to-buy', 'ticked') })),
});

const ok = <T>(value: T): Promise<Outcome<T>> => Promise.resolve({ ok: true, value });

describe('shopping list models', () => {
  it('decode what the server answers and refuse what is not one', () => {
    expect(decodeShoppingLists({ lists: [{ id: 'l', name: 'Shopping list', toBuy: 2, ticked: 1 }] })?.[0].toBuy).toBe(
      2,
    );
    expect(decodeShoppingList(list([MILK, FLOUR, SALT]))).toEqual(list([MILK, FLOUR, SALT]));
    expect(decodeAddedToList({ added: 2, list: list([MILK]) })?.added).toBe(2);

    const milk = MILK.entries[0];
    expect(decodeShoppingLists({ lists: [{ id: 'l' }] })).toBeNull();
    expect(decodeShoppingList({ ...list([MILK]), items: undefined })).toBeNull();
    expect(
      decodeShoppingList({ ...list([MILK]), items: [{ ...MILK, entries: [{ ...milk, about: 'no' }] }] }),
    ).toBeNull();
    expect(decodeShoppingList(list([{ ...MILK, entries: [{ ...milk, from: [] }] }]))).toBeNull();
    expect(decodeShoppingList(list([{ ...MILK, entries: [] }]))).toBeNull();
    expect(decodeShoppingList({ ...list([MILK]), toBuy: -1 })).toBeNull();
    expect(decodeAddedToList({ list: list([]) })).toBeNull();
  });
});

describe('ShoppingListComponent (SL-01, RP.5.2; SL-02, RP.5.3)', () => {
  let api: jasmine.SpyObj<ShoppingListsApiService>;
  let harness: RouterTestingHarness;

  async function open(items: readonly ShoppingListItem[]): Promise<HTMLElement> {
    api.get.and.returnValue(ok(list(items)));
    harness = await RouterTestingHarness.create('/households/felkins/shopping-list');
    await settle();
    return harness.routeNativeElement!;
  }

  async function settle(): Promise<void> {
    for (let i = 0; i < 3; i++) {
      await harness.fixture.whenStable();
      harness.detectChanges();
    }
  }

  const said = (el: Element): string => (el.textContent ?? '').replace(/\s+/g, ' ');
  const rows = (el: HTMLElement): string[] => [...el.querySelectorAll('pc-check-row')].map(said);
  const boxes = (el: HTMLElement): HTMLInputElement[] => [
    ...el.querySelectorAll<HTMLInputElement>('pc-check-row input'),
  ];

  beforeEach(() => {
    api = jasmine.createSpyObj<ShoppingListsApiService>('ShoppingListsApiService', [
      'lists',
      'get',
      'checkLines',
      'removeLines',
    ]);
    api.lists.and.returnValue(ok([{ id: 'list-1', name: 'Shopping list', toBuy: 0, ticked: 0 }]));
    const households = jasmine.createSpyObj<HouseholdsApiService>('HouseholdsApiService', ['get']);
    households.get.and.resolveTo({
      ok: true,
      value: {
        slug: 'felkins',
        name: 'The Felkins',
        kind: 'shared',
        role: 'member',
        version: 1,
        maxMembers: 12,
        members: [],
        invitations: [],
      },
    });
    TestBed.configureTestingModule({
      providers: [
        { provide: ShoppingListsApiService, useValue: api },
        { provide: HouseholdsApiService, useValue: households },
        provideRouter([{ path: 'households/:slug/shopping-list', component: ShoppingListComponent }]),
      ],
    });
  });

  it('draws one line for a total, with each recipe and the amount it asked for beside it', async () => {
    const el = await open([MILK, FLOUR, SALT]);

    expect(said(el)).toContain('For The Felkins.');
    expect(said(el)).toContain('4 things to buy.');
    const [milk, cup, grams, salt] = rows(el);
    expect(milk).toContain('950 ml');
    expect(milk).toContain('Milk');
    expect(milk).toContain('Pancakes 480 ml');
    expect(milk).toContain('Pancakes 480 ml, Crepes 2 cups');

    // Amounts that cannot be added up are two lines under one name; a total rounded far says "about".
    expect(cup).toContain('about 1 cup');
    expect(cup).toContain('Flour');
    expect(grams).toContain('200 g');
    expect(grams).toContain('Flour');
    expect(salt).toContain('Salt, to taste');

    expect(el.querySelector<HTMLAnchorElement>('a[href="/recipes/crepes"]')!.textContent).toContain('Crepes');
    expect(el.querySelector('[aria-label="Remove Milk"]')).not.toBeNull();
    expect(el.querySelector('[aria-label="Remove Salt, to taste"]')).not.toBeNull();
  });

  it('ticks every line of a total in one press, at once, and keeps what the server says', async () => {
    api.checkLines.and.returnValue(ok(list([ticked(MILK), SALT])));
    const el = await open([MILK, SALT]);
    const box = boxes(el)[0];

    box.focus();
    box.click();
    await settle();

    expect(api.checkLines).toHaveBeenCalledOnceWith('felkins', 'list-1', ['a', 'c'], true);
    expect(boxes(el)[0].checked).toBeTrue();
    expect(said(el)).toContain('1 thing to buy, 1 ticked off.');

    // The row is the same row, so a keyboard user ticking down the list keeps their place.
    expect(boxes(el)[0]).toBe(box);
    expect(document.activeElement).toBe(box);
  });

  it('puts a tick back, and says why, when the server refuses it', async () => {
    api.checkLines.and.resolveTo({ ok: false, problem: { ...NO_ANSWER, title: 'PantryCooks could not be reached.' } });
    const el = await open([MILK]);

    boxes(el)[0].click();
    await settle();

    expect(boxes(el)[0].checked).toBeFalse();
    expect(said(el)).toContain('PantryCooks could not be reached.');
    expect(said(el)).toContain('1 thing to buy.');
  });

  it('takes every line of a total off, and says so', async () => {
    api.removeLines.and.returnValue(ok(list([FLOUR])));
    const el = await open([MILK, FLOUR]);

    const remove = el.querySelector<HTMLButtonElement>('[aria-label="Remove Milk"]')!;
    remove.focus();
    remove.click();
    await settle();

    expect(document.activeElement).toBe(boxes(el)[0]);
    expect(api.removeLines).toHaveBeenCalledOnceWith('felkins', 'list-1', ['a', 'c']);
    // The removed row's place is taken by the next, and so is the focus a keyboard user had on it.
    expect(rows(el).length).toBe(2);
    expect(said(el)).toContain('Milk is off the list, for all 2 recipes.');
  });

  it('shows the empty list when the last thing comes off', async () => {
    api.removeLines.and.returnValue(ok(list([])));
    const el = await open([SALT]);

    el.querySelector<HTMLButtonElement>('[aria-label="Remove Salt, to taste"]')!.click();
    await settle();

    expect(said(el)).toContain('Nothing on the list');
  });

  it('says what to do with an empty list', async () => {
    const el = await open([]);

    expect(said(el)).toContain('Nothing on the list');
    expect(el.querySelector('a[href="/search"]')).not.toBeNull();
  });

  it('offers to try again when it cannot be read', async () => {
    api.lists.and.resolveTo({ ok: false, problem: NO_ANSWER });
    const el = await open([]);

    expect(said(el)).toContain('could not be reached');
    expect([...el.querySelectorAll('button')].some((item) => said(item).includes('Try again'))).toBeTrue();
  });

  it('reads the list again when the address moves to another household', async () => {
    await open([MILK]);
    api.get.and.returnValue(ok(list([SALT])));

    await harness.navigateByUrl('/households/other/shopping-list');
    await settle();

    expect(api.lists.calls.mostRecent().args).toEqual(['other']);
    expect(rows(harness.routeNativeElement!).join()).toContain('Salt, to taste');
  });

  it('says so, and does not claim the line is gone, when the household is no longer the cook’s', async () => {
    api.removeLines.and.resolveTo({
      ok: false,
      problem: {
        ...NO_ANSWER,
        status: 404,
        code: 'household.not_found',
        title: 'There is no such household, or you are not in it.',
      },
    });
    const el = await open([MILK]);

    el.querySelector<HTMLButtonElement>('[aria-label="Remove Milk"]')!.click();
    await settle();

    expect(said(el)).toContain('There is no such household');
    expect(said(el)).not.toContain('off the list');
  });
});
