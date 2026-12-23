import { TestBed } from '@angular/core/testing';
import { Observable, Subject } from 'rxjs';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER, Outcome } from '../../models/account.models';
import {
  Aisle,
  ShoppingList,
  ShoppingListItem,
  ShoppingListSummary,
  Store,
  Stores,
  decodeAddedToList,
  decodeShoppingList,
  decodeShoppingLists,
} from '../../models/shopping-list.models';
import { IngredientSuggestions } from '../../models/catalog.models';
import { HouseholdChange, HouseholdLiveService } from '../../core/household/household-live';
import { CatalogApiService } from '../../services/catalog-api.service';
import { HouseholdsApiService } from '../../services/households-api.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';
import { StoresApiService } from '../../services/stores-api.service';
import { ShoppingListComponent } from './shopping-list.component';

const PANCAKES = { recipeId: 'r1', title: 'Pancakes', slug: 'pancakes' };
const CREPES = { recipeId: 'r2', title: 'Crepes', slug: 'crepes' };

/** Milk from two recipes, one line on the list: the server's total, and each recipe's own amount (RP.5.3). */
const MILK: ShoppingListItem = {
  key: 'i:milk',
  name: 'Milk',
  aisle: 'dairy-eggs',
  entries: [
    {
      key: 'i:milk/volume/to-buy',
      words: null,
      amount: '950 ml',
      about: false,
      checked: false,
      from: [
        { lineId: 'a', amount: '480 ml', recipe: PANCAKES, addedBy: 'Sam' },
        { lineId: 'c', amount: '2 cups', recipe: CREPES, addedBy: 'Robert' },
      ],
    },
  ],
};
/** Flour two ways, which a list cannot add up: two lines under one name. */
const FLOUR: ShoppingListItem = {
  key: 'i:flour',
  name: 'Flour',
  aisle: 'baking',
  entries: [
    {
      key: 'i:flour/volume/to-buy',
      words: null,
      amount: '1 cup',
      about: true,
      checked: false,
      from: [{ lineId: 'b', amount: '1 cup', recipe: PANCAKES, addedBy: 'Sam' }],
    },
    {
      key: 'i:flour/weight/to-buy',
      words: null,
      amount: '200 g',
      about: false,
      checked: false,
      from: [{ lineId: 'd', amount: '200 g', recipe: CREPES, addedBy: null }],
    },
  ],
};
const SALT: ShoppingListItem = {
  key: 'i:salt',
  name: 'Salt',
  aisle: 'other',
  entries: [
    {
      key: 'i:salt/e/to-buy',
      words: 'Salt, to taste',
      amount: null,
      about: false,
      checked: false,
      from: [{ lineId: 'e', amount: null, recipe: null, addedBy: 'Sam' }],
    },
  ],
};

/** Something a cook typed (RP.5.6): its own item, under "Other", with no amount and no recipe. */
const TOWELS: ShoppingListItem = {
  key: 'l:towels',
  name: '2 packs of paper towels',
  aisle: 'other',
  entries: [
    {
      key: 'l:towels/towels/to-buy',
      words: null,
      amount: null,
      about: false,
      checked: false,
      from: [{ lineId: 't', amount: null, recipe: null, addedBy: 'Robert' }],
    },
  ],
};

/** Catalog's aisles, in its order: the server's names, which the page draws as they come. */
const AISLES: readonly Aisle[] = [
  { key: 'produce', name: 'Produce' },
  { key: 'dairy-eggs', name: 'Dairy and eggs' },
  { key: 'baking', name: 'Baking' },
  { key: 'other', name: 'Other' },
];

const CORNER: Store = {
  id: 'store-1',
  name: 'Corner shop',
  version: 1,
  aisles: [AISLES[2], AISLES[0], AISLES[1], AISLES[3]],
};

const STORES: Stores = { stores: [CORNER], catalogOrder: AISLES, maxStores: 20 };

const SUMMARY: ShoppingListSummary = { id: 'list-1', name: 'Shopping list', toBuy: 0, ticked: 0 };
const COSTCO: ShoppingListSummary = { id: 'list-2', name: 'Costco', toBuy: 0, ticked: 0 };

function list(
  items: readonly ShoppingListItem[],
  order: readonly Aisle[] = AISLES,
  store: { id: string; name: string } | null = null,
): ShoppingList {
  const entries = items.flatMap((item) => item.entries);
  const aisles = order.filter((aisle) => items.some((item) => item.aisle === aisle.key));
  const ticked = entries.filter((entry) => entry.checked).length;
  return {
    id: 'list-1',
    name: 'Shopping list',
    toBuy: entries.length - ticked,
    ticked,
    maxLines: 500,
    lines: [],
    recipes: [],
    items: aisles.flatMap((aisle) => items.filter((item) => item.aisle === aisle.key)),
    store,
    aisles,
  };
}

const ticked = (item: ShoppingListItem): ShoppingListItem => ({
  ...item,
  entries: item.entries.map((entry) => ({ ...entry, checked: true, key: entry.key.replace('to-buy', 'ticked') })),
});

const ok = <T>(value: T): Promise<Outcome<T>> => Promise.resolve({ ok: true, value });

/**
 * The household's live connection, as the page sees it (RP.5.7): a spec pushes a notice instead of a socket carrying
 * one. The real service is never started here — a notice is what the page reacts to, and the transport is the server's.
 */
class FakeLive {
  readonly notices = new Subject<HouseholdChange>();
  watched: string[] = [];

  watch(slug: string): Observable<HouseholdChange> {
    this.watched.push(slug);
    return this.notices;
  }
}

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

    // An item with no aisle, a list with no aisles or a store that is not one are not the server's answer (RP.5.4).
    expect(decodeShoppingList({ ...list([MILK]), items: [{ ...MILK, aisle: undefined }] })).toBeNull();
    expect(decodeShoppingList({ ...list([MILK]), aisles: undefined })).toBeNull();
    expect(decodeShoppingList({ ...list([MILK]), store: { id: 1 } })).toBeNull();
    expect(decodeShoppingList(list([MILK], AISLES, { id: 's', name: 'Corner shop' }))?.store?.name).toBe('Corner shop');
  });
});

describe('ShoppingListComponent (SL-01, RP.5.2; SL-02, RP.5.3; SL-04, RP.5.4)', () => {
  let api: jasmine.SpyObj<ShoppingListsApiService>;
  let stores: jasmine.SpyObj<StoresApiService>;
  let catalog: jasmine.SpyObj<CatalogApiService>;
  let live: FakeLive;
  let harness: RouterTestingHarness;

  async function open(items: readonly ShoppingListItem[], store?: Store): Promise<HTMLElement> {
    api.get.and.returnValue(
      ok(list(items, store?.aisles ?? AISLES, store ? { id: store.id, name: store.name } : null)),
    );
    harness = await RouterTestingHarness.create('/households/felkins/shopping-lists/list-1');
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
      'chooseStore',
      'createList',
      'renameList',
      'deleteList',
      'addItem',
    ]);
    catalog = jasmine.createSpyObj<CatalogApiService>('CatalogApiService', ['suggest']);
    catalog.suggest.and.callFake((query) => ok<IngredientSuggestions>({ query, items: [] }));
    live = new FakeLive();
    stores = jasmine.createSpyObj<StoresApiService>('StoresApiService', ['list', 'create', 'update', 'remove']);
    stores.list.and.returnValue(ok(STORES));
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
        { provide: StoresApiService, useValue: stores },
        { provide: CatalogApiService, useValue: catalog },
        { provide: HouseholdLiveService, useValue: live },
        provideRouter([
          { path: 'households/:slug/shopping-list', component: ShoppingListComponent },
          { path: 'households/:slug/shopping-lists/:listId', component: ShoppingListComponent },
        ]),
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
    // Each recipe's own amount, in order, each with who put it on the list beside it (RP.5.7).
    expect(milk).toContain('Pancakes 480 ml · Sam, Crepes 2 cups · Robert');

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

    // An empty list is still a list: it can be left for another, renamed or deleted, and shopped at a store.
    expect(el.querySelectorAll('pc-menu-select').length).toBe(2);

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

    await harness.navigateByUrl('/households/other/shopping-lists/list-1');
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

  const groupNames = (el: HTMLElement): string[] =>
    [...el.querySelectorAll('pc-aisle-group')].map((group) => said(group.querySelector('.name')!).trim());
  const inGroup = (el: HTMLElement, name: string): string[] =>
    [...el.querySelectorAll('pc-aisle-group')]
      .filter((group) => said(group.querySelector('.name')!).trim() === name)
      .flatMap((group) => [...group.querySelectorAll('pc-check-row')].map(said));
  const drawer = (): HTMLElement => document.querySelector<HTMLElement>('[role="dialog"]')!;
  /** The "Shopping at" menu, beside the "List" menu (RP.5.5). */
  const storeMenu = (el: HTMLElement): HTMLElement => el.querySelectorAll<HTMLElement>('pc-menu-select')[1];

  async function openMenuAndChoose(el: HTMLElement, label: string): Promise<void> {
    storeMenu(el).querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    [...storeMenu(el).querySelectorAll<HTMLButtonElement>('[role^="menuitem"]')]
      .find((item) => said(item).includes(label))!
      .click();
    await settle();
  }

  it('draws each aisle the server sent, in its order, with what is in it, and Other last', async () => {
    const el = await open([SALT, FLOUR, MILK]);

    expect(groupNames(el)).toEqual(['Dairy and eggs', 'Baking', 'Other']);
    expect(inGroup(el, 'Dairy and eggs').join()).toContain('Milk');
    expect(inGroup(el, 'Baking').length).toBe(2);
    expect(inGroup(el, 'Other').join()).toContain('Salt, to taste');
    expect(said(el)).toContain('Shopping at');
    expect(said(storeMenu(el))).toContain('No particular store');
  });

  it('reads the list in a store the cook chooses, and says so', async () => {
    api.chooseStore.and.returnValue(ok(list([MILK, FLOUR], CORNER.aisles, { id: CORNER.id, name: CORNER.name })));
    const el = await open([MILK, FLOUR]);

    await openMenuAndChoose(el, 'Corner shop');

    expect(api.chooseStore).toHaveBeenCalledOnceWith('felkins', 'list-1', 'store-1');
    expect(groupNames(el)).toEqual(['Baking', 'Dairy and eggs']);
    expect(said(el)).toContain('Shopping at Corner shop.');
    expect(said(storeMenu(el))).toContain('Corner shop');
  });

  it('makes a new store, in the order the cook moved the aisles into, and shops there', async () => {
    const made: Store = { ...CORNER, id: 'store-2', name: 'Market', aisles: AISLES };
    stores.create.and.returnValue(ok(made));
    stores.update.and.callFake((_slug, _id, name, aisles) =>
      ok({ ...made, name, version: 2, aisles: aisles.map((key) => AISLES.find((aisle) => aisle.key === key)!) }),
    );
    api.chooseStore.and.returnValue(ok(list([MILK], AISLES, { id: 'store-2', name: 'Market' })));
    const el = await open([MILK]);

    await openMenuAndChoose(el, 'New store…');
    expect(said(drawer())).toContain('A new store');
    const name = drawer().querySelector<HTMLInputElement>('#store-name')!;
    name.value = 'Market';
    name.dispatchEvent(new Event('input'));

    // Baking up one place, by its own button: the focus stays on it, and where it went is said.
    const up = drawer().querySelector<HTMLButtonElement>('[aria-label="Move Baking up"]')!;
    up.focus();
    up.click();
    await settle();
    expect([...drawer().querySelectorAll('.place-name')].map(said)).toEqual([
      'Produce',
      'Baking',
      'Dairy and eggs',
      'Other',
    ]);
    expect(document.activeElement).toBe(drawer().querySelector('[aria-label="Move Baking up"]'));
    expect(said(drawer())).toContain('Baking moved to 2 of 4.');

    drawer().querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle();

    expect(stores.create).toHaveBeenCalledOnceWith('felkins', 'Market');
    expect(stores.update).toHaveBeenCalledOnceWith(
      'felkins',
      'store-2',
      'Market',
      ['produce', 'baking', 'dairy-eggs', 'other'],
      1,
    );
    expect(api.chooseStore).toHaveBeenCalledOnceWith('felkins', 'list-1', 'store-2');
    expect(document.querySelector('[role="dialog"]')).toBeNull();
    expect(said(el)).toContain('Market’s aisle order is saved.');
  });

  it('moves the focus to the other button when an aisle reaches an end', async () => {
    const el = await open([MILK]);
    await openMenuAndChoose(el, 'New store…');

    const up = drawer().querySelector<HTMLButtonElement>('[aria-label="Move Dairy and eggs up"]')!;
    up.focus();
    up.click();
    await settle();

    expect(drawer().querySelector<HTMLButtonElement>('[aria-label="Move Dairy and eggs up"]')!.disabled).toBeTrue();
    expect(document.activeElement).toBe(drawer().querySelector('[aria-label="Move Dairy and eggs down"]'));
  });

  it('asks for a name before anything is sent', async () => {
    const el = await open([MILK]);
    await openMenuAndChoose(el, 'New store…');

    drawer().querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle();

    expect(stores.create).not.toHaveBeenCalled();
    expect(said(drawer())).toContain('Give the store a name');
  });

  it('reads the store again when somebody changed it meanwhile, and keeps the drawer open', async () => {
    const theirs: Store = { ...CORNER, version: 2, aisles: [AISLES[3], AISLES[0], AISLES[1], AISLES[2]] };
    stores.update.and.resolveTo({
      ok: false,
      problem: {
        status: 409,
        code: 'household.store.changed.conflict',
        title: 'Somebody changed this store a moment ago. Open it again to see their order.',
        fieldErrors: {},
        retry: 'reread',
      },
    });
    const el = await open([MILK], CORNER);
    stores.list.and.returnValue(ok({ ...STORES, stores: [theirs] }));

    await openMenuAndChoose(el, 'Aisle order at Corner shop…');
    drawer().querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle();

    expect(said(drawer())).toContain('Somebody changed this store');
    expect([...drawer().querySelectorAll('.place-name')].map(said)[0]).toBe('Other');
  });

  it('takes a store away only once asked, and the list goes back to the catalogue’s order', async () => {
    stores.remove.and.returnValue(ok(true as const));
    const el = await open([MILK], CORNER);
    api.get.and.returnValue(ok(list([MILK])));

    await openMenuAndChoose(el, 'Aisle order at Corner shop…');
    [...drawer().querySelectorAll<HTMLButtonElement>('button')]
      .find((b) => said(b).includes('Take this store away'))!
      .click();
    await settle();
    expect(stores.remove).not.toHaveBeenCalled();
    expect(said(drawer())).toContain('Take Corner shop away?');

    [...drawer().querySelectorAll<HTMLButtonElement>('button')].find((b) => said(b).includes('Take it away'))!.click();
    await settle();

    expect(stores.remove).toHaveBeenCalledOnceWith('felkins', 'store-1');
    expect(said(el)).toContain('Corner shop is taken away.');
  });

  it('offers no new store until the aisles are here to order', async () => {
    stores.list.and.returnValue(ok({ ...STORES, stores: [], catalogOrder: [AISLES[3]] }));
    const el = await open([MILK]);

    storeMenu(el).querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    expect(said(storeMenu(el))).not.toContain('New store');
  });

  it('still reads the list when the stores cannot be read, offering no store to change', async () => {
    stores.list.and.resolveTo({ ok: false, problem: NO_ANSWER });
    const el = await open([MILK]);

    expect(groupNames(el)).toEqual(['Dairy and eggs']);
    storeMenu(el).querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    expect(said(storeMenu(el))).not.toContain('New store');
  });

  const listMenu = (el: HTMLElement): HTMLElement => el.querySelectorAll<HTMLElement>('pc-menu-select')[0];

  async function chooseInListMenu(el: HTMLElement, label: string): Promise<void> {
    listMenu(el).querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    [...listMenu(el).querySelectorAll<HTMLButtonElement>('[role^="menuitem"]')]
      .find((item) => said(item).includes(label))!
      .click();
    await settle();
  }

  it('takes the household’s first list’s own address when none is named', async () => {
    api.get.and.returnValue(ok(list([MILK])));
    harness = await RouterTestingHarness.create('/households/felkins/shopping-list');
    await settle();
    await settle();

    expect(TestBed.inject(Router).url).toBe('/households/felkins/shopping-lists/list-1');
    expect(api.get).toHaveBeenCalledWith('felkins', 'list-1');
  });

  it('names the list in the head and offers every list, and no delete when it is the only one', async () => {
    const el = await open([MILK]);

    expect(said(el.querySelector('h1')!)).toContain('Shopping list');
    listMenu(el).querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    expect(said(listMenu(el))).toContain('New list…');
    expect(said(listMenu(el))).not.toContain('Delete this list');
  });

  it('opens another list at its own address', async () => {
    api.lists.and.returnValue(ok([SUMMARY, COSTCO]));
    const el = await open([MILK]);

    await chooseInListMenu(el, 'Costco');

    expect(TestBed.inject(Router).url).toBe('/households/felkins/shopping-lists/list-2');
  });

  it('makes a new list by name and opens it', async () => {
    api.createList.and.returnValue(ok(COSTCO));
    const el = await open([MILK]);

    await chooseInListMenu(el, 'New list…');
    const name = drawer().querySelector<HTMLInputElement>('#list-name')!;
    name.value = 'Costco';
    name.dispatchEvent(new Event('input'));
    drawer().querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle();

    expect(api.createList).toHaveBeenCalledOnceWith('felkins', 'Costco');
    expect(TestBed.inject(Router).url).toBe('/households/felkins/shopping-lists/list-2');
  });

  it('keeps the drawer, and says why, when the name is taken', async () => {
    api.createList.and.resolveTo({
      ok: false,
      problem: {
        status: 409,
        code: 'household.shopping_list.name_taken.conflict',
        title: 'The household has a list by that name already.',
        fieldErrors: { name: ['Choose a name no other list has.'] },
        retry: 'none',
      },
    });
    const el = await open([MILK]);

    await chooseInListMenu(el, 'New list…');
    const name = drawer().querySelector<HTMLInputElement>('#list-name')!;
    name.value = 'shopping LIST';
    name.dispatchEvent(new Event('input'));
    drawer().querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle();

    expect(said(drawer())).toContain('Choose a name no other list has.');
  });

  it('renames this list and says so', async () => {
    api.renameList.and.returnValue(ok({ ...SUMMARY, name: 'Weekly shop' }));
    const el = await open([MILK]);

    await chooseInListMenu(el, 'Rename this list…');
    const name = drawer().querySelector<HTMLInputElement>('#list-name')!;
    expect(name.value).toBe('Shopping list');
    name.value = 'Weekly shop';
    name.dispatchEvent(new Event('input'));
    drawer().querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle();

    expect(api.renameList).toHaveBeenCalledOnceWith('felkins', 'list-1', 'Weekly shop');
    expect(said(el.querySelector('h1')!)).toContain('Weekly shop');
    expect(said(el)).toContain('The list is Weekly shop now.');
  });

  it('asks before deleting, saying what goes with the list, and opens the next one after', async () => {
    api.lists.and.returnValue(ok([SUMMARY, COSTCO]));
    api.deleteList.and.returnValue(ok(true as const));
    const el = await open([MILK, FLOUR]);

    await chooseInListMenu(el, 'Delete this list…');

    expect(said(drawer())).toContain('Shopping list has 3 things on it, and they go too.');
    expect(api.deleteList).not.toHaveBeenCalled();
    [...drawer().querySelectorAll<HTMLButtonElement>('button')].find((b) => said(b).includes('Keep it'))!.click();
    await settle();
    expect(document.querySelector('[role="dialog"]')).toBeNull();
    expect(api.deleteList).not.toHaveBeenCalled();

    await chooseInListMenu(el, 'Delete this list…');
    [...drawer().querySelectorAll<HTMLButtonElement>('button')]
      .find((b) => said(b).includes('Delete the list'))!
      .click();
    await settle();

    expect(api.deleteList).toHaveBeenCalledOnceWith('felkins', 'list-1');
    expect(TestBed.inject(Router).url).toBe('/households/felkins/shopping-lists/list-2');
  });

  it('says what a delete takes from the list as it is now, not as the page first read it', async () => {
    api.lists.and.returnValue(ok([SUMMARY, COSTCO]));
    const el = await open([MILK]);
    api.get.and.returnValue(ok(list([MILK, FLOUR, SALT])));

    await chooseInListMenu(el, 'Delete this list…');

    expect(api.get).toHaveBeenCalledTimes(2);
    expect(said(drawer())).toContain('Shopping list has 4 things on it, and they go too.');
  });

  it('opens the list it made when the answer was lost and a second try says the name is taken', async () => {
    api.createList.and.resolveTo({
      ok: false,
      problem: {
        status: 409,
        code: 'household.shopping_list.name_taken.conflict',
        title: 'The household has a list by that name already.',
        fieldErrors: { name: ['Choose a name no other list has.'] },
        retry: 'none',
      },
    });
    const el = await open([MILK]);
    api.lists.and.returnValue(ok([SUMMARY, COSTCO]));

    await chooseInListMenu(el, 'New list…');
    const name = drawer().querySelector<HTMLInputElement>('#list-name')!;
    name.value = 'costco';
    name.dispatchEvent(new Event('input'));
    drawer().querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle();

    expect(TestBed.inject(Router).url).toBe('/households/felkins/shopping-lists/list-2');
  });

  it('opens the household’s first list, and says so, when the one in the address has gone', async () => {
    api.lists.and.returnValue(ok([COSTCO]));
    api.get.and.callFake((_slug, listId) =>
      listId === 'list-1'
        ? Promise.resolve({
            ok: false as const,
            problem: { ...NO_ANSWER, status: 404, code: 'household.shopping_list.not_found', title: 'Not here.' },
          })
        : ok(list([MILK])),
    );
    harness = await RouterTestingHarness.create('/households/felkins/shopping-lists/list-1');
    await settle();
    await settle();

    expect(TestBed.inject(Router).url).toBe('/households/felkins/shopping-lists/list-2');
    expect(said(harness.routeNativeElement!)).toContain('That list is not here any more. This is Costco.');
  });
  describe('typing onto the list (SL-07, RP.5.6)', () => {
    const field = (el: HTMLElement): HTMLInputElement => el.querySelector<HTMLInputElement>('#typed-item')!;
    const add = (el: HTMLElement): HTMLButtonElement =>
      el.querySelector<HTMLButtonElement>('form.add button[type="submit"]')!;
    const offered = (el: HTMLElement): HTMLButtonElement[] => [
      ...el.querySelectorAll<HTMLButtonElement>('.matches button'),
    ];
    const MILK_MATCH = { id: 'i1', key: 'milk', name: 'Milk', plural: null, matchedBy: 'name', matchedText: 'milk' };
    const BUTTER_MATCH = {
      id: 'i2',
      key: 'buttermilk',
      name: 'Buttermilk',
      plural: null,
      matchedBy: 'name',
      matchedText: 'buttermilk',
    };

    async function type(el: HTMLElement, words: string): Promise<void> {
      field(el).value = words;
      field(el).dispatchEvent(new Event('input'));
      await settle();
      // Catalog is asked once the cook pauses.
      await new Promise((resolve) => setTimeout(resolve, 300));
      await settle();
    }

    it('adds what was typed as it was written, keeps the field for the next thing, and says what went on', async () => {
      api.addItem.and.returnValue(ok({ added: 1, list: list([MILK, TOWELS]) }));
      const el = await open([MILK]);

      expect(field(el).labels?.[0].textContent).toContain('Add to the list');
      await type(el, '  2 packs   of paper towels ');
      add(el).click();
      await settle();

      expect(api.addItem).toHaveBeenCalledOnceWith(
        'felkins',
        'list-1',
        '2 packs of paper towels',
        null,
        jasmine.any(String),
      );
      expect(rows(el).some((row) => row.includes('2 packs of paper towels'))).toBeTrue();
      expect(said(el.querySelector('pc-aisle-group:last-of-type')!)).toContain('2 packs of paper towels');
      expect(said(el)).toContain('Added 2 packs of paper towels.');
      expect(field(el).value).toBe('');
      expect(document.activeElement).toBe(field(el));
    });

    it('offers Catalog’s ingredients for the words, and makes the line one only when the cook presses it', async () => {
      catalog.suggest.and.callFake((query) => ok({ query, items: [MILK_MATCH, BUTTER_MATCH] }));
      api.addItem.and.returnValue(ok({ added: 1, list: list([MILK]) }));
      const el = await open([SALT]);

      await type(el, 'milk');
      expect(catalog.suggest).toHaveBeenCalledWith('milk', 3);
      expect(offered(el).map((button) => said(button).trim())).toEqual(['Add as Milk', 'Add as Buttermilk']);
      expect(said(el.querySelector('.matches')!)).toContain('Or add it as an ingredient');
      expect(el.querySelector('.matches')!.getAttribute('role')).toBe('group');

      // "milk" typed and added with the Add button is the words alone, however exactly they name an ingredient.
      add(el).click();
      await settle();
      expect(api.addItem.calls.mostRecent().args.slice(2, 4)).toEqual(['milk', null]);

      await type(el, 'whole milk');
      offered(el)[0].click();
      await settle();
      expect(api.addItem.calls.mostRecent().args.slice(2, 4)).toEqual(['whole milk', 'milk']);
      expect(said(el)).toContain('Added whole milk, as Milk.');
      expect(offered(el).length).toBe(0);
    });

    it('takes a match away the moment the words change, so it is never sent for words it was not offered for', async () => {
      catalog.suggest.and.callFake((query) => ok({ query, items: query === 'milk' ? [MILK_MATCH] : [] }));
      api.addItem.and.returnValue(ok({ added: 1, list: list([MILK]) }));
      const el = await open([SALT]);

      await type(el, 'milk');
      const stale = offered(el)[0];
      expect(said(stale).trim()).toBe('Add as Milk');

      // Changed before Catalog has answered for the new words: nothing is offered, and the old button sends nothing.
      field(el).value = 'bread';
      field(el).dispatchEvent(new Event('input'));
      harness.detectChanges();
      expect(offered(el).length).toBe(0);
      stale.click();
      await settle();
      expect(api.addItem).not.toHaveBeenCalled();

      // Spacing is not a change of words: "milk " still means milk.
      await type(el, 'milk ');
      expect(offered(el).length).toBe(1);
    });

    it('adds the words alone when Enter is pressed, whatever is offered beside them', async () => {
      catalog.suggest.and.callFake((query) => ok({ query, items: [MILK_MATCH] }));
      api.addItem.and.returnValue(ok({ added: 1, list: list([MILK]) }));
      const el = await open([SALT]);

      await type(el, 'milk');
      expect(offered(el).length).toBe(1);
      field(el).form!.requestSubmit();
      await settle();

      expect(api.addItem.calls.mostRecent().args.slice(2, 4)).toEqual(['milk', null]);
    });

    it('offers nothing for one letter, and nothing when Catalog does not answer', async () => {
      catalog.suggest.and.resolveTo({ ok: false, problem: NO_ANSWER });
      const el = await open([MILK]);

      await type(el, 'm');
      expect(catalog.suggest).not.toHaveBeenCalled();
      await type(el, 'mi');
      expect(catalog.suggest).toHaveBeenCalledOnceWith('mi', 3);
      expect(el.querySelector('.matches')).toBeNull();
      expect(add(el).getAttribute('aria-disabled')).toBeNull();
    });

    it('asks for words, rather than sending nothing', async () => {
      const el = await open([MILK]);

      add(el).click();
      await settle();

      expect(api.addItem).not.toHaveBeenCalled();
      expect(said(el)).toContain('Type what to add');
      expect(field(el).getAttribute('aria-invalid')).toBe('true');
      expect(document.activeElement).toBe(field(el));
    });

    it('keeps the words and the press’s key when the answer is lost, and a new key for something else', async () => {
      api.addItem.and.resolveTo({ ok: false, problem: { ...NO_ANSWER, title: 'PantryCooks could not be reached.' } });
      const el = await open([MILK]);

      await type(el, 'dish soap');
      add(el).click();
      await settle();
      expect(said(el)).toContain('PantryCooks could not be reached.');
      expect(field(el).value).toBe('dish soap');

      add(el).click();
      await settle();
      const [first, again] = api.addItem.calls.all().map((call) => call.args[4]);
      expect(again).toBe(first);

      await type(el, 'dish soap, the big one');
      add(el).click();
      await settle();
      expect(api.addItem.calls.mostRecent().args[4]).not.toBe(first);
    });

    it('says, under the field, when the ingredient cannot be used, and keeps the words to add as written', async () => {
      catalog.suggest.and.callFake((query) => ok({ query, items: [MILK_MATCH] }));
      api.addItem.and.resolveTo({
        ok: false,
        problem: {
          status: 422,
          code: 'household.shopping_list.ingredient_unknown.unprocessable',
          title: 'We can’t put that on the list as an ingredient just now. Add it as you wrote it instead.',
          fieldErrors: { ingredientKey: ['That ingredient is not one the list knows.'] },
          retry: 'none',
        },
      });
      const el = await open([SALT]);

      await type(el, 'milk');
      offered(el)[0].click();
      await settle();

      expect(said(el.querySelector('pc-field')!)).toContain('Add it as you wrote it instead.');
      expect(field(el).value).toBe('milk');
      expect(document.activeElement).toBe(field(el));
    });

    it('is offered on an empty list, which says to type something', async () => {
      const el = await open([]);

      expect(field(el)).not.toBeNull();
      expect(said(el)).toContain('Type something above');
    });
  });

  /**
   * The household's live lists (SL-06, NF-05, RP.5.7). What arrives is a notice with no content in it, so every spec
   * here is about what the page *reads* when one comes, and what it says about it.
   */
  describe('live changes (SL-06, NF-05, RP.5.7)', () => {
    /** Past the moment notices are gathered for, and past the window a page takes a notice to be its own echo. */
    async function afterNotice(): Promise<void> {
      await new Promise((wake) => setTimeout(wake, 400));
      await settle();
    }

    /** Puts the page past the window in which a notice would be read as its own write's echo. */
    async function pastOwnWrite(): Promise<void> {
      await new Promise((wake) => setTimeout(wake, 1_100));
    }

    it('watches the household in the address and nothing else', async () => {
      await open([SALT]);

      expect(live.watched).toEqual(['felkins']);
    });

    it('reads the list again and says who changed it', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();

      // The notice carries no content: the list the page then reads is where milk comes from.
      api.get.and.returnValue(ok(list([MILK, SALT])));
      api.lists.and.returnValue(ok([{ ...SUMMARY, toBuy: 2 }]));
      live.notices.next({ change: 'list', listId: 'list-1', by: 'Sam' });
      await afterNotice();

      expect(rows(el).length).toBe(2);
      expect(said(el)).toContain('Milk');
      expect(said(el)).toContain('Sam changed this list.');
    });

    it('gathers a flurry of notices into one read', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();
      api.get.calls.reset();

      api.get.and.returnValue(ok(list([MILK, SALT])));
      for (let i = 0; i < 5; i++) live.notices.next({ change: 'list', listId: 'list-1', by: 'Sam' });
      await afterNotice();

      expect(api.get.calls.count()).toBe(1);
      expect(said(el)).toContain('Milk');
    });

    it('says nothing about a change its own cook has just made, and still reads', async () => {
      const el = await open([SALT]);

      // A tick of this page's own: the server answers the whole list, and the notice it causes comes back here too.
      api.checkLines.and.returnValue(ok(list([ticked(SALT)])));
      boxes(el)[0].click();
      await settle();

      api.get.and.returnValue(ok(list([MILK, ticked(SALT)])));
      live.notices.next({ change: 'list', listId: 'list-1', by: 'Sam' });
      await afterNotice();

      // Read: milk somebody else added at that moment is on the page. Unattributed: the page does not name its own cook.
      expect(said(el)).toContain('Milk');
      expect(said(el)).not.toContain('Sam changed this list.');
    });

    it('leaves the open list alone when another of the household’s lists changed', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();
      api.get.calls.reset();

      api.lists.and.returnValue(ok([SUMMARY, { ...COSTCO, toBuy: 3 }]));
      live.notices.next({ change: 'list', listId: 'list-2', by: 'Robert' });
      await afterNotice();

      expect(api.get.calls.count()).toBe(0);
      expect(said(el)).toContain('Robert changed another of the household’s lists.');
    });

    it('says so when nobody is left to name', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();

      live.notices.next({ change: 'stores', listId: null, by: null });
      await afterNotice();

      expect(said(el)).toContain('Somebody in the household changed where the household shops.');
    });

    it('ignores a change to the household’s meal plan, which nothing here reads', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();
      api.get.calls.reset();
      api.lists.calls.reset();

      live.notices.next({ change: 'plan', listId: null, by: 'Sam' });
      await afterNotice();

      expect(api.get).not.toHaveBeenCalled();
      expect(api.lists).not.toHaveBeenCalled();
      expect(said(el)).not.toContain('Sam changed');
    });

    it('gathers notices for different things rather than keeping only the last', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();
      api.get.calls.reset();

      // This list, then another, inside the one moment. Dropping the first would leave this list stale with nothing
      // left to correct it.
      api.get.and.returnValue(ok(list([MILK, SALT])));
      api.lists.and.returnValue(ok([SUMMARY, { ...COSTCO, toBuy: 3 }]));
      live.notices.next({ change: 'list', listId: 'list-1', by: 'Sam' });
      live.notices.next({ change: 'list', listId: 'list-2', by: 'Robert' });
      await afterNotice();

      expect(api.get.calls.count()).toBe(1);
      expect(said(el)).toContain('Milk');
    });

    it('reloads the stores when a store change arrives behind a list change', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();
      stores.list.calls.reset();

      api.get.and.returnValue(ok(list([MILK, SALT])));
      live.notices.next({ change: 'stores', listId: null, by: 'Sam' });
      live.notices.next({ change: 'list', listId: 'list-1', by: 'Robert' });
      await afterNotice();

      expect(stores.list.calls.count()).toBe(1);
      expect(said(el)).toContain('Milk');
    });

    it('reads everything again when the connection has been away and is back, and names nobody', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();
      api.get.calls.reset();

      // Whatever was announced while the socket was down reached nobody, so the page does not trust what it has.
      api.get.and.returnValue(ok(list([MILK, SALT])));
      live.notices.next({ change: 'reconnect', listId: null, by: null });
      await afterNotice();

      expect(api.get.calls.count()).toBe(1);
      expect(said(el)).toContain('Milk');
      expect(said(el)).not.toContain('changed this list');
      expect(said(el)).not.toContain('Somebody in the household');
    });

    it('draws only the newest read it asked for', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();

      // Two reads cross: the first answers last, with what was true before the second notice.
      let answerFirst: (answer: Outcome<ShoppingList>) => void = () => undefined;
      api.get.and.returnValue(new Promise<Outcome<ShoppingList>>((settle) => (answerFirst = settle)));
      live.notices.next({ change: 'list', listId: 'list-1', by: 'Sam' });
      await new Promise((wake) => setTimeout(wake, 400));

      api.get.and.returnValue(ok(list([MILK, SALT])));
      live.notices.next({ change: 'list', listId: 'list-1', by: 'Robert' });
      await afterNotice();
      answerFirst({ ok: true, value: list([SALT]) });
      await afterNotice();

      // The older answer, which knows nothing of the milk, is dropped rather than drawn.
      expect(said(el)).toContain('Milk');
    });

    it('says nothing when the list can no longer be read at all', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();

      // Removed from the household while the page was open: a notice may still arrive, and the read that follows it is
      // refused. The page says nothing about people it may no longer be told about.
      api.get.and.returnValue(
        Promise.resolve<Outcome<ShoppingList>>({
          ok: false,
          problem: {
            status: 404,
            code: 'household.not_found',
            title: 'There is no such household.',
            fieldErrors: {},
            retry: 'none',
          },
        }),
      );
      live.notices.next({ change: 'list', listId: 'list-1', by: 'Sam' });
      await afterNotice();

      expect(said(el)).not.toContain('Sam changed this list.');
    });

    it('still names a change that arrives just after this page read the list', async () => {
      const el = await open([SALT]);

      // A plain read is not a write: a notice a moment after the page loaded is somebody else's and is said.
      api.get.and.returnValue(ok(list([MILK, SALT])));
      live.notices.next({ change: 'list', listId: 'list-1', by: 'Sam' });
      await afterNotice();

      expect(said(el)).toContain('Sam changed this list.');
    });

    it('opens the household’s first list when this one was deleted by somebody else', async () => {
      const el = await open([SALT]);
      await pastOwnWrite();

      api.lists.and.returnValue(ok([COSTCO]));
      api.get.and.returnValue(
        Promise.resolve<Outcome<ShoppingList>>({
          ok: false,
          problem: {
            status: 404,
            code: 'household.shopping_list.not_found',
            title: 'There is no such list in this household.',
            fieldErrors: {},
            retry: 'none',
          },
        }),
      );
      live.notices.next({ change: 'lists', listId: 'list-1', by: 'Sam' });
      await afterNotice();

      expect(said(el)).toContain('That list is not here any more. This is Costco.');
    });
  });
});
