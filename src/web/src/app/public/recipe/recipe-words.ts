import {
  AllergenState,
  DietState,
  RecipeDifficulty,
  RecipePicture,
  RecipeSource,
  RecipeTaxonomy,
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

/** The taxonomy facets the page shows, in order, each with the names of its terms; a facet with none has no row. */
export function taxonomyRows(taxonomy: RecipeTaxonomy): { label: string; names: string }[] {
  const facets: [string, readonly { name: string }[]][] = [
    ['Cuisine', taxonomy.cuisines],
    ['Course', taxonomy.courses],
    ['Meal', taxonomy.mealTypes],
    ['Occasion', taxonomy.occasions],
    ['Season', taxonomy.seasons],
    ['Main ingredient', taxonomy.mainIngredients],
    ['Technique', taxonomy.techniques],
    ['Equipment', taxonomy.equipment],
  ];
  return facets
    .map(([label, terms]) => ({ label, names: terms.map((t) => t.name).join(', ') }))
    .filter((row) => row.names.length > 0);
}

/** A picture's credit line — "Photo: Sam Lee · © Sam Lee 2026" — or null when its uploader gave none. */
export function creditWords(picture: RecipePicture): string | null {
  const parts = [
    picture.attribution ? `Photo: ${picture.attribution}` : null,
    picture.rightsHolder ? `© ${picture.rightsHolder}` : null,
  ].filter((part): part is string => part !== null);
  return parts.length > 0 ? parts.join(' · ') : null;
}
