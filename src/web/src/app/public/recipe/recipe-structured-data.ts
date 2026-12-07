import { Recipe, RecipePicture, RecipeStep } from '../../models/recipe.models';

/** A JSON-LD node: plain data, serialized by {@link serializeStructuredData}. */
export type StructuredData = { readonly [key: string]: unknown };

/** The product's own name, which an editorial recipe is credited to until bylines arrive (RP.4.3). */
export const SITE_NAME = 'PantryCooks';

/** The path a recipe's page is at; its canonical URL is this on the page's public origin. */
export const recipePath = (slug: string) => `/recipes/${encodeURIComponent(slug)}`;

/** A URL the server answered — relative to whoever served the page — made absolute on the public origin. */
export function absoluteUrl(url: string, origin: string): string {
  return new URL(url, `${origin}/`).href;
}

/**
 * A picture's renditions in the one format every crawler reads, widest first: the JPEG source when there is one,
 * otherwise the last, which the server orders widest browser support last.
 */
export function crawlableRenditions(picture: RecipePicture): readonly { url: string; width: number; height: number }[] {
  const source = picture.sources.find((s) => s.format === 'jpeg') ?? picture.sources.at(-1);
  return source ? [...source.renditions].reverse() : [];
}

/**
 * schema.org `Recipe` for one published recipe (RP.1.10, `.claude/rules/seo-ssr.md`): only what the public read
 * answered, nothing the page works out.
 *
 * - Every ingredient line is its author's text, verbatim (`.claude/rules/recipes.md`).
 * - Steps carry the server's number as their position and an anchor to the step on the page. A method whose groups
 *   have headings is written as `HowToSection`s; a group with no heading stays plain steps where it stands.
 * - Times are ISO 8601 durations in the server's minutes (`PT75M` is valid and needs no arithmetic); there is no rest
 *   time in schema.org, so it is only in the total, as it is on the page.
 * - `author` is PantryCooks for an editorial recipe and absent otherwise until bylines exist (RP.4.3, RP.3.9).
 * - There is no `aggregateRating`, `nutrition` or `video`: no service answers them yet. There is no
 *   `suitableForDiet` by the owner's decision for RP.1.10 (PC-160): a diet label leaves the page without the caveat
 *   it is shown beside.
 */
export function recipeStructuredData(recipe: Recipe, origin: string): StructuredData {
  const canonical = absoluteUrl(recipePath(recipe.slug), origin);
  const data: Record<string, unknown> = {
    '@context': 'https://schema.org',
    '@type': 'Recipe',
    '@id': `${canonical}#recipe`,
    name: recipe.title,
    url: canonical,
    mainEntityOfPage: canonical,
  };

  if (recipe.summary) data['description'] = recipe.summary;

  if (recipe.heroPicture) {
    const images = crawlableRenditions(recipe.heroPicture).map((r) => absoluteUrl(r.url, origin));
    if (images.length > 0) data['image'] = images;
  }

  if (recipe.publishedAt) data['datePublished'] = recipe.publishedAt;
  data['dateModified'] = recipe.updatedAt;

  if (recipe.source === 'editorial') {
    data['author'] = { '@type': 'Organization', name: SITE_NAME, url: `${origin}/` };
  }

  if (recipe.times) {
    if (recipe.times.prepMinutes !== null) data['prepTime'] = `PT${recipe.times.prepMinutes}M`;
    if (recipe.times.cookMinutes !== null) data['cookTime'] = `PT${recipe.times.cookMinutes}M`;
    data['totalTime'] = `PT${recipe.times.totalMinutes}M`;
  }

  if (recipe.yield) {
    const yields = [
      recipe.yield.servings !== null ? String(recipe.yield.servings) : null,
      recipe.yield.text,
      recipe.yield.batch,
    ].filter((value, index, all): value is string => !!value && all.indexOf(value) === index);
    if (yields.length > 0) data['recipeYield'] = yields.length === 1 ? yields[0] : yields;
  }

  const names = (terms: readonly { name: string }[]) => terms.map((t) => t.name);
  const categories = names(recipe.taxonomy.courses);
  if (categories.length > 0) data['recipeCategory'] = categories;
  const cuisines = names(recipe.taxonomy.cuisines);
  if (cuisines.length > 0) data['recipeCuisine'] = cuisines;
  const keywords = [
    ...recipe.taxonomy.mealTypes,
    ...recipe.taxonomy.occasions,
    ...recipe.taxonomy.seasons,
    ...recipe.taxonomy.mainIngredients,
    ...recipe.taxonomy.techniques,
  ].map((t) => t.name);
  if (keywords.length > 0) data['keywords'] = keywords.join(', ');

  const ingredients = recipe.ingredientGroups.flatMap((group) => group.lines.map((line) => line.text));
  if (ingredients.length > 0) data['recipeIngredient'] = ingredients;

  const instructions = recipeInstructions(recipe, canonical, origin);
  if (instructions.length > 0) data['recipeInstructions'] = instructions;

  return data;
}

function recipeInstructions(recipe: Recipe, canonical: string, origin: string): StructuredData[] {
  const howToStep = (step: RecipeStep): StructuredData => {
    const node: Record<string, unknown> = {
      '@type': 'HowToStep',
      position: step.number,
      text: step.text,
      url: `${canonical}#step-${step.number}`,
    };
    const image = step.picture ? crawlableRenditions(step.picture)[0] : undefined;
    if (image) node['image'] = absoluteUrl(image.url, origin);
    return node;
  };

  return recipe.stepGroups
    .filter((group) => group.steps.length > 0)
    .flatMap((group) =>
      group.heading === null
        ? group.steps.map(howToStep)
        : [{ '@type': 'HowToSection', name: group.heading, itemListElement: group.steps.map(howToStep) }],
    );
}

/** U+2028 and U+2029, written by code point so no raw separator sits in this file. */
const LINE_SEPARATOR = new RegExp(String.fromCharCode(0x2028), 'g');
const PARAGRAPH_SEPARATOR = new RegExp(String.fromCharCode(0x2029), 'g');

/**
 * JSON for a `<script type="application/ld+json">`, safe to put in one: `<`, `>` and `&` are escaped so no text in
 * a recipe can close the element or open a comment, and U+2028 and U+2029 so the result is also valid JavaScript.
 * The JSON parses to exactly the same data.
 */
export function serializeStructuredData(data: StructuredData): string {
  return JSON.stringify(data)
    .replace(/</g, '\\u003c')
    .replace(/>/g, '\\u003e')
    .replace(/&/g, '\\u0026')
    .replace(LINE_SEPARATOR, '\\u2028')
    .replace(PARAGRAPH_SEPARATOR, '\\u2029');
}
