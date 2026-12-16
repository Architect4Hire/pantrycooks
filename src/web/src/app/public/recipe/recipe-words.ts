import { hubPath } from '../../models/hub.models';
import {
  AllergenState,
  DietState,
  RecipeDifficulty,
  RecipePicture,
  RecipeSource,
  RecipeTaxonomy,
  RecipeTerm,
  MeasuringSystem,
  ScaledLine,
  ScaledLineNote,
} from '../../models/recipe.models';

/**
 * The words the recipe page writes around the server's figures (RP.1.10). Formatting only: a duration the server
 * counted in minutes or seconds is written as a cook reads it, and nothing is added, scaled or converted
 * (`.claude/rules/frontend.md`, "Data and errors").
 */

/** "15 min", "1 hr", "1 hr 15 min"; 0 is an answer — a no-cook salad's cook time — and reads "0 min". */
export function minutesWords(minutes: number): string {
  const hours = Math.floor(minutes / 60);
  const rest = minutes % 60;
  if (hours === 0) return `${rest} min`;
  return rest === 0 ? `${hours} hr` : `${hours} hr ${rest} min`;
}

/** A step's timer: "45 sec", "15 min", "1 min 30 sec", "1 hr 30 min". */
export function timerWords(seconds: number): string {
  const minutes = Math.floor(seconds / 60);
  const rest = seconds % 60;
  if (minutes === 0) return `${rest} sec`;
  const whole = minutesWords(minutes);
  return rest === 0 ? whole : `${whole} ${rest} sec`;
}

/**
 * A step's timer length as its button names it (RP.2.4): a whole number of minutes under an hour is the button's own
 * "15-min"; anything else — "1 min 30 sec", "1 hr 30 min" — is said in words.
 */
export function timerLength(seconds: number): { readonly minutes: number; readonly duration: string } {
  return seconds % 60 === 0 && seconds < 3600
    ? { minutes: seconds / 60, duration: '' }
    : { minutes: 0, duration: timerWords(seconds) };
}

export const DIFFICULTY_WORDS: Readonly<Record<RecipeDifficulty, string>> = {
  easy: 'Easy',
  medium: 'Medium',
  hard: 'Hard',
};

/** Where a recipe came from, as its page says it. */
export const SOURCE_WORDS: Readonly<Record<RecipeSource, string>> = {
  editorial: 'The PantryCooks kitchen',
  community: 'A PantryCooks cook',
  pantrypress: 'PantryPress',
  creatorpantry: 'CreatorPantry',
};

/**
 * An allergen's state in words. "Not in the listed ingredients" and never "free of": cross-contact is not assessed, so the
 * strongest thing the page can say is what the listed ingredients are (`.claude/rules/recipes.md`, PC-149).
 */
/** A serving count with its noun: "1 serving", "6 servings". */
export function servingsWords(count: number): string {
  return count === 1 ? '1 serving' : `${count} servings`;
}

const SCALED_NOTE_WORDS: Readonly<Record<Exclude<ScaledLineNote, 'about'>, string>> = {
  smallest: 'rounded up to the smallest measure',
  'part-of-package': 'you’ll use part of it',
  'no-weight': 'no weight is known for it, so it’s measured by volume',
  'no-volume': 'no volume is known for it, so it stays a weight',
};

/**
 * What the page says about amounts shown in the other system (RP.2.2): how the server converted them, in the words of
 * the rules it applied (`units-v1`).
 */
export function conversionWords(system: MeasuringSystem): string {
  return system === 'metric'
    ? 'Shown in metric: weighed ingredients in grams, the rest in millilitres, and small amounts in teaspoons and tablespoons.'
    : 'Shown in US units: teaspoons, tablespoons and cups, and ounces and pounds for what a recipe weighs.';
}

/** What a line left as written says when the read converted the rest (RP.2.2): "not converted to metric". */
export function notConvertedWords(system: MeasuringSystem): string {
  return system === 'metric' ? 'not converted to metric' : 'not converted to US units';
}

/**
 * A scaled line's amount as the page writes it (RP.2.1): the server's figure, with "about" before it when the server
 * says the figure is more than a tenth from the exact one — "about 1/2".
 */
export function scaledAmountWords(line: ScaledLine): string {
  return line.notes.includes('about') ? `about ${line.amount}` : (line.amount ?? '');
}

/** What the page says after a scaled line, for each other note the server attached: "rounded up to the smallest measure". */
export function scaledNoteWords(line: ScaledLine): string[] {
  return line.notes.flatMap((note) => (note === 'about' ? [] : [SCALED_NOTE_WORDS[note]]));
}

export const ALLERGEN_STATE_WORDS: Readonly<Record<AllergenState, string>> = {
  contains: 'Contains',
  'does-not-contain': 'Not in the listed ingredients',
  'not-confirmed': 'Not confirmed',
};

/** A diet's state in words. A label, never advice. */
export const DIET_STATE_WORDS: Readonly<Record<DietState, string>> = {
  suitable: 'Suits',
  'not-suitable': 'Does not suit',
  'not-confirmed': 'Not confirmed',
};

/** The rows of the allergen and diet facts, in the order the page lists them; a state with no tags has no row. */
export function tagRows<S extends string>(
  tags: readonly { name: string; state: S }[],
  order: readonly S[],
  words: Readonly<Record<S, string>>,
): { label: string; names: string }[] {
  return order
    .map((state) => ({
      label: words[state],
      names: tags
        .filter((tag) => tag.state === state)
        .map((tag) => tag.name)
        .join(', '),
    }))
    .filter((row) => row.names.length > 0);
}

/** One term on a recipe page: its words, and the hub it browses when it has one (RP.1.18). */
export interface TaxonomyTermLink {
  /** Catalog's key for it: what a `@for` tracks by, since two terms of one facet may read alike. */
  readonly key: string;
  readonly name: string;
  /** Its hub's address, or null for a facet that has no hubs — a course, a season, a technique. */
  readonly hub: string | null;
}

/**
 * The taxonomy facets the page shows, in order, each with its terms; a facet with none has no row.
 *
 * A cuisine, a main ingredient and an occasion are the three a hub is built for (RP.1.18), so those terms carry
 * the hub to link to and the rest are words. Every term a recipe page shows is one Catalog still offers — a
 * retired one is never shown (PC-132) — so a link here always leads to a hub that exists.
 */
export function taxonomyRows(taxonomy: RecipeTaxonomy): { label: string; terms: TaxonomyTermLink[] }[] {
  const facets: [string, readonly RecipeTerm[], string | null][] = [
    ['Cuisine', taxonomy.cuisines, 'cuisines'],
    ['Course', taxonomy.courses, null],
    ['Meal', taxonomy.mealTypes, null],
    ['Occasion', taxonomy.occasions, 'occasions'],
    ['Season', taxonomy.seasons, null],
    ['Main ingredient', taxonomy.mainIngredients, 'ingredients'],
    ['Technique', taxonomy.techniques, null],
    ['Equipment', taxonomy.equipment, null],
  ];
  return facets
    .map(([label, terms, kind]) => ({
      label,
      terms: terms.map((term) => ({ key: term.key, name: term.name, hub: kind ? hubPath(kind, term.key) : null })),
    }))
    .filter((row) => row.terms.length > 0);
}

/** A picture's credit line — "Photo: Sam Lee · © Sam Lee 2026" — or null when its uploader gave none. */
export function creditWords(picture: RecipePicture): string | null {
  const parts = [
    picture.attribution ? `Photo: ${picture.attribution}` : null,
    picture.rightsHolder ? `© ${picture.rightsHolder}` : null,
  ].filter((part): part is string => part !== null);
  return parts.length > 0 ? parts.join(' · ') : null;
}

/**
 * How many have rated a recipe, as the figure beside its stars (CM-03, RP.3.7): the server's count, grouped for
 * reading, and empty when nobody has — a card then draws no stars at all rather than "(0)".
 */
export function ratingCountWords(count: number): string {
  return count > 0 ? new Intl.NumberFormat('en-US').format(count) : '';
}

/**
 * A recipe's rating read as a sentence: "4.8 out of 5, from 12 ratings", or how to be the first. The figure is the
 * server's, rounded in its one place; this only puts words round it.
 */
export function ratingWords(average: number | null, count: number): string {
  if (average === null || count === 0) return 'No ratings yet';
  const stars = Number.isInteger(average) ? String(average) : average.toFixed(1);
  return `${stars} out of 5, from ${new Intl.NumberFormat('en-US').format(count)} ${count === 1 ? 'rating' : 'ratings'}`;
}

/**
 * How many cooks have made a recipe, read as a sentence (CM-04, RP.3.8): "12 cooks have made this", or how to be the
 * first. The figure is Community's; this only puts words round it.
 */
export function madeItWords(count: number): string {
  if (count <= 0) return 'Nobody has said they made this yet';
  return count === 1 ? '1 cook has made this' : `${new Intl.NumberFormat('en-US').format(count)} cooks have made this`;
}

/**
 * How many times one account has made a recipe, for its own panel: "You made this once", "…twice", "…3 times".
 */
export function timesMadeWords(count: number): string {
  if (count <= 0) return '';
  if (count === 1) return 'You made this once';
  if (count === 2) return 'You made this twice';
  return `You made this ${new Intl.NumberFormat('en-US').format(count)} times`;
}

/**
 * A day a cook says they made a recipe, as Community answers it (`YYYY-MM-DD`), written as a date.
 *
 * Formatted here rather than through `DatePipe` because Angular reads a date-only ISO string as **local** midnight:
 * printed in UTC it comes out a day earlier for anyone east of it, and the server's render and the hydrated one
 * disagree. Read as noon UTC instead, which lands on the same calendar day in every zone, and formatted in UTC so
 * both renders write the same words.
 */
export function madeOnWords(madeOn: string | null): string {
  if (madeOn === null || !/^\d{4}-\d{2}-\d{2}$/.test(madeOn)) return '';

  return new Intl.DateTimeFormat('en-US', {
    timeZone: 'UTC',
    year: 'numeric',
    month: 'long',
    day: 'numeric',
  }).format(new Date(`${madeOn}T12:00:00Z`));
}
