import { RecipeDifficulty, RecipePicture, decodeRecipePicture } from './recipe.models';

/**
 * A page of a recipe search as Search answers it (`GET /api/v1/search/recipes`, RP.1.13, SR-01). Decoded at the
 * boundary. The total, whether it is an estimate, the order and the next page's cursor are all the server's; the page
 * shows them and works nothing out (`.claude/rules/frontend.md`, "Data and errors").
 */

export type SearchSort = 'relevance' | 'quickest' | 'newest';

export const SEARCH_SORTS: readonly SearchSort[] = ['relevance', 'quickest', 'newest'];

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

function result(value: unknown): SearchResult | null {
  const r = record(value);
  if (!r || !text(r['id']) || !text(r['slug']) || !text(r['title']) || !text(r['byline'])) return null;
  const summary = orNull(r['summary']);
  const minutes = orNull(r['totalMinutes']);
  const difficulty = orNull(r['difficulty']);
  if (!textOrNull(summary) || typeof r['tested'] !== 'boolean') return null;
  if (minutes !== null && !(whole(minutes) && minutes >= 0)) return null;
  if (difficulty !== null && !(text(difficulty) && DIFFICULTIES.includes(difficulty))) return null;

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
  };
}

/** A list of words, or null when it is not one. An absent list is none: a server before RP.1.15 sends none. */
function words(value: unknown): string[] | null {
  if (value === undefined || value === null) return [];
  return Array.isArray(value) && value.every(text) ? [...value] : null;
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

  const results: SearchResult[] = [];
  for (const item of r['results']) {
    const decoded = result(item);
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
  };
}
