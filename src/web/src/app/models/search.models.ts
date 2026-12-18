import { RecipeDifficulty, RecipePicture, decodeRecipePicture } from './recipe.models';

/**
 * A page of a recipe search as Search answers it (`GET /api/v1/search/recipes`, RP.1.13, SR-01). Decoded at the
 * boundary. The total, whether it is an estimate, the order and the next page's cursor are all the server's; the page
 * shows them and works nothing out (`.claude/rules/frontend.md`, "Data and errors").
 */

export type SearchSort = 'relevance' | 'quickest' | 'newest' | 'top-rated';

export const SEARCH_SORTS: readonly SearchSort[] = ['relevance', 'quickest', 'newest', 'top-rated'];

/** One recipe in the results: what its card draws. */
export interface SearchResult {
  readonly id: string;
  readonly slug: string;
  readonly title: string;
  readonly summary: string | null;
  /** Who it is from, in the server's words: the source's label until bylines exist (PC-181). */
  readonly byline: string;
  readonly tested: boolean;
  readonly totalMinutes: number | null;
  readonly difficulty: RecipeDifficulty | null;
  /** In the recipe page's own picture shape, so one component draws both (it carries no credit). */
  readonly picture: RecipePicture | null;
  /**
   * Its average rating as the server worked it out (CM-03, RP.3.7), or null for a recipe nobody has rated — never 0,
   * because nobody rated it nought, so the card draws no stars rather than five empty ones.
   */
  readonly rating: number | null;
  /** How many accounts have rated it; 0 when none has. */
  readonly ratingCount: number;
}

/**
 * One facet of a recipe search as Search answers it (RP.1.16): what it is called in a request, the words above it, and
 * every value it offers. The labels and the counts are the server's; the page shows them and works nothing out.
 */
export interface SearchFacet {
  /** Its request parameter: `time`, `diet`, `without`, `cuisine`, `course`, `equipment`, `difficulty`. */
  readonly facet: string;
  /** The words above the group — "Leave out allergens". */
  readonly label: string;
  /** Whether several of its values may be on at once, every one of which then holds. */
  readonly multiple: boolean;
  readonly values: readonly SearchFacetValue[];
}

/** One value of a facet: what to send, the words to show, how many recipes it would give, and whether it is on. */
export interface SearchFacetValue {
  readonly value: string;
  readonly label: string;
  /**
   * How many recipes it would give, with every other filter in force and this facet's own choice set aside. 0 is an
   * answer, not a gap.
   */
  readonly count: number;
  readonly selected: boolean;
}

export interface SearchPage {
  readonly query: string;
  readonly sort: SearchSort;
  /**
   * The ingredients every recipe has (RP.1.15), as the server read them: in matching form ("creme fraiche"), each
   * once, in the order asked. One of Catalog's words means its ingredient and every other word for it.
   */
  readonly include: readonly string[];
  /** The ingredients no recipe has, read the same way; leaving one out leaves out its synonyms too. */
  readonly exclude: readonly string[];
  readonly total: number;
  /** Whether `total` is the index's estimate; the page then says "about". */
  readonly totalIsEstimate: boolean;
  readonly results: readonly SearchResult[];
  /** The next page's cursor, or null when there is no further page that can be shown. */
  readonly nextCursor: string | null;
  /**
   * Every facet a search can be narrowed by, in the order the panel shows them (RP.1.16). Empty on a later page of
   * one search, whose counts the first page already said, and from a server that predates them.
   */
  readonly facets: readonly SearchFacet[];
}

const DIFFICULTIES: readonly string[] = ['easy', 'medium', 'hard'];

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
const whole = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);
const orNull = (value: unknown): unknown => (value === undefined ? null : value);

export function decodeSearchSort(value: unknown): SearchSort | null {
  return text(value) && (SEARCH_SORTS as readonly string[]).includes(value) ? (value as SearchSort) : null;
}

/** One recipe's card as an answer carries it, or null when it is not one. The home feed decodes its rows with this. */
export function decodeSearchResult(value: unknown): SearchResult | null {
  const r = record(value);
  if (!r || !text(r['id']) || !text(r['slug']) || !text(r['title']) || !text(r['byline'])) return null;
  const summary = orNull(r['summary']);
  const minutes = orNull(r['totalMinutes']);
  const difficulty = orNull(r['difficulty']);
  if (!textOrNull(summary) || typeof r['tested'] !== 'boolean') return null;
  if (minutes !== null && !(whole(minutes) && minutes >= 0)) return null;
  if (difficulty !== null && !(text(difficulty) && DIFFICULTIES.includes(difficulty))) return null;

  // The figures are the server's: null and 0 from a server that predates them, which reads as unrated.
  const rating = orNull(r['rating']);
  const ratingCount = orNull(r['ratingCount']);
  if (rating !== null && !(typeof rating === 'number' && rating >= 1 && rating <= 5)) return null;
  if (ratingCount !== null && !(whole(ratingCount) && ratingCount >= 0)) return null;

  const raw = orNull(r['picture']);
  const shaped = record(raw);
  // A card's picture has no credit of its own: it is the recipe page's shape with the credit left empty.
  const picture =
    raw === null ? null : decodeRecipePicture(shaped ? { ...shaped, rightsHolder: null, attribution: null } : raw);
  if (raw !== null && picture === null) return null;

  return {
    id: r['id'],
    slug: r['slug'],
    title: r['title'],
    summary,
    byline: r['byline'],
    tested: r['tested'],
    totalMinutes: minutes,
    difficulty: difficulty as RecipeDifficulty | null,
    picture,
    rating: rating as number | null,
    ratingCount: (ratingCount as number | null) ?? 0,
  };
}

/**
 * The cards for a named set of recipes (`GET /api/v1/search/recipes/cards`, ED-02, RP.4.4), in the order they were
 * asked for. A recipe Search's copy does not hold is not in the answer, so an article naming one that has left the
 * public simply has one card fewer — which is why the page matches each card to its block by id rather than by
 * position.
 */
export function decodeSearchCards(value: unknown): SearchResult[] | null {
  const r = record(value);
  if (!r || !Array.isArray(r['recipes'])) return null;

  const cards: SearchResult[] = [];
  for (const row of r['recipes']) {
    const card = decodeSearchResult(row);
    if (card === null) return null;
    cards.push(card);
  }

  return cards;
}

/** A list of words, or null when it is not one. An absent list is none: a server before RP.1.15 sends none. */
function words(value: unknown): string[] | null {
  if (value === undefined || value === null) return [];
  return Array.isArray(value) && value.every(text) ? [...value] : null;
}

function facetValue(value: unknown): SearchFacetValue | null {
  const r = record(value);
  if (!r || !text(r['value']) || !text(r['label'])) return null;
  if (!whole(r['count']) || r['count'] < 0 || typeof r['selected'] !== 'boolean') return null;

  return { value: r['value'], label: r['label'], count: r['count'], selected: r['selected'] };
}

function facet(value: unknown): SearchFacet | null {
  const r = record(value);
  if (!r || !text(r['facet']) || !text(r['label']) || typeof r['multiple'] !== 'boolean') return null;
  if (!Array.isArray(r['values'])) return null;

  const values: SearchFacetValue[] = [];
  for (const item of r['values']) {
    const decoded = facetValue(item);
    if (!decoded) return null;
    values.push(decoded);
  }

  return { facet: r['facet'], label: r['label'], multiple: r['multiple'], values };
}

/** The facets, or null when they are not a list of them. An absent list is none: a server before RP.1.16 sends none. */
function facets(value: unknown): SearchFacet[] | null {
  if (value === undefined || value === null) return [];
  if (!Array.isArray(value)) return null;

  const decoded: SearchFacet[] = [];
  for (const item of value) {
    const one = facet(item);
    if (!one) return null;
    decoded.push(one);
  }

  return decoded;
}

export function decodeSearchPage(value: unknown): SearchPage | null {
  const r = record(value);
  if (!r || !text(r['query']) || !whole(r['total']) || typeof r['totalIsEstimate'] !== 'boolean') return null;
  const sort = decodeSearchSort(r['sort']);
  const next = orNull(r['nextCursor']);
  if (!sort || !textOrNull(next) || !Array.isArray(r['results'])) return null;
  const include = words(r['include']);
  const exclude = words(r['exclude']);
  if (!include || !exclude) return null;
  const narrowing = facets(r['facets']);
  if (!narrowing) return null;

  const results: SearchResult[] = [];
  for (const item of r['results']) {
    const decoded = decodeSearchResult(item);
    if (!decoded) return null;
    results.push(decoded);
  }

  return {
    query: r['query'],
    sort,
    include,
    exclude,
    total: r['total'],
    totalIsEstimate: r['totalIsEstimate'],
    results,
    nextCursor: next,
    facets: narrowing,
  };
}
