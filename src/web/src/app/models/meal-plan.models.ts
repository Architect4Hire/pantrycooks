/**
 * A household's weekly meal plan as the Household service answers it
 * (`/api/v1/households/{slug}/meal-plans/{weekStart}`, MP-01, RP.5.8), decoded at the boundary.
 *
 * **Every word is the server's.** The days, their names, the day labels and the week's own label come down written:
 * a browser formatting `2026-12-28` would read it as midnight UTC and, west of Greenwich, name the day before. The
 * page picks which Monday to ask for — it is the only part that knows what day it is where the cook is standing —
 * and draws what comes back.
 */

import { ShoppingList, decodeShoppingList } from './shopping-list.models';

/** The four meals of a day, in the order a day is eaten: what a request names a meal by. */
export const MEALS = ['breakfast', 'lunch', 'dinner', 'snack'] as const;

export type Meal = (typeof MEALS)[number];

/** What a household is doing instead of cooking a meal (MP-13, RP.5.9). */
export const MEAL_MARKERS = ['eating-out', 'skipped'] as const;

export type MealMarker = (typeof MEAL_MARKERS)[number];

/** One recipe planned into a meal. */
export interface PlannedRecipe {
  /** Names it in a request, to move it or take it out. */
  readonly id: string;
  readonly recipeId: string;
  readonly title: string;
  readonly slug: string;
  /** The count it is planned for, or null for the recipe's own. */
  readonly servings: number | null;
  /** Who planned it, by the name they chose in this household (RP.5.7); null where nobody is left to name. */
  readonly addedBy: string | null;
}

/**
 * One meal of a planned day: what is planned in it, or the mark saying the household is not cooking it (MP-13,
 * RP.5.9). Never both.
 */
export interface PlannedMeal {
  readonly meal: Meal;
  /** What it is called on screen: the server's word. */
  readonly name: string;
  readonly recipes: readonly PlannedRecipe[];
  /** `eating-out` or `skipped`, or null when the household is cooking it (or has not said). */
  readonly marker: MealMarker | null;
  /** That mark in words — "Eating out" — as every other word here is the server's. */
  readonly markerName: string | null;
  /** Who marked it, by the name they chose in this household; null where nobody is left to name. */
  readonly markedBy: string | null;
}

/** One day of the week, with its four meals in order. */
export interface PlannedDay {
  /** `2026-12-28`, as a request names a day. */
  readonly date: string;
  /** "Mon". */
  readonly day: string;
  /** "Monday". */
  readonly dayName: string;
  /** "28 December". */
  readonly dateLabel: string;
  readonly meals: readonly PlannedMeal[];
}

export interface MealPlanWeek {
  readonly weekStart: string;
  readonly weekEnd: string;
  /** "28 December – 3 January". */
  readonly label: string;
  /** The week before, or null at the earliest a plan may be written for. */
  readonly previousWeekStart: string | null;
  readonly nextWeekStart: string | null;
  readonly planned: number;
  /** How many of the week's meals are marked as ones the household is not cooking (MP-13, RP.5.9). */
  readonly marked: number;
  readonly maxPerMeal: number;
  readonly days: readonly PlannedDay[];
}

/** What a write cost the cook, having been made anyway. */
export interface MealPlanWarning {
  /** The request field it is about. */
  readonly path: string;
  readonly message: string;
}

/** What was planned, the week as it now reads, and what planning it cost (a mark it cleared, RP.5.9). */
export interface Planned {
  readonly slot: PlannedRecipe;
  readonly week: MealPlanWeek;
  readonly warnings: readonly MealPlanWarning[];
}

/** What a week's plan put on a shopping list (MP-02, RP.5.10). */
export interface BuiltFromPlan {
  /** How many lines this build put on the list. */
  readonly added: number;
  /** How many were on it already, from a build made before: what keeps a second press from doubling the list. */
  readonly alreadyThere: number;
  /** How many planned recipes it was built from. */
  readonly recipes: number;
  /** A recipe the build could not read and so left out; pressing again picks it up. */
  readonly warnings: readonly MealPlanWarning[];
  readonly list: ShoppingList;
}

/** The Monday of the week `date` falls in, as `yyyy-MM-dd`: the one date the page works out for itself. */
export function mondayOf(date: Date): string {
  const monday = new Date(date.getFullYear(), date.getMonth(), date.getDate());
  monday.setDate(monday.getDate() - ((monday.getDay() + 6) % 7));
  const month = `${monday.getMonth() + 1}`.padStart(2, '0');
  const day = `${monday.getDate()}`.padStart(2, '0');
  return `${monday.getFullYear()}-${month}-${day}`;
}

/** Today where the cook is standing, as `yyyy-MM-dd`: what the plan page marks, and nothing the server decides. */
export function todayHere(date: Date): string {
  const month = `${date.getMonth() + 1}`.padStart(2, '0');
  const day = `${date.getDate()}`.padStart(2, '0');
  return `${date.getFullYear()}-${month}-${day}`;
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

function decodePlannedRecipe(value: unknown): PlannedRecipe | null {
  const body = record(value);
  if (!body) return null;
  const { id, recipeId, title, slug } = body;
  const servings = body['servings'] ?? null;
  const addedBy = body['addedBy'] ?? null;
  return text(id) &&
    text(recipeId) &&
    text(title) &&
    text(slug) &&
    (servings === null || whole(servings)) &&
    (addedBy === null || text(addedBy))
    ? { id, recipeId, title, slug, servings, addedBy }
    : null;
}

function decodeMeal(value: unknown): PlannedMeal | null {
  const body = record(value);
  if (!body) return null;
  const { meal, name } = body;
  const recipes = listOf(body['recipes'], decodePlannedRecipe);
  const marker = body['marker'] ?? null;
  const markerName = body['markerName'] ?? null;
  const markedBy = body['markedBy'] ?? null;
  return text(meal) &&
    MEALS.includes(meal as Meal) &&
    text(name) &&
    recipes &&
    (marker === null || (text(marker) && MEAL_MARKERS.includes(marker as MealMarker))) &&
    (markerName === null || text(markerName)) &&
    (markedBy === null || text(markedBy))
    ? { meal: meal as Meal, name, recipes, marker: marker as MealMarker | null, markerName, markedBy }
    : null;
}

function decodeDay(value: unknown): PlannedDay | null {
  const body = record(value);
  if (!body) return null;
  const { date, day, dayName, dateLabel } = body;
  const meals = listOf(body['meals'], decodeMeal);
  return text(date) && text(day) && text(dayName) && text(dateLabel) && meals
    ? { date, day, dayName, dateLabel, meals }
    : null;
}

export function decodeMealPlanWeek(value: unknown): MealPlanWeek | null {
  const body = record(value);
  if (!body) return null;
  const { weekStart, weekEnd, label, planned, marked, maxPerMeal } = body;
  const previousWeekStart = body['previousWeekStart'] ?? null;
  const nextWeekStart = body['nextWeekStart'] ?? null;
  const days = listOf(body['days'], decodeDay);
  return text(weekStart) &&
    text(weekEnd) &&
    text(label) &&
    whole(planned) &&
    whole(marked) &&
    whole(maxPerMeal) &&
    (previousWeekStart === null || text(previousWeekStart)) &&
    (nextWeekStart === null || text(nextWeekStart)) &&
    days &&
    days.length === 7
    ? { weekStart, weekEnd, label, previousWeekStart, nextWeekStart, planned, marked, maxPerMeal, days }
    : null;
}

function decodeWarning(value: unknown): MealPlanWarning | null {
  const body = record(value);
  if (!body) return null;
  const { path, message } = body;
  return text(path) && text(message) ? { path, message } : null;
}

export function decodeBuiltFromPlan(value: unknown): BuiltFromPlan | null {
  const body = record(value);
  if (!body) return null;
  const { added, alreadyThere, recipes } = body;
  const warnings = listOf(body['warnings'], decodeWarning);
  const list = decodeShoppingList(body['list']);
  return whole(added) && whole(alreadyThere) && whole(recipes) && warnings && list
    ? { added, alreadyThere, recipes, warnings, list }
    : null;
}

export function decodePlanned(value: unknown): Planned | null {
  const body = record(value);
  const slot = decodePlannedRecipe(body?.['slot']);
  const week = decodeMealPlanWeek(body?.['week']);
  const warnings = listOf(body?.['warnings'], decodeWarning);
  return slot && week && warnings ? { slot, week, warnings } : null;
}
