/**
 * A published recipe as Recipes' public read answers it (`GET /api/v1/recipes/{slug}`, RP.1.2–RP.1.9). Decoded at the
 * boundary: nothing here is trusted because a response said so. Every figure — a step's number, the total time, a
 * quantity's words, a tag's state — is the server's; the page shows it and works nothing out
 * (`.claude/rules/frontend.md`, "Data and errors").
 *
 * The line's parse (`structure`) is not decoded: the page draws the author's text, which is the authority, and
 * nothing on it reads the parse yet. A later page that does (pantry match, scaling) decodes it then.
 */

export type RecipeSource = 'community' | 'editorial' | 'pantrypress' | 'creatorpantry';
export type RecipeDifficulty = 'easy' | 'medium' | 'hard';
export type AllergenState = 'contains' | 'does-not-contain' | 'not-confirmed';
export type DietState = 'suitable' | 'not-suitable' | 'not-confirmed';

export interface RecipeRendition {
  readonly url: string;
  readonly width: number;
  readonly height: number;
}

/** Every rendition of one format, with the `srcset` the server wrote. */
export interface RecipePictureSource {
  readonly format: string;
  readonly mediaType: string;
  readonly srcset: string;
  readonly renditions: readonly RecipeRendition[];
}

export interface RecipePicture {
  readonly assetId: string;
  readonly width: number;
  readonly height: number;
  /** The uploader's own words for what is visible, or null: never written from the recipe's title. */
  readonly altText: string | null;
  readonly rightsHolder: string | null;
  readonly attribution: string | null;
  /** Grouped by format, widest browser support last, so a `<picture>` is written in this order. */
  readonly sources: readonly RecipePictureSource[];
}

export interface RecipeTimes {
  readonly prepMinutes: number | null;
  readonly cookMinutes: number | null;
  readonly restMinutes: number | null;
  readonly totalMinutes: number;
}

export interface RecipeYield {
  readonly text: string | null;
  readonly servings: number | null;
  /** The measured batch in the server's words ("22–26 cookies"), or null. */
  readonly batch: string | null;
}

export interface RecipeTerm {
  readonly key: string;
  readonly name: string;
}

export interface RecipeTaxonomy {
  readonly cuisines: readonly RecipeTerm[];
  readonly courses: readonly RecipeTerm[];
  readonly mealTypes: readonly RecipeTerm[];
  readonly occasions: readonly RecipeTerm[];
  readonly seasons: readonly RecipeTerm[];
  readonly mainIngredients: readonly RecipeTerm[];
  readonly techniques: readonly RecipeTerm[];
  readonly equipment: readonly RecipeTerm[];
}

export interface RecipeLine {
  readonly id: string;
  /** The line as its author wrote it: what the page shows, always. */
  readonly text: string;
}

export interface RecipeIngredientGroup {
  readonly id: string;
  /** The heading to draw, or null when the server says there is none to draw. */
  readonly heading: string | null;
  readonly lines: readonly RecipeLine[];
}

export interface RecipeStep {
  readonly id: string;
  /** The number a cook reads, 1 to n across the whole method: the server's. */
  readonly number: number;
  readonly text: string;
  readonly picture: RecipePicture | null;
  readonly timerSeconds: number | null;
}

export interface RecipeStepGroup {
  readonly id: string;
  readonly heading: string | null;
  readonly steps: readonly RecipeStep[];
}

export interface AllergenTag {
  readonly key: string;
  readonly name: string;
  readonly state: AllergenState;
}

export interface DietTag {
  readonly key: string;
  readonly name: string;
  readonly state: DietState;
}

export interface Recipe {
  readonly id: string;
  readonly slug: string;
  /** The retired slug that was asked for, when it was not the canonical one: the page answers it with a 301. */
  readonly redirectedFromSlug: string | null;
  readonly title: string;
  readonly summary: string | null;
  readonly times: RecipeTimes | null;
  readonly yield: RecipeYield | null;
  readonly difficulty: RecipeDifficulty | null;
  readonly taxonomy: RecipeTaxonomy;
  readonly source: RecipeSource;
  readonly tested: boolean;
  readonly heroPicture: RecipePicture | null;
  readonly gallery: readonly RecipePicture[];
  readonly ingredientGroups: readonly RecipeIngredientGroup[];
  readonly stepGroups: readonly RecipeStepGroup[];
  readonly publishedAt: string | null;
  readonly updatedAt: string;
  readonly diets: readonly DietTag[];
  readonly allergens: readonly AllergenTag[];
}

const SOURCES: readonly string[] = ['community', 'editorial', 'pantrypress', 'creatorpantry'];
const DIFFICULTIES: readonly string[] = ['easy', 'medium', 'hard'];
const ALLERGEN_STATES: readonly string[] = ['contains', 'does-not-contain', 'not-confirmed'];
const DIET_STATES: readonly string[] = ['suitable', 'not-suitable', 'not-confirmed'];

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
/** Undefined reads as null: an optional field the server added later is absent from an older answer. */
const orNull = (value: unknown): unknown => (value === undefined ? null : value);
const whole = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);
const wholeOrNull = (value: unknown): value is number | null => value === null || whole(value);

/** A list whose every item decodes, or null. */
function list<T>(value: unknown, decode: (item: unknown) => T | null): T[] | null {
  if (!Array.isArray(value)) return null;
  const items: T[] = [];
  for (const item of value) {
    const decoded = decode(item);
    if (decoded === null) return null;
    items.push(decoded);
  }
  return items;
}

function rendition(value: unknown): RecipeRendition | null {
  const body = record(value);
  if (!body) return null;
  const { url, width, height } = body;
  return text(url) && whole(width) && whole(height) ? { url, width, height } : null;
}

function pictureSource(value: unknown): RecipePictureSource | null {
  const body = record(value);
  if (!body) return null;
  const { format, mediaType, srcset } = body;
  const renditions = list(body['renditions'], rendition);
  return text(format) && text(mediaType) && text(srcset) && renditions
    ? { format, mediaType, srcset, renditions }
    : null;
}

export function decodeRecipePicture(value: unknown): RecipePicture | null {
  const body = record(value);
  if (!body) return null;
  const { assetId, width, height } = body;
  const altText = orNull(body['altText']);
  const rightsHolder = orNull(body['rightsHolder']);
  const attribution = orNull(body['attribution']);
  const sources = list(body['sources'], pictureSource);
  return text(assetId) &&
    whole(width) &&
    whole(height) &&
    textOrNull(altText) &&
    textOrNull(rightsHolder) &&
    textOrNull(attribution) &&
    sources
    ? { assetId, width, height, altText, rightsHolder, attribution, sources }
    : null;
}

function pictureOrNull(value: unknown): { ok: boolean; picture: RecipePicture | null } {
  const raw = orNull(value);
  if (raw === null) return { ok: true, picture: null };
  const picture = decodeRecipePicture(raw);
  return { ok: picture !== null, picture };
}

function times(value: unknown): RecipeTimes | null {
  const body = record(value);
  if (!body) return null;
  const prepMinutes = orNull(body['prepMinutes']);
  const cookMinutes = orNull(body['cookMinutes']);
  const restMinutes = orNull(body['restMinutes']);
  const totalMinutes = body['totalMinutes'];
  return wholeOrNull(prepMinutes) && wholeOrNull(cookMinutes) && wholeOrNull(restMinutes) && whole(totalMinutes)
    ? { prepMinutes, cookMinutes, restMinutes, totalMinutes }
    : null;
}

function recipeYield(value: unknown): RecipeYield | null {
  const body = record(value);
  if (!body) return null;
  const words = orNull(body['text']);
  const servings = orNull(body['servings']);
  const rawBatch = orNull(body['batch']);
  let batch: string | null = null;
  if (rawBatch !== null) {
    const batchBody = record(rawBatch);
    const display = record(batchBody?.['quantity'])?.['display'];
    const unitText = orNull(batchBody?.['unitText']);
    const unit = orNull(batchBody?.['unit']);
    if (!text(display) || !textOrNull(unitText) || !textOrNull(unit)) return null;
    // The server's words for the amount, then the author's word for what is counted, else Catalog's unit key.
    batch = [display, unitText ?? unit].filter((part): part is string => !!part).join(' ');
  }
  return textOrNull(words) && wholeOrNull(servings) ? { text: words, servings, batch } : null;
}

function term(value: unknown): RecipeTerm | null {
  const body = record(value);
  return body && text(body['key']) && text(body['name']) ? { key: body['key'], name: body['name'] } : null;
}

function taxonomy(value: unknown): RecipeTaxonomy | null {
  const body = record(value);
  if (!body) return null;
  // A facet left out of an older answer is a facet with no terms.
  const facet = (name: string): RecipeTerm[] | null => list(body[name] ?? [], term);
  const cuisines = facet('cuisines');
  const courses = facet('courses');
  const mealTypes = facet('mealTypes');
  const occasions = facet('occasions');
  const seasons = facet('seasons');
  const mainIngredients = facet('mainIngredients');
  const techniques = facet('techniques');
  const equipment = facet('equipment');
  return cuisines && courses && mealTypes && occasions && seasons && mainIngredients && techniques && equipment
    ? { cuisines, courses, mealTypes, occasions, seasons, mainIngredients, techniques, equipment }
    : null;
}

function line(value: unknown): RecipeLine | null {
  const body = record(value);
  return body && text(body['id']) && text(body['text']) ? { id: body['id'], text: body['text'] } : null;
}

function ingredientGroup(value: unknown): RecipeIngredientGroup | null {
  const body = record(value);
  if (!body) return null;
  const heading = orNull(body['heading']);
  const lines = list(body['lines'], line);
  return text(body['id']) && textOrNull(heading) && lines ? { id: body['id'], heading, lines } : null;
}

function step(value: unknown): RecipeStep | null {
  const body = record(value);
  if (!body) return null;
  const { id, number } = body;
  const words = body['text'];
  const timerSeconds = orNull(body['timerSeconds']);
  const { ok, picture } = pictureOrNull(body['picture']);
  return ok && text(id) && whole(number) && text(words) && wholeOrNull(timerSeconds)
    ? { id, number, text: words, picture, timerSeconds }
    : null;
}

function stepGroup(value: unknown): RecipeStepGroup | null {
  const body = record(value);
  if (!body) return null;
  const heading = orNull(body['heading']);
  const steps = list(body['steps'], step);
  return text(body['id']) && textOrNull(heading) && steps ? { id: body['id'], heading, steps } : null;
}

function tag<S extends string>(states: readonly string[]) {
  return (value: unknown): { key: string; name: string; state: S } | null => {
    const body = record(value);
    if (!body) return null;
    const { key, name, state } = body;
    return text(key) && text(name) && text(state) && states.includes(state) ? { key, name, state: state as S } : null;
  };
}

/** A recipe as the public read answers it, or null when any part of the answer is not what the contract says. */
export function decodeRecipe(value: unknown): Recipe | null {
  const body = record(value);
  if (!body) return null;

  const { id, slug, title, source, updatedAt } = body;
  const redirectedFromSlug = orNull(body['redirectedFromSlug']);
  const summary = orNull(body['summary']);
  const difficulty = orNull(body['difficulty']);
  const publishedAt = orNull(body['publishedAt']);
  const rawTimes = orNull(body['times']);
  const rawYield = orNull(body['yield']);
  const decodedTimes = rawTimes === null ? null : times(rawTimes);
  const decodedYield = rawYield === null ? null : recipeYield(rawYield);
  const decodedTaxonomy = taxonomy(body['taxonomy']);
  const tested = record(body['testKitchen'])?.['tested'];
  const hero = pictureOrNull(body['heroPicture']);
  const gallery = list(body['gallery'] ?? [], decodeRecipePicture);
  const ingredientGroups = list(body['ingredientGroups'], ingredientGroup);
  const stepGroups = list(body['stepGroups'], stepGroup);
  const tags = record(body['tags']);
  const diets = list(tags?.['diets'], tag<DietState>(DIET_STATES));
  const allergens = list(tags?.['allergens'], tag<AllergenState>(ALLERGEN_STATES));

  if (
    !text(id) ||
    !text(slug) ||
    !textOrNull(redirectedFromSlug) ||
    !text(title) ||
    !textOrNull(summary) ||
    (rawTimes !== null && decodedTimes === null) ||
    (rawYield !== null && decodedYield === null) ||
    !(difficulty === null || (text(difficulty) && DIFFICULTIES.includes(difficulty))) ||
    !decodedTaxonomy ||
    !text(source) ||
    !SOURCES.includes(source) ||
    typeof tested !== 'boolean' ||
    !hero.ok ||
    !gallery ||
    !ingredientGroups ||
    !stepGroups ||
    !textOrNull(publishedAt) ||
    !text(updatedAt) ||
    !diets ||
    !allergens
  ) {
    return null;
  }

  return {
    id,
    slug,
    redirectedFromSlug,
    title,
    summary,
    times: decodedTimes,
    yield: decodedYield,
    difficulty: difficulty as RecipeDifficulty | null,
    taxonomy: decodedTaxonomy,
    source: source as RecipeSource,
    tested,
    heroPicture: hero.picture,
    gallery,
    ingredientGroups,
    stepGroups,
    publishedAt,
    updatedAt,
    diets,
    allergens,
  };
}
