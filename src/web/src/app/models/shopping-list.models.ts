/**
 * A household's shopping lists as the Household service answers them (`/api/v1/households/{slug}/shopping-lists`, SL-01,
 * RP.5.2), decoded at the boundary. Every word and figure is the server's: the amount on a line is the one the cook's
 * recipe page showed, worked out by Recipes, and this page does no arithmetic of its own.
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
}

/** A recipe with lines on the list, and how many. */
export interface ShoppingListRecipe extends ShoppingLineRecipe {
  readonly lines: number;
}

export interface ShoppingList {
  readonly id: string;
  readonly name: string;
  readonly toBuy: number;
  readonly ticked: number;
  readonly maxLines: number;
  /** Oldest first, as they were added. */
  readonly lines: readonly ShoppingListLine[];
  readonly recipes: readonly ShoppingListRecipe[];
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
  return text(id) &&
    text(label) &&
    (amount === null || text(amount)) &&
    typeof checked === 'boolean' &&
    (rawRecipe === null || recipe !== null)
    ? { id, label, amount, checked, recipe }
    : null;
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
  return text(id) && text(name) && whole(toBuy) && whole(ticked) && whole(maxLines) && lines && recipes
    ? { id, name, toBuy, ticked, maxLines, lines, recipes }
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
