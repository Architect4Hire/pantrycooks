import { SearchResult, decodeSearchResult } from './search.models';

/**
 * The category hubs as Search answers them (`GET /api/v1/search/hubs`, RP.1.18, BR-02). Decoded at the boundary.
 * Every word, figure and order here is the server's: the page draws what it is given and works nothing out
 * (`.claude/rules/frontend.md`, "Data and errors").
 */

/** The kinds of hub there are, which are also their first URL segment. */
export const HUB_KINDS: readonly string[] = ['cuisines', 'ingredients', 'occasions'];

/** One hub as a link to it: the browse page's rows, a hub's siblings, and a sitemap entry. */
export interface HubSummary {
  /** Its kind, and its first URL segment. */
  readonly kind: string;
  /** Catalog's term key, and its second URL segment. */
  readonly key: string;
  /** The term's own words — "Italian". */
  readonly name: string;
  /** The hub's title — "Italian recipes". */
  readonly heading: string;
  readonly recipeCount: number;
  /** When a recipe in it last changed, or null for a hub with none: a sitemap entry's `lastmod`. */
  readonly lastModified: string | null;
}

/** One kind of hub and every hub of it. */
export interface HubGroup {
  readonly kind: string;
  readonly heading: string;
  readonly lede: string;
  readonly hubs: readonly HubSummary[];
}

/** Every hub there is, by kind. */
export interface HubDirectory {
  readonly computedAt: string;
  readonly groups: readonly HubGroup[];
}

/** One hub's figures, as the server counted them. */
export interface HubFacts {
  readonly recipes: number;
  readonly tested: number;
  /** How many are within `quickMinutes`, by the times their authors entered. */
  readonly quick: number;
  readonly quickMinutes: number;
}

/** One category hub: its landing copy, its figures, its first page of recipes and where to go next. */
export interface RecipeHub {
  readonly kind: string;
  readonly key: string;
  readonly name: string;
  /** The page's one heading — "Italian recipes". */
  readonly heading: string;
  /** The sentence under it, and the page's description. */
  readonly lede: string;
  /** Its landing copy, in prose. Never a list of the recipes: the grid is that. */
  readonly paragraphs: readonly string[];
  readonly facts: HubFacts;
  /** The query string of the search that means the same thing, without its `?` — `cuisine=italian`. */
  readonly searchQuery: string;
  /** Whether a crawler should keep this page: false for a hub with no recipes yet (PC-215). */
  readonly indexable: boolean;
  readonly recipes: readonly SearchResult[];
  /**
   * How many of the hub's recipes are not on this page, and so are only in the search it stands for; 0 when the page
   * shows all of them. The server works it out, so the page compares nothing.
   */
  readonly moreInSearch: number;
  /** The other hubs of the same kind, the biggest first. */
  readonly siblings: readonly HubSummary[];
  /**
   * The key that was asked for, when it was a term an editor has merged into this one and this is the survivor's hub
   * (AD-04, RP.4.5); null for a hub read by its own key. The page turns it into a 301 to `key`, as a recipe's retired
   * slug is turned into one (PC-99).
   */
  readonly redirectedFromKey: string | null;
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
const count = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value) && value >= 0;
const orNull = (value: unknown): unknown => (value === undefined ? null : value);

function summary(value: unknown): HubSummary | null {
  const r = record(value);
  if (!r || !text(r['kind']) || !text(r['key']) || !text(r['name']) || !text(r['heading'])) return null;
  if (!count(r['recipeCount'])) return null;
  const lastModified = orNull(r['lastModified']);
  if (!textOrNull(lastModified)) return null;
  return {
    kind: r['kind'],
    key: r['key'],
    name: r['name'],
    heading: r['heading'],
    recipeCount: r['recipeCount'],
    lastModified,
  };
}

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

function group(value: unknown): HubGroup | null {
  const r = record(value);
  if (!r || !text(r['kind']) || !text(r['heading']) || !text(r['lede'])) return null;
  const hubs = list(r['hubs'], summary);
  if (!hubs) return null;
  return { kind: r['kind'], heading: r['heading'], lede: r['lede'], hubs };
}

/** The directory, or null when the answer is not one. */
export function decodeHubDirectory(value: unknown): HubDirectory | null {
  const r = record(value);
  if (!r || !text(r['computedAt'])) return null;
  const groups = list(r['groups'], group);
  return groups ? { computedAt: r['computedAt'], groups } : null;
}

function facts(value: unknown): HubFacts | null {
  const r = record(value);
  if (!r || !count(r['recipes']) || !count(r['tested']) || !count(r['quick'])) return null;

  // A count of 0 is an answer; a threshold of 0 is not — "under 0 min" says nothing, and the server validates that
  // `Search:Hubs:QuickMinutes` is positive, so an answer carrying 0 is one this page cannot read.
  if (!count(r['quickMinutes']) || r['quickMinutes'] === 0) return null;
  return { recipes: r['recipes'], tested: r['tested'], quick: r['quick'], quickMinutes: r['quickMinutes'] };
}

/** One hub, or null when the answer is not one. */
export function decodeRecipeHub(value: unknown): RecipeHub | null {
  const r = record(value);
  if (!r || !text(r['kind']) || !text(r['key']) || !text(r['name'])) return null;
  if (!text(r['heading']) || !text(r['lede']) || !text(r['searchQuery'])) return null;
  if (typeof r['indexable'] !== 'boolean' || !count(r['moreInSearch'])) return null;

  const paragraphs = list(r['paragraphs'], (item) => (text(item) ? item : null));
  const counted = facts(r['facts']);
  const recipes = list(r['recipes'], decodeSearchResult);
  const siblings = list(r['siblings'], summary);
  const redirectedFromKey = orNull(r['redirectedFromKey']);
  if (!paragraphs || !counted || !recipes || !siblings || !textOrNull(redirectedFromKey)) return null;

  return {
    kind: r['kind'],
    key: r['key'],
    name: r['name'],
    heading: r['heading'],
    lede: r['lede'],
    paragraphs,
    facts: counted,
    searchQuery: r['searchQuery'],
    indexable: r['indexable'],
    recipes,
    moreInSearch: r['moreInSearch'],
    siblings,
    redirectedFromKey,
  };
}

/** A hub's own address: `/cuisines/italian`. The kind is the segment, so no table of paths is needed. */
export function hubPath(kind: string, key: string): string {
  return `/${encodeURIComponent(kind)}/${encodeURIComponent(key)}`;
}
