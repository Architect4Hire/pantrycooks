/**
 * A household's shopping lists as the Household service answers them (`/api/v1/households/{slug}/shopping-lists`, SL-01,
 * RP.5.2), decoded at the boundary. Every word and figure is the server's: the amount on a line is the one the cook's
 * recipe page showed, worked out by Recipes, and a total of several is Household's (SL-02, RP.5.3). This page adds
 * nothing up and converts nothing.
 */

export interface ShoppingListSummary {
  readonly id: string;
  readonly name: string;
  readonly toBuy: number;
  readonly ticked: number;
}

export interface ShoppingLineRecipe {
  readonly recipeId: string;
  readonly title: string;
  readonly slug: string;
}

export interface ShoppingListLine {
  readonly id: string;
  /** What to buy: "Milk", or the whole line when its amount is in its words. */
  readonly label: string;
  /** "480 ml", or null. */
  readonly amount: string | null;
  readonly checked: boolean;
  readonly recipe: ShoppingLineRecipe | null;
  /** Who put it on the list, by the name they chose in this household (RP.5.7); null where nobody is left to name. */
  readonly addedBy: string | null;
}

/** A recipe with lines on the list, and how many. */
export interface ShoppingListRecipe extends ShoppingLineRecipe {
  readonly lines: number;
}

/** One line an entry was made of: its own amount as it was added, and the recipe it came from. */
export interface ShoppingEntrySource {
  readonly lineId: string;
  readonly amount: string | null;
  readonly recipe: ShoppingLineRecipe | null;
  /** Who put it on the list, as this household knows them (RP.5.7). */
  readonly addedBy: string | null;
}

/** One amount of an item, ticked off as one (RP.5.3). */
export interface ShoppingListEntry {
  /** Names the entry in this read, for the page to keep its place. */
  readonly key: string;
  /** The whole line, when its amount is in its words ("Salt, to taste"). */
  readonly words: string | null;
  /** "3 cups", "720 ml": the server's total, or the one line's own amount. */
  readonly amount: string | null;
  /** The server rounded the total more than 10% from the exact sum. */
  readonly about: boolean;
  readonly checked: boolean;
  readonly from: readonly ShoppingEntrySource[];
}

/** One thing to buy, under one name, with every amount of it the list holds (RP.5.3). */
export interface ShoppingListItem {
  readonly key: string;
  readonly name: string;
  readonly entries: readonly ShoppingListEntry[];
  /** The key of the aisle it is in, one of the list's `aisles` (RP.5.4). */
  readonly aisle: string;
}

/** An aisle, by Catalog's key and name (RP.5.4). */
export interface Aisle {
  readonly key: string;
  readonly name: string;
}

/** A store a household shops at, and the order it walks every aisle in (RP.5.4). */
export interface Store {
  readonly id: string;
  readonly name: string;
  readonly version: number;
  readonly aisles: readonly Aisle[];
}

export interface Stores {
  readonly stores: readonly Store[];
  /** Every aisle in Catalog's order: a list with no store, and a new store, start here. */
  readonly catalogOrder: readonly Aisle[];
  readonly maxStores: number;
}

export interface ShoppingList {
  readonly id: string;
  readonly name: string;
  /** Things to buy as the list reads: an entry made of several lines is one. */
  readonly toBuy: number;
  readonly ticked: number;
  readonly maxLines: number;
  /** Oldest first, as they were added. */
  readonly lines: readonly ShoppingListLine[];
  readonly recipes: readonly ShoppingListRecipe[];
  /** The list as a cook reads it, in the order of `aisles`. */
  readonly items: readonly ShoppingListItem[];
  /** The store it is being shopped at, whose order it reads in; null for Catalog's. */
  readonly store: { readonly id: string; readonly name: string } | null;
  /** The aisles with something on the list, in the order they are walked. */
  readonly aisles: readonly Aisle[];
}

export interface AddedToList {
  readonly added: number;
  readonly list: ShoppingList;
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const whole = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value) && value >= 0;

function listOf<T>(value: unknown, decode: (item: unknown) => T | null): readonly T[] | null {
  if (!Array.isArray(value)) return null;
  const items = value.map(decode);
  return items.every((item) => item !== null) ? (items as T[]) : null;
}

function decodeSummary(value: unknown): ShoppingListSummary | null {
  const body = record(value);
  if (!body) return null;
  const { id, name, toBuy, ticked } = body;
  return text(id) && text(name) && whole(toBuy) && whole(ticked) ? { id, name, toBuy, ticked } : null;
}

export function decodeShoppingListSummary(value: unknown): ShoppingListSummary | null {
  return decodeSummary(value);
}

export function decodeShoppingLists(value: unknown): readonly ShoppingListSummary[] | null {
  return listOf(record(value)?.['lists'], decodeSummary);
}

function decodeLineRecipe(value: unknown): ShoppingLineRecipe | null {
  const body = record(value);
  if (!body) return null;
  const { recipeId, title, slug } = body;
  return text(recipeId) && text(title) && text(slug) ? { recipeId, title, slug } : null;
}

function decodeLine(value: unknown): ShoppingListLine | null {
  const body = record(value);
  if (!body) return null;
  const { id, label, amount, checked } = body;
  const rawRecipe = body['recipe'] ?? null;
  const recipe = rawRecipe === null ? null : decodeLineRecipe(rawRecipe);
  const addedBy = body['addedBy'] ?? null;
  return text(id) &&
    text(label) &&
    (amount === null || text(amount)) &&
    typeof checked === 'boolean' &&
    (rawRecipe === null || recipe !== null) &&
    (addedBy === null || text(addedBy))
    ? { id, label, amount, checked, recipe, addedBy }
    : null;
}

function decodeSource(value: unknown): ShoppingEntrySource | null {
  const body = record(value);
  if (!body) return null;
  const { lineId, amount } = body;
  const rawRecipe = body['recipe'] ?? null;
  const recipe = rawRecipe === null ? null : decodeLineRecipe(rawRecipe);
  const addedBy = body['addedBy'] ?? null;
  return text(lineId) &&
    (amount === null || text(amount)) &&
    (rawRecipe === null || recipe !== null) &&
    (addedBy === null || text(addedBy))
    ? { lineId, amount, recipe, addedBy }
    : null;
}

function decodeEntry(value: unknown): ShoppingListEntry | null {
  const body = record(value);
  if (!body) return null;
  const { key, words, amount, about, checked } = body;
  const from = listOf(body['from'], decodeSource);
  return text(key) &&
    (words === null || text(words)) &&
    (amount === null || text(amount)) &&
    typeof about === 'boolean' &&
    typeof checked === 'boolean' &&
    from &&
    from.length > 0
    ? { key, words, amount, about, checked, from }
    : null;
}

function decodeItem(value: unknown): ShoppingListItem | null {
  const body = record(value);
  if (!body) return null;
  const { key, name, aisle } = body;
  const entries = listOf(body['entries'], decodeEntry);
  return text(key) && text(name) && text(aisle) && entries && entries.length > 0 ? { key, name, entries, aisle } : null;
}

function decodeAisle(value: unknown): Aisle | null {
  const body = record(value);
  if (!body) return null;
  const { key, name } = body;
  return text(key) && text(name) ? { key, name } : null;
}

function decodeStore(value: unknown): Store | null {
  const body = record(value);
  if (!body) return null;
  const { id, name, version } = body;
  const aisles = listOf(body['aisles'], decodeAisle);
  return text(id) && text(name) && whole(version) && aisles ? { id, name, version, aisles } : null;
}

export function decodeStoreAnswer(value: unknown): Store | null {
  return decodeStore(value);
}

export function decodeStores(value: unknown): Stores | null {
  const body = record(value);
  if (!body) return null;
  const stores = listOf(body['stores'], decodeStore);
  const catalogOrder = listOf(body['catalogOrder'], decodeAisle);
  const maxStores = body['maxStores'];
  return stores && catalogOrder && whole(maxStores) ? { stores, catalogOrder, maxStores } : null;
}

function decodeListStore(value: unknown): { readonly id: string; readonly name: string } | null {
  const body = record(value);
  if (!body) return null;
  const { id, name } = body;
  return text(id) && text(name) ? { id, name } : null;
}

function decodeListRecipe(value: unknown): ShoppingListRecipe | null {
  const recipe = decodeLineRecipe(value);
  const lines = record(value)?.['lines'];
  return recipe && whole(lines) ? { ...recipe, lines } : null;
}

export function decodeShoppingList(value: unknown): ShoppingList | null {
  const body = record(value);
  if (!body) return null;
  const { id, name, toBuy, ticked, maxLines } = body;
  const lines = listOf(body['lines'], decodeLine);
  const recipes = listOf(body['recipes'], decodeListRecipe);
  const items = listOf(body['items'], decodeItem);
  const aisles = listOf(body['aisles'], decodeAisle);
  const rawStore = body['store'] ?? null;
  const store = rawStore === null ? null : decodeListStore(rawStore);
  return text(id) &&
    text(name) &&
    whole(toBuy) &&
    whole(ticked) &&
    whole(maxLines) &&
    lines &&
    recipes &&
    items &&
    aisles &&
    (rawStore === null || store !== null)
    ? { id, name, toBuy, ticked, maxLines, lines, recipes, items, store, aisles }
    : null;
}

export function decodeAddedToList(value: unknown): AddedToList | null {
  const body = record(value);
  const list = decodeShoppingList(body?.['list']);
  const added = body?.['added'];
  return list && whole(added) ? { added, list } : null;
}

export function decodeShoppingLine(value: unknown): ShoppingListLine | null {
  return decodeLine(value);
}
