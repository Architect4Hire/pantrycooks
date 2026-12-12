import { SearchResult, decodeSearchResult } from './search.models';

/**
 * The public home feed as Search answers it (`GET /api/v1/search/home`, RP.1.17, BR-01). Decoded at the boundary.
 * The rows, their words, their order and which recipes are in them are all the server's; the page draws what it is
 * given and works nothing out (`.claude/rules/frontend.md`, "Data and errors").
 */

export interface HomeFeedRow {
  /** Which row it is: `trending`, `for-you`, `seasonal`, `picks`, or one a later server added. */
  readonly key: string;
  /** The words above it — "Popular this week". */
  readonly heading: string;
  /** A sentence under the heading, or null. */
  readonly lede: string | null;
  /**
   * The query string of the search this row stands for, without its `?` — `sort=newest` — or null when there is no
   * search that means the same thing. The page puts it after `/search`; the link's words are the page's.
   */
  readonly moreQuery: string | null;
  /**
   * The row this one stands in for until Search has its own signal, or null when it is itself (PC-204): "For you"
   * carries `trending` while there is nothing personal to rank by, which the row says in words too.
   */
  readonly fallbackOf: string | null;
  /** When the row's order was last worked out, for a row whose order comes from a scheduled pass; else null. */
  readonly asOf: string | null;
  /** The recipes, in the row's order, each in the search answer's card shape so one component draws both. */
  readonly recipes: readonly SearchResult[];
}

export interface HomeFeed {
  readonly computedAt: string;
  /** The rows, in the order the page draws them. A row with nothing to show is not sent. */
  readonly rows: readonly HomeFeedRow[];
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
const orNull = (value: unknown): unknown => (value === undefined ? null : value);

function row(value: unknown): HomeFeedRow | null {
  const r = record(value);
  if (!r || !text(r['key']) || !text(r['heading'])) return null;
  const lede = orNull(r['lede']);
  const moreQuery = orNull(r['moreQuery']);
  const fallbackOf = orNull(r['fallbackOf']);
  const asOf = orNull(r['asOf']);
  if (!textOrNull(lede) || !textOrNull(moreQuery) || !textOrNull(fallbackOf) || !textOrNull(asOf)) return null;
  if (!Array.isArray(r['recipes'])) return null;

  const recipes: SearchResult[] = [];
  for (const item of r['recipes']) {
    const decoded = decodeSearchResult(item);
    if (!decoded) return null;
    recipes.push(decoded);
  }

  return { key: r['key'], heading: r['heading'], lede, moreQuery, fallbackOf, asOf, recipes };
}

/** The feed, or null when the answer is not one. A card is decoded by the search page's own reader. */
export function decodeHomeFeed(value: unknown): HomeFeed | null {
  const r = record(value);
  if (!r || !text(r['computedAt']) || !Array.isArray(r['rows'])) return null;

  const rows: HomeFeedRow[] = [];
  for (const item of r['rows']) {
    const decoded = row(item);
    if (!decoded) return null;
    rows.push(decoded);
  }

  return { computedAt: r['computedAt'], rows };
}
