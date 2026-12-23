/**
 * A published recipe as Recipes' public read answers it (`GET /api/v1/recipes/{slug}`, RP.1.2–RP.1.9). Decoded at the
 * boundary: nothing here is trusted because a response said so. Every figure — a step's number, the total time, a
 * quantity's words, a tag's state — is the server's; the page shows it and works nothing out
 * (`.claude/rules/frontend.md`, "Data and errors").
 *
 * Of the line's parse (`structure`) only the ingredient's key is decoded, which is what the page's affiliate links are
 * asked for by (RP.4.6): the page draws the author's text, which is the authority. A scaled read's lines
 * (RP.2.1) carry `scaled`, which is decoded: the amount a cook reads at the count asked for, worked out and written by
 * the server, so the page shows it and computes nothing.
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

export type ScaledLineState = 'scaled' | 'as-written' | 'not-scaled';
export type ScaledLineNote = 'about' | 'smallest' | 'part-of-package' | 'no-weight' | 'no-volume';
export type MeasuringSystem = 'us' | 'metric';

/**
 * One line at the serving count a read asked for (RP.2.1). `scaled` has the measure (`amount`, "6 oz") and the rest of
 * the author's words (`rest`); `as-written` has nothing to scale, so the author's text is right; `not-scaled` has an
 * amount the server left alone, which the page says.
 */
export interface ScaledLine {
  readonly state: ScaledLineState;
  readonly amount: string | null;
  readonly rest: string | null;
  readonly notes: readonly ScaledLineNote[];
}

export interface RecipeLine {
  readonly id: string;
  /** The line as its author wrote it: what the page shows, unless it is scaled. */
  readonly text: string;
  /** The line at the count asked for, or null when the read was not scaled. */
  readonly scaled: ScaledLine | null;
  /** Catalog's key for the ingredient it names, or null where the server is not sure of one. */
  readonly ingredientKey: string | null;
  /** Whether the author marked it optional, where the server is sure of its parse; false otherwise. */
  readonly optional: boolean;
}

/**
 * Which measuring system a read's amounts are in (RP.2.2): the one the recipe is written in, and the one the read asked
 * for, or null when it asked for none and every line is as written.
 */
export interface RecipeUnits {
  readonly written: MeasuringSystem;
  readonly asked: MeasuringSystem | null;
}

/** How a read was scaled (RP.2.1): to how many servings, from how many. */
export interface RecipeScaling {
  readonly servings: number;
  readonly recipeServings: number;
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
  /** The ingredient lines this step uses, each one this recipe still has (PC-118): cook mode shows them beside it. */
  readonly ingredientLineIds: readonly string[];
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
  /** When the test kitchen marked it tested, or null when it carries no mark. */
  readonly testedAt: string | null;
  /**
   * What the kitchen found, in the tester's own words, or null — and always null where the mark is not. Cooking
   * advice: never a claim about safety, a diet or an allergen.
   */
  readonly testerNotes: string | null;
  readonly heroPicture: RecipePicture | null;
  readonly gallery: readonly RecipePicture[];
  readonly ingredientGroups: readonly RecipeIngredientGroup[];
  readonly stepGroups: readonly RecipeStepGroup[];
  readonly publishedAt: string | null;
  readonly updatedAt: string;
  readonly diets: readonly DietTag[];
  readonly allergens: readonly AllergenTag[];
  /** How the read was scaled, or null when it was read as written or the recipe says no serving count. */
  readonly scaling: RecipeScaling | null;
  /** Which system it is written in and shown in (RP.2.2). */
  readonly units: RecipeUnits;
}

const SOURCES: readonly string[] = ['community', 'editorial', 'pantrypress', 'creatorpantry'];
const DIFFICULTIES: readonly string[] = ['easy', 'medium', 'hard'];
const ALLERGEN_STATES: readonly string[] = ['contains', 'does-not-contain', 'not-confirmed'];
const DIET_STATES: readonly string[] = ['suitable', 'not-suitable', 'not-confirmed'];
const SCALED_STATES: readonly string[] = ['scaled', 'as-written', 'not-scaled'];
const SCALED_NOTES: readonly string[] = ['about', 'smallest', 'part-of-package', 'no-weight', 'no-volume'];
const SYSTEMS: readonly string[] = ['us', 'metric'];

/** An older answer has no `units`: it was written in, and shown in, what the server then assumed — US units. */
function units(value: unknown): RecipeUnits | null {
  if (value === undefined || value === null) return { written: 'us', asked: null };
  const body = record(value);
  const written = body?.['written'];
  const asked = orNull(body?.['asked']);
  return text(written) && SYSTEMS.includes(written) && (asked === null || (text(asked) && SYSTEMS.includes(asked)))
    ? { written: written as MeasuringSystem, asked: asked as MeasuringSystem | null }
    : null;
}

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

/** A note this page does not know yet is left out rather than failing the line: the amount is still the server's. */
function scaledLine(value: unknown): ScaledLine | null {
  const body = record(value);
  if (!body) return null;
  const { state } = body;
  const amount = orNull(body['amount']);
  const rest = orNull(body['rest']);
  const notes = list(body['notes'] ?? [], (note) => (text(note) ? note : null));
  if (!text(state) || !SCALED_STATES.includes(state) || !textOrNull(amount) || !textOrNull(rest) || !notes) return null;
  // A scaled line without its amount cannot be drawn as one.
  if (state === 'scaled' && (amount === null || rest === null)) return null;
  return {
    state: state as ScaledLineState,
    amount,
    rest,
    notes: notes.filter((note): note is ScaledLineNote => SCALED_NOTES.includes(note)),
  };
}

function line(value: unknown): RecipeLine | null {
  const body = record(value);
  if (!body || !text(body['id']) || !text(body['text'])) return null;
  const raw = orNull(body['scaled']);
  const scaled = raw === null ? null : scaledLine(raw);
  // Read leniently: a parse this page cannot read costs the line's affiliate link and never the recipe.
  const structure = record(body['structure']);
  const key = record(structure?.['ingredient'])?.['key'];
  return raw !== null && scaled === null
    ? null
    : {
        id: body['id'],
        text: body['text'],
        scaled,
        ingredientKey: text(key) ? key : null,
        optional: structure?.['optional'] === true,
      };
}

function scaling(value: unknown): RecipeScaling | null {
  const body = record(value);
  if (!body) return null;
  const { servings, recipeServings } = body;
  return whole(servings) && whole(recipeServings) ? { servings, recipeServings } : null;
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
  // Left out of an older answer: the step names no lines.
  const ingredientLineIds = list(body['ingredientLineIds'] ?? [], (item) => (text(item) ? item : null));
  return ok && text(id) && whole(number) && text(words) && wholeOrNull(timerSeconds) && ingredientLineIds
    ? { id, number, text: words, picture, timerSeconds, ingredientLineIds }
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
  const testKitchen = record(body['testKitchen']);
  const tested = testKitchen?.['tested'];
  const testedAt = orNull(testKitchen?.['testedAt']);
  const testerNotes = orNull(testKitchen?.['notes']);
  const hero = pictureOrNull(body['heroPicture']);
  const gallery = list(body['gallery'] ?? [], decodeRecipePicture);
  const ingredientGroups = list(body['ingredientGroups'], ingredientGroup);
  const stepGroups = list(body['stepGroups'], stepGroup);
  const tags = record(body['tags']);
  const diets = list(tags?.['diets'], tag<DietState>(DIET_STATES));
  const allergens = list(tags?.['allergens'], tag<AllergenState>(ALLERGEN_STATES));
  const rawScaling = orNull(body['scaling']);
  const decodedScaling = rawScaling === null ? null : scaling(rawScaling);
  const decodedUnits = units(body['units']);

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
    !textOrNull(testedAt) ||
    !textOrNull(testerNotes) ||
    !hero.ok ||
    !gallery ||
    !ingredientGroups ||
    !stepGroups ||
    !textOrNull(publishedAt) ||
    !text(updatedAt) ||
    !diets ||
    !allergens ||
    (rawScaling !== null && decodedScaling === null) ||
    !decodedUnits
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
    testedAt,
    testerNotes,
    heroPicture: hero.picture,
    gallery,
    ingredientGroups,
    stepGroups,
    publishedAt,
    updatedAt,
    diets,
    allergens,
    scaling: decodedScaling,
    units: decodedUnits,
  };
}
