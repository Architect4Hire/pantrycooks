/**
 * The ingredient catalogue (RP.0.9, AD-03), as Catalog's `/api/v1/catalog` and `/api/v1/admin/catalog` routes exchange
 * it. Decoded at the boundary: nothing here is trusted because a response said so. Every figure — a density in grams
 * per millilitre above all — is the server's; the browser shows it and works nothing out.
 */

export type IngredientStatus = 'active' | 'retired' | 'merged';
export type IngredientStatusFilter = IngredientStatus | 'all';
export type AllergenStatus = 'contains' | 'does-not-contain';
export type AllergenSource = 'regulatory-list' | 'editor-review';
export type DietStatus = 'suitable' | 'not-suitable';

/**
 * How a recipe measures an ingredient (RP.2.2): what decides whether an amount of it is a weight or a volume in the
 * other measuring system. No answer is measured by volume in metric and stays a weight in US units.
 */
export type MeasureAnswer = 'weighed' | 'by-volume' | 'poured';
const MEASURES: readonly string[] = ['weighed', 'by-volume', 'poured'];

/**
 * The diets an ingredient is answered for (RP.1.9). Dairy-free is the milk allergen's answer, and low-carb, keto and
 * the rest depend on amounts rather than on what an ingredient is, so none of them is answered here.
 */
export const ANSWERABLE_DIETS: readonly string[] = ['vegetarian', 'vegan', 'gluten-free'];

export interface CatalogTerm {
  readonly key: string;
  readonly name: string;
}

export interface CatalogUnit {
  readonly key: string;
  readonly name: string;
  readonly plural: string;
  readonly abbreviation: string;
  readonly dimension: string;
  readonly system: string;
}

export interface CatalogLimits {
  readonly keyMaxLength: number;
  readonly termMaxLength: number;
  readonly maxSynonymsPerLocale: number;
  readonly citationMaxLength: number;
  readonly queryMaxLength: number;
}

/** What an ingredient may refer to, in one locale. */
export interface CatalogReference {
  readonly locale: string;
  readonly locales: readonly string[];
  readonly aisles: readonly CatalogTerm[];
  readonly allergens: readonly CatalogTerm[];
  readonly diets: readonly CatalogTerm[];
  readonly units: readonly CatalogUnit[];
  readonly nutritionSources: readonly CatalogTerm[];
  readonly limits: CatalogLimits;
}

/** An ingredient a word means, and how the word matched. */
export interface IngredientMatch {
  readonly id: string;
  readonly key: string;
  readonly name: string;
  readonly plural: string | null;
  readonly matchedBy: string;
  readonly matchedText: string;
}

export interface IngredientSuggestions {
  readonly query: string;
  readonly items: readonly IngredientMatch[];
}

export interface IngredientSummary {
  readonly id: string;
  readonly key: string;
  readonly name: string;
  readonly status: IngredientStatus;
  readonly aisle: string | null;
  readonly updatedAt: string;
}

export interface IngredientPage {
  readonly items: readonly IngredientSummary[];
  readonly nextCursor: string | null;
}

export interface LocalizedTerm {
  readonly locale: string;
  readonly singular: string;
  readonly plural: string | null;
}

export interface Density {
  readonly grams: number;
  readonly amount: number;
  readonly unit: string;
  /** The server's figure, worked out from the three above. */
  readonly gramsPerMillilitre: number;
  readonly citation: string;
}

export interface AllergenFlag {
  readonly allergen: string;
  readonly status: AllergenStatus;
  readonly source: AllergenSource;
  readonly citation: string;
}

/** Whether the ingredient suits one diet, from an editor's review. A diet with no answer is not confirmed — never "suitable". */
export interface DietAnswer {
  readonly diet: string;
  readonly status: DietStatus;
  readonly source: 'editor-review';
  readonly citation: string;
}

export interface NutritionLink {
  readonly source: string;
  readonly externalId: string;
}

/** An ingredient as its editors see it. An allergen with no flag is not confirmed — never "free of". */
export interface AdminIngredient {
  readonly id: string;
  readonly key: string;
  readonly status: IngredientStatus;
  readonly version: number;
  readonly mergedInto: { readonly id: string; readonly key: string; readonly name: string } | null;
  readonly names: readonly LocalizedTerm[];
  readonly synonyms: readonly LocalizedTerm[];
  readonly aisle: string | null;
  readonly density: Density | null;
  readonly allergens: readonly AllergenFlag[];
  readonly diets: readonly DietAnswer[];
  /** How a recipe measures it (RP.2.2), or null for no answer. */
  readonly measure: MeasureAnswer | null;
  readonly nutrition: readonly NutritionLink[];
  readonly createdAt: string;
  readonly updatedAt: string;
}

/** The fields an editor sends: the whole ingredient. Every list is sent, so none is cleared by leaving it out. */
export interface IngredientFields {
  readonly names: readonly LocalizedTerm[];
  readonly synonyms: readonly LocalizedTerm[];
  readonly aisle: string | null;
  readonly density: {
    readonly grams: number;
    readonly amount: number;
    readonly unit: string;
    readonly citation: string;
  } | null;
  readonly allergens: readonly AllergenFlag[];
  readonly diets: readonly DietAnswer[];
  /** Always sent, so a save says what it means: `unanswered` clears an answer (RP.2.2). */
  readonly measure: MeasureAnswer | 'unanswered';
  readonly nutrition: readonly NutritionLink[];
}

export interface IngredientCreate extends IngredientFields {
  readonly key: string;
}

export interface IngredientSave extends IngredientFields {
  readonly version: number;
}

/** The codes the pages branch on. The server's own; renaming one there is a breaking change. */
export const CatalogCodes = {
  stale: 'catalog.ingredient.stale.conflict',
  notFound: 'catalog.ingredient.not_found',
  merged: 'catalog.ingredient.merged.conflict',
  forbidden: 'forbidden',
} as const;

export const INGREDIENT_STATUSES: readonly IngredientStatus[] = ['active', 'retired', 'merged'];

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
const wholeNumber = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);
const number = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value);
const status = (value: unknown): value is IngredientStatus =>
  value === 'active' || value === 'retired' || value === 'merged';

/** Every item decoded by `decode`, or null when one cannot be. */
function list<T>(value: unknown, decode: (item: unknown) => T | null): T[] | null {
  if (!Array.isArray(value)) return null;
  const decoded: T[] = [];
  for (const item of value) {
    const one = decode(item);
    if (one === null) return null;
    decoded.push(one);
  }
  return decoded;
}

function term(value: unknown): CatalogTerm | null {
  const body = record(value);
  return body && text(body['key']) && text(body['name']) ? { key: body['key'], name: body['name'] } : null;
}

function unit(value: unknown): CatalogUnit | null {
  const body = record(value);
  if (!body) return null;
  const { key, name, plural, abbreviation, dimension, system } = body;
  return text(key) && text(name) && text(plural) && text(abbreviation) && text(dimension) && text(system)
    ? { key, name, plural, abbreviation, dimension, system }
    : null;
}

function limits(value: unknown): CatalogLimits | null {
  const body = record(value);
  if (!body) return null;
  const { keyMaxLength, termMaxLength, maxSynonymsPerLocale, citationMaxLength, queryMaxLength } = body;
  return wholeNumber(keyMaxLength) &&
    wholeNumber(termMaxLength) &&
    wholeNumber(maxSynonymsPerLocale) &&
    wholeNumber(citationMaxLength) &&
    wholeNumber(queryMaxLength)
    ? { keyMaxLength, termMaxLength, maxSynonymsPerLocale, citationMaxLength, queryMaxLength }
    : null;
}

export function decodeCatalogReference(value: unknown): CatalogReference | null {
  const body = record(value);
  if (!body || !text(body['locale'])) return null;
  const locales = list(body['locales'], (item) => (text(item) ? item : null));
  const aisles = list(body['aisles'], term);
  const allergens = list(body['allergens'], term);
  const diets = list(body['diets'], term);
  const units = list(body['units'], unit);
  const nutritionSources = list(body['nutritionSources'], term);
  const decodedLimits = limits(body['limits']);
  return locales && aisles && allergens && diets && units && nutritionSources && decodedLimits
    ? { locale: body['locale'], locales, aisles, allergens, diets, units, nutritionSources, limits: decodedLimits }
    : null;
}

function match(value: unknown): IngredientMatch | null {
  const body = record(value);
  if (!body) return null;
  const { id, key, name, plural, matchedBy, matchedText } = body;
  return text(id) && text(key) && text(name) && textOrNull(plural) && text(matchedBy) && text(matchedText)
    ? { id, key, name, plural, matchedBy, matchedText }
    : null;
}

export function decodeIngredientSuggestions(value: unknown): IngredientSuggestions | null {
  const body = record(value);
  const items = list(body?.['items'], match);
  return body && text(body['query']) && items ? { query: body['query'], items } : null;
}

function summary(value: unknown): IngredientSummary | null {
  const body = record(value);
  if (!body) return null;
  const { id, key, name, aisle, updatedAt } = body;
  return text(id) && text(key) && text(name) && status(body['status']) && textOrNull(aisle) && text(updatedAt)
    ? { id, key, name, status: body['status'], aisle, updatedAt }
    : null;
}

export function decodeIngredientPage(value: unknown): IngredientPage | null {
  const body = record(value);
  const items = list(body?.['items'], summary);
  return body && items && textOrNull(body['nextCursor']) ? { items, nextCursor: body['nextCursor'] } : null;
}

function localized(value: unknown): LocalizedTerm | null {
  const body = record(value);
  return body && text(body['locale']) && text(body['singular']) && textOrNull(body['plural'])
    ? { locale: body['locale'], singular: body['singular'], plural: body['plural'] }
    : null;
}

function density(value: unknown): Density | null {
  const body = record(value);
  if (!body) return null;
  const { grams, amount, unit: unitKey, gramsPerMillilitre, citation } = body;
  return number(grams) && number(amount) && text(unitKey) && number(gramsPerMillilitre) && text(citation)
    ? { grams, amount, unit: unitKey, gramsPerMillilitre, citation }
    : null;
}

function allergenFlag(value: unknown): AllergenFlag | null {
  const body = record(value);
  if (!body) return null;
  const { allergen, citation } = body;
  const flagStatus = body['status'];
  const source = body['source'];
  return text(allergen) &&
    (flagStatus === 'contains' || flagStatus === 'does-not-contain') &&
    (source === 'regulatory-list' || source === 'editor-review') &&
    text(citation)
    ? { allergen, status: flagStatus, source, citation }
    : null;
}

function dietAnswer(value: unknown): DietAnswer | null {
  const body = record(value);
  if (!body) return null;
  const { diet, citation } = body;
  const answer = body['status'];
  return text(diet) &&
    (answer === 'suitable' || answer === 'not-suitable') &&
    body['source'] === 'editor-review' &&
    text(citation)
    ? { diet, status: answer, source: 'editor-review', citation }
    : null;
}

function nutritionLink(value: unknown): NutritionLink | null {
  const body = record(value);
  return body && text(body['source']) && text(body['externalId'])
    ? { source: body['source'], externalId: body['externalId'] }
    : null;
}

export function decodeAdminIngredient(value: unknown): AdminIngredient | null {
  const body = record(value);
  if (!body) return null;
  const { id, key, version, aisle, createdAt, updatedAt } = body;
  const names = list(body['names'], localized);
  const synonyms = list(body['synonyms'], localized);
  const allergens = list(body['allergens'], allergenFlag);
  const diets = list(body['diets'], dietAnswer);
  const nutrition = list(body['nutrition'], nutritionLink);

  const mergedBody = body['mergedInto'];
  const mergedRecord = record(mergedBody);
  const mergedInto =
    mergedRecord && text(mergedRecord['id']) && text(mergedRecord['key']) && text(mergedRecord['name'])
      ? { id: mergedRecord['id'], key: mergedRecord['key'], name: mergedRecord['name'] }
      : null;
  if (mergedBody !== null && mergedInto === null) return null;

  const densityBody = body['density'];
  const decodedDensity = densityBody === null ? null : density(densityBody);
  if (densityBody !== null && decodedDensity === null) return null;

  // Absent from an answer older than RP.2.2: no answer.
  const measure = body['measure'] ?? null;
  if (measure !== null && !(text(measure) && MEASURES.includes(measure))) return null;

  return text(id) &&
    text(key) &&
    status(body['status']) &&
    wholeNumber(version) &&
    names &&
    synonyms &&
    textOrNull(aisle) &&
    allergens &&
    diets &&
    nutrition &&
    text(createdAt) &&
    text(updatedAt)
    ? {
        id,
        key,
        status: body['status'],
        version,
        mergedInto,
        names,
        synonyms,
        aisle,
        density: decodedDensity,
        allergens,
        diets,
        measure: measure as MeasureAnswer | null,
        nutrition,
        createdAt,
        updatedAt,
      }
    : null;
}

/** One term a recipe may be given, as Catalog offers it (`/api/v1/catalog/taxonomy`, RP.1.6, RC-06). */
export interface TaxonomyTerm {
  /** The key a recipe names it by. */
  readonly key: string;
  /** Its words in the locale Catalog answered in. The page shows these and writes none of its own. */
  readonly name: string;
}

/** One facet's offered terms, in Catalog's own order. A retired term is not offered and is not here. */
export interface TaxonomyFacet {
  readonly facet: string;
  readonly terms: readonly TaxonomyTerm[];
}

/** The managed taxonomy: every facet, each listed even when it has no terms. */
export interface Taxonomy {
  readonly locale: string;
  readonly facets: readonly TaxonomyFacet[];
}

export function decodeTaxonomy(value: unknown): Taxonomy | null {
  const body =
    typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>) : null;
  if (!body) return null;

  const { locale, facets } = body;
  if (typeof locale !== 'string' || !Array.isArray(facets)) return null;

  const decoded: TaxonomyFacet[] = [];
  for (const row of facets) {
    const facet =
      typeof row === 'object' && row !== null && !Array.isArray(row) ? (row as Record<string, unknown>) : null;
    if (!facet || typeof facet['facet'] !== 'string' || !Array.isArray(facet['terms'])) return null;

    const terms: TaxonomyTerm[] = [];
    for (const item of facet['terms'] as unknown[]) {
      const term =
        typeof item === 'object' && item !== null && !Array.isArray(item) ? (item as Record<string, unknown>) : null;
      if (!term || typeof term['key'] !== 'string' || typeof term['name'] !== 'string') return null;
      terms.push({ key: term['key'], name: term['name'] });
    }

    decoded.push({ facet: facet['facet'], terms });
  }

  return { locale, facets: decoded };
}

// --- The taxonomy manager (AD-04, RP.4.5) ---------------------------------------------------------------------

/** Where a managed term is in its life. A merged term answers as another and is never changed again. */
export type TaxonomyTermState = 'active' | 'retired' | 'merged';
export type TaxonomyTermStateFilter = TaxonomyTermState | 'all';
const TERM_STATES: readonly string[] = ['active', 'retired', 'merged'];

/**
 * A term's words in one locale: the name every page shows it by, and — where an editor has written it — the landing
 * copy of the page that browses it. Both are the server's; the page draws them and writes none of its own.
 */
export interface TaxonomyTermWords {
  readonly locale: string;
  readonly name: string;
  /** One sentence under the browsing page's title, or null where nobody has written one. */
  readonly lede: string | null;
  /** That page's landing copy in prose, empty where none is written. */
  readonly paragraphs: readonly string[];
}

/** The term a merged one now answers as. */
export interface MergedIntoTerm {
  readonly id: string;
  readonly key: string;
  readonly name: string;
}

/** One term in the editors' list: enough for a row. */
export interface TaxonomyTermSummary {
  readonly id: string;
  readonly facet: string;
  readonly key: string;
  readonly name: string;
  readonly state: TaxonomyTermState;
  /** Whether an editor has written landing copy for it, so the list says which categories still need words. */
  readonly hasCopy: boolean;
  readonly updatedAt: string;
}

/** A page of the editors' list, by facet then key. */
export interface TaxonomyTermPage {
  readonly items: readonly TaxonomyTermSummary[];
  readonly nextCursor: string | null;
}

/** A term as its editors see it. Its facet and its key are chosen once and never change. */
export interface AdminTaxonomyTerm {
  readonly id: string;
  readonly facet: string;
  readonly key: string;
  readonly state: TaxonomyTermState;
  readonly version: number;
  readonly mergedInto: MergedIntoTerm | null;
  readonly words: readonly TaxonomyTermWords[];
  readonly createdAt: string;
  readonly updatedAt: string;
}

/** The lengths the editors' form holds a term to before the server refuses. */
export interface TaxonomyLimits {
  readonly keyMaxLength: number;
  readonly nameMaxLength: number;
  readonly ledeMaxLength: number;
  readonly paragraphMaxLength: number;
  readonly maxParagraphs: number;
}

/** What the manager may name and how far it may go. */
export interface TaxonomyReference {
  readonly facets: readonly string[];
  readonly states: readonly string[];
  readonly locales: readonly string[];
  readonly defaultLocale: string;
  readonly limits: TaxonomyLimits;
}

/** A term's words as the form sends them. A blank lede or paragraph is no copy, which the server decides. */
export interface TaxonomyTermWordsInput {
  readonly locale: string;
  readonly name: string;
  readonly lede: string | null;
  readonly paragraphs: readonly string[];
}

export interface TaxonomyTermCreate {
  readonly facet: string;
  readonly key: string;
  readonly words: readonly TaxonomyTermWordsInput[];
}

export interface TaxonomyTermSave {
  readonly version: number;
  readonly words: readonly TaxonomyTermWordsInput[];
}

const termState = (value: unknown): value is TaxonomyTermState =>
  typeof value === 'string' && TERM_STATES.includes(value);

function termWords(value: unknown): TaxonomyTermWords | null {
  const body = record(value);
  if (!body || !text(body['locale']) || !text(body['name']) || !textOrNull(body['lede'])) return null;
  const paragraphs = list(body['paragraphs'], (item) => (text(item) ? item : null));
  return paragraphs ? { locale: body['locale'], name: body['name'], lede: body['lede'], paragraphs } : null;
}

function mergedInto(value: unknown): MergedIntoTerm | null {
  const body = record(value);
  return body && text(body['id']) && text(body['key']) && text(body['name'])
    ? { id: body['id'], key: body['key'], name: body['name'] }
    : null;
}

function termSummary(value: unknown): TaxonomyTermSummary | null {
  const body = record(value);
  if (!body || !text(body['id']) || !text(body['facet']) || !text(body['key']) || !text(body['name'])) return null;
  if (!termState(body['state']) || typeof body['hasCopy'] !== 'boolean' || !text(body['updatedAt'])) return null;
  return {
    id: body['id'],
    facet: body['facet'],
    key: body['key'],
    name: body['name'],
    state: body['state'],
    hasCopy: body['hasCopy'],
    updatedAt: body['updatedAt'],
  };
}

export function decodeTaxonomyTermPage(value: unknown): TaxonomyTermPage | null {
  const body = record(value);
  const items = list(body?.['items'], termSummary);
  return body && items && textOrNull(body['nextCursor']) ? { items, nextCursor: body['nextCursor'] } : null;
}

export function decodeAdminTaxonomyTerm(value: unknown): AdminTaxonomyTerm | null {
  const body = record(value);
  if (!body || !text(body['id']) || !text(body['facet']) || !text(body['key'])) return null;
  if (!termState(body['state']) || !wholeNumber(body['version'])) return null;
  if (!text(body['createdAt']) || !text(body['updatedAt'])) return null;

  const words = list(body['words'], termWords);
  if (!words) return null;

  // A merged term names its survivor and nothing else does, so an answer that says "merged" without one, or names one
  // while saying anything else, is an answer this page cannot read.
  const survivor =
    body['mergedInto'] === undefined || body['mergedInto'] === null ? null : mergedInto(body['mergedInto']);
  if (body['state'] === 'merged' ? survivor === null : survivor !== null) return null;

  return {
    id: body['id'],
    facet: body['facet'],
    key: body['key'],
    state: body['state'],
    version: body['version'],
    mergedInto: survivor,
    words,
    createdAt: body['createdAt'],
    updatedAt: body['updatedAt'],
  };
}

function taxonomyLimits(value: unknown): TaxonomyLimits | null {
  const body = record(value);
  if (!body) return null;
  const fields = ['keyMaxLength', 'nameMaxLength', 'ledeMaxLength', 'paragraphMaxLength', 'maxParagraphs'] as const;
  if (fields.some((field) => !wholeNumber(body[field]) || (body[field] as number) < 1)) return null;
  return {
    keyMaxLength: body['keyMaxLength'] as number,
    nameMaxLength: body['nameMaxLength'] as number,
    ledeMaxLength: body['ledeMaxLength'] as number,
    paragraphMaxLength: body['paragraphMaxLength'] as number,
    maxParagraphs: body['maxParagraphs'] as number,
  };
}

export function decodeTaxonomyReference(value: unknown): TaxonomyReference | null {
  const body = record(value);
  if (!body || !text(body['defaultLocale'])) return null;
  const facets = list(body['facets'], (item) => (text(item) ? item : null));
  const states = list(body['states'], (item) => (text(item) ? item : null));
  const locales = list(body['locales'], (item) => (text(item) ? item : null));
  const bounds = taxonomyLimits(body['limits']);
  if (!facets || !states || !locales || !bounds || facets.length === 0 || locales.length === 0) return null;
  return { facets, states, locales, defaultLocale: body['defaultLocale'], limits: bounds };
}

/** How a facet reads in a heading: `main-ingredient` as "Main ingredient". The words are the key's own. */
export function facetLabel(facet: string): string {
  const words = facet.replace(/-/g, ' ');
  return words.charAt(0).toUpperCase() + words.slice(1);
}
