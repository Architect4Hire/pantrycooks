import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER, Outcome } from '../../models/account.models';
import {
  ShoppingList,
  ShoppingListLine,
  decodeAddedToList,
  decodeShoppingList,
  decodeShoppingLists,
} from '../../models/shopping-list.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';
import { ShoppingListComponent } from './shopping-list.component';

const MILK: ShoppingListLine = {
  id: 'a',
  label: 'Milk',
  amount: '720 ml',
  checked: false,
  recipe: { recipeId: 'r1', title: 'Pancakes', slug: 'pancakes' },
};
const FLOUR: ShoppingListLine = {
  id: 'b',
  label: '1 cup plus 2 tbsp flour',
  amount: null,
  checked: false,
  recipe: null,
};

function list(lines: readonly ShoppingListLine[]): ShoppingList {
  const ticked = lines.filter((line) => line.checked).length;
  return {
    id: 'list-1',
    name: 'Shopping list',
    toBuy: lines.length - ticked,
    ticked,
    maxLines: 500,
    lines,
    recipes: [],
  };
}

const ok = <T>(value: T): Promise<Outcome<T>> => Promise.resolve({ ok: true, value });

describe('shopping list models', () => {
  it('decode what the server answers and refuse what is not one', () => {
    expect(decodeShoppingLists({ lists: [{ id: 'l', name: 'Shopping list', toBuy: 2, ticked: 1 }] })?.[0].toBuy).toBe(
      2,
    );
    expect(decodeShoppingList(list([MILK, FLOUR]))).toEqual(list([MILK, FLOUR]));
    expect(decodeAddedToList({ added: 2, list: list([MILK]) })?.added).toBe(2);

    expect(decodeShoppingLists({ lists: [{ id: 'l' }] })).toBeNull();
    expect(decodeShoppingList({ ...list([MILK]), lines: [{ ...MILK, checked: 'yes' }] })).toBeNull();
    expect(decodeShoppingList({ ...list([MILK]), toBuy: -1 })).toBeNull();
    expect(decodeAddedToList({ list: list([]) })).toBeNull();
  });
});

describe('ShoppingListComponent (SL-01, RP.5.2)', () => {
  let api: jasmine.SpyObj<ShoppingListsApiService>;
  let harness: RouterTestingHarness;

  async function open(lines: readonly ShoppingListLine[]): Promise<HTMLElement> {
    api.get.and.returnValue(ok(list(lines)));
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
  const boxes = (el: HTMLElement): HTMLInputElement[] => [
    ...el.querySelectorAll<HTMLInputElement>('pc-check-row input'),
  ];

  beforeEach(() => {
    api = jasmine.createSpyObj<ShoppingListsApiService>('ShoppingListsApiService', ['lists', 'get', 'check', 'remove']);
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

  it('lists each line with its amount and the recipe it came from, and a whole line where its amount is in its words', async () => {
    const el = await open([MILK, FLOUR]);

    expect(said(el)).toContain('For The Felkins.');
    expect(said(el)).toContain('2 things to buy.');
    const rows = [...el.querySelectorAll('pc-check-row')].map(said);
    expect(rows[0]).toContain('720 ml');
    expect(rows[0]).toContain('Milk');
    expect(rows[1]).toContain('1 cup plus 2 tbsp flour');
    expect(el.querySelector<HTMLAnchorElement>('a[href="/recipes/pancakes"]')!.textContent).toContain('Pancakes');
    expect(el.querySelector('[aria-label="Remove Milk"]')).not.toBeNull();
  });

  it('ticks a line at once and keeps what the server says', async () => {
    api.check.and.returnValue(ok({ ...MILK, checked: true }));
    const el = await open([MILK, FLOUR]);

    boxes(el)[0].click();
    await settle();

    expect(api.check).toHaveBeenCalledOnceWith('felkins', 'list-1', 'a', true);
    expect(boxes(el)[0].checked).toBeTrue();
    expect(said(el)).toContain('1 thing to buy, 1 ticked off.');
  });

  it('puts a tick back, and says why, when the server refuses it', async () => {
    api.check.and.resolveTo({ ok: false, problem: { ...NO_ANSWER, title: 'PantryCooks could not be reached.' } });
    const el = await open([MILK]);

    boxes(el)[0].click();
    await settle();

    expect(boxes(el)[0].checked).toBeFalse();
    expect(said(el)).toContain('PantryCooks could not be reached.');
  });

  it('takes a line off, and says so', async () => {
    api.remove.and.returnValue(ok(true as const));
    const el = await open([MILK, FLOUR]);

    el.querySelector<HTMLButtonElement>('[aria-label="Remove Milk"]')!.click();
    await settle();

    expect(api.remove).toHaveBeenCalledOnceWith('felkins', 'list-1', 'a');
    expect(el.querySelectorAll('pc-check-row').length).toBe(1);
    expect(said(el)).toContain('Milk is off the list.');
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
    api.get.and.returnValue(ok(list([FLOUR])));

    await harness.navigateByUrl('/households/other/shopping-list');
    await settle();

    expect(api.lists.calls.mostRecent().args).toEqual(['other']);
    expect([...harness.routeNativeElement!.querySelectorAll('pc-check-row')].map(said).join()).toContain('flour');
  });

  it('says so, and does not claim the line is gone, when the household is no longer the cook’s', async () => {
    api.remove.and.resolveTo({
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
