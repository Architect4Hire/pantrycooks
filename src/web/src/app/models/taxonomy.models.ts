/**
 * The managed taxonomy as its editors change it (AD-04, RP.4.5), as Catalog's `/api/v1/admin/catalog/taxonomy` routes
 * exchange it. What a recipe is given its terms from is `Taxonomy` in `catalog.models.ts`: the offered ones alone.
 *
 * Every answer is decoded here and refused whole when it is not what the contract says, so no page draws half a term.
 */

/** A facet, in Catalog's own words for it. One this browser has not been taught is shown by its key. */
export type TaxonomyFacetKey = string;

export type TaxonomyTermState = 'active' | 'retired' | 'merged';
export type TaxonomyStateFilter = TaxonomyTermState | 'all';

/** Every facet Catalog files a term under, in the order a recipe page lists them. */
export const TAXONOMY_FACETS: readonly TaxonomyFacetKey[] = [
  'cuisine',
  'course',
  'meal-type',
  'occasion',
  'season',
  'main-ingredient',
  'technique',
  'equipment',
];

/** The locale every term has words in, and the one the editors' page writes. Another's are kept as they are. */
export const TAXONOMY_LOCALE = 'en-US';

/** Catalog's bounds, for a field's `maxlength`. The server holds every save to them whatever the browser does. */
export const TAXONOMY_LIMITS = { key: 60, name: 80, lede: 300, body: 4000 } as const;

/** The term a merged one stands for. */
export interface MergedIntoTerm {
  readonly id: string;
  readonly key: string;
  readonly name: string;
}

export interface TaxonomyTermSummary {
  readonly id: string;
  readonly facet: TaxonomyFacetKey;
  readonly key: string;
  readonly name: string;
  readonly state: TaxonomyTermState;
  /** What a merge into this term names. */
  readonly version: number;
  /** Whether terms of its kind each have a public page (BR-02). */
  readonly hasHub: boolean;
  /** Whether someone has written that page's words. */
  readonly hasLanding: boolean;
  readonly mergedInto: MergedIntoTerm | null;
  readonly updatedAt: string;
}

export interface TaxonomyTermPage {
  readonly items: readonly TaxonomyTermSummary[];
  readonly nextCursor: string | null;
}

export interface TaxonomyTermName {
  readonly locale: string;
  readonly name: string;
}

/** A hub's words in one locale: `body` is its paragraphs with a blank line between each. */
export interface TaxonomyLanding {
  readonly locale: string;
  readonly lede: string;
  readonly body: string;
}

export interface AdminTaxonomyTerm {
  readonly id: string;
  readonly facet: TaxonomyFacetKey;
  readonly key: string;
  readonly state: TaxonomyTermState;
  readonly version: number;
  readonly hasHub: boolean;
  readonly mergedInto: MergedIntoTerm | null;
  readonly names: readonly TaxonomyTermName[];
  readonly landing: readonly TaxonomyLanding[];
  readonly createdAt: string;
  readonly updatedAt: string;
}

export interface TaxonomyTermCreate {
  readonly facet: TaxonomyFacetKey;
  readonly key: string;
  readonly names: readonly TaxonomyTermName[];
  readonly landing?: readonly TaxonomyLanding[];
}

export interface TaxonomyTermSave {
  readonly version: number;
  readonly names: readonly TaxonomyTermName[];
  /** Left out, the page's words are kept; an empty list clears them. */
  readonly landing?: readonly TaxonomyLanding[];
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const flag = (value: unknown): value is boolean => typeof value === 'boolean';
const version = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value) && value >= 1;
const state = (value: unknown): value is TaxonomyTermState =>
  value === 'active' || value === 'retired' || value === 'merged';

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

/** The survivor, null for none, or `undefined` for something that is neither. */
function mergedInto(value: unknown): MergedIntoTerm | null | undefined {
  if (value === null || value === undefined) return null;
  const body = record(value);
  return body && text(body['id']) && text(body['key']) && text(body['name'])
    ? { id: body['id'], key: body['key'], name: body['name'] }
    : undefined;
}

function summary(value: unknown): TaxonomyTermSummary | null {
  const body = record(value);
  if (!body) return null;
  const { id, facet, key, name, hasHub, hasLanding, updatedAt } = body;
  const into = mergedInto(body['mergedInto']);
  return into !== undefined &&
    text(id) &&
    text(facet) &&
    text(key) &&
    text(name) &&
    state(body['state']) &&
    version(body['version']) &&
    flag(hasHub) &&
    flag(hasLanding) &&
    text(updatedAt)
    ? {
        id,
        facet,
        key,
        name,
        state: body['state'],
        version: body['version'],
        hasHub,
        hasLanding,
        mergedInto: into,
        updatedAt,
      }
    : null;
}

export function decodeTaxonomyTermPage(value: unknown): TaxonomyTermPage | null {
  const body = record(value);
  const items = list(body?.['items'], summary);
  const cursor = body?.['nextCursor'] ?? null;
  return body && items && (cursor === null || text(cursor)) ? { items, nextCursor: cursor } : null;
}

function named(value: unknown): TaxonomyTermName | null {
  const body = record(value);
  return body && text(body['locale']) && text(body['name']) ? { locale: body['locale'], name: body['name'] } : null;
}

function words(value: unknown): TaxonomyLanding | null {
  const body = record(value);
  return body && text(body['locale']) && text(body['lede']) && text(body['body'])
    ? { locale: body['locale'], lede: body['lede'], body: body['body'] }
    : null;
}

export function decodeAdminTaxonomyTerm(value: unknown): AdminTaxonomyTerm | null {
  const body = record(value);
  if (!body) return null;
  const { id, facet, key, hasHub, createdAt, updatedAt } = body;
  const into = mergedInto(body['mergedInto']);
  const names = list(body['names'], named);
  const landing = list(body['landing'], words);
  return into !== undefined &&
    names &&
    landing &&
    text(id) &&
    text(facet) &&
    text(key) &&
    state(body['state']) &&
    version(body['version']) &&
    flag(hasHub) &&
    text(createdAt) &&
    text(updatedAt)
    ? {
        id,
        facet,
        key,
        state: body['state'],
        version: body['version'],
        hasHub,
        mergedInto: into,
        names,
        landing,
        createdAt,
        updatedAt,
      }
    : null;
}
