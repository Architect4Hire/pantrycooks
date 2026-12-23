/**
 * Affiliate links as Commerce answers them (GR-09, RP.4.6): what a public page is told, and what the desk keeps.
 *
 * Decoded at the boundary. A public answer is the same for every visitor and carries nothing about one: the address is
 * exactly what an editor wrote. An address that is not `https` is not an answer this page draws.
 */

/** What a link is for: one of Catalog's two kinds of thing a cook buys. */
export type AffiliateSubjectKind = 'equipment' | 'ingredient';

export const AFFILIATE_SUBJECT_KINDS: readonly AffiliateSubjectKind[] = ['equipment', 'ingredient'];

export type AffiliateLinkState = 'active' | 'off';

/** What the desk's list may be narrowed to. */
export type AffiliateStateFilter = AffiliateLinkState | 'all';

/** What the server's columns hold, for a form's `maxlength`; the server is what refuses. */
export const AFFILIATE_LIMITS = { product: 120, retailer: 60, url: 2048 } as const;

/** One link as a public page draws it. Every word is untrusted text. */
export interface AffiliateLink {
  readonly id: string;
  readonly product: string;
  readonly retailer: string;
  readonly url: string;
  /** What it is for, in Catalog's words: "Dutch oven". */
  readonly subject: string;
}

/** One link as the desk reads it. */
export interface DeskAffiliateLink extends AffiliateLink {
  readonly subjectKind: AffiliateSubjectKind;
  readonly subjectId: string;
  /** Whether Catalog still offers it: a retired one is on no recipe page. */
  readonly subjectOffered: boolean;
  readonly state: AffiliateLinkState;
  /** Whether it is the one recipe pages show for what it is for: the server's answer. */
  readonly onRecipes: boolean;
  readonly updatedAt: string;
  readonly version: number;
  readonly editable: boolean;
}

export interface DeskAffiliatePage {
  readonly links: readonly DeskAffiliateLink[];
  readonly nextCursor: string | null;
  /** Whether this caller may add one. */
  readonly editable: boolean;
}

/** One thing a link may be for, as the picker offers it. */
export interface AffiliateSubject {
  readonly id: string;
  readonly key: string;
  readonly name: string;
}

/** What adding a link sends. */
export interface AffiliateLinkCreate {
  readonly subjectKind: AffiliateSubjectKind;
  readonly subjectId: string | null;
  readonly product: string;
  readonly retailer: string;
  readonly url: string;
}

/** What saving one sends: the whole of it, from the version it was read at. */
export interface AffiliateLinkSave extends AffiliateLinkCreate {
  readonly version: number;
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const flag = (value: unknown): value is boolean => typeof value === 'boolean';
const https = (value: unknown): value is string => text(value) && value.startsWith('https://');

/** A list whose every item decodes, or null. */
function list<T>(value: unknown, decode: (item: unknown) => T | null): T[] | null {
  if (!Array.isArray(value)) return null;
  const items = value.map(decode);
  return items.every((item) => item !== null) ? (items as T[]) : null;
}

function link(value: unknown): AffiliateLink | null {
  const body = record(value);
  if (!body) return null;
  const { id, product, retailer, url, subject } = body;
  return text(id) && text(product) && text(retailer) && https(url) && text(subject)
    ? { id, product, retailer, url, subject }
    : null;
}

export function decodeAffiliateLinks(value: unknown): readonly AffiliateLink[] | null {
  return list(record(value)?.['links'], link);
}

export function decodeDeskAffiliateLink(value: unknown): DeskAffiliateLink | null {
  const shown = link(value);
  const body = record(value);
  if (!shown || !body) return null;
  const { subjectKind, subjectId, subjectOffered, state, onRecipes, updatedAt, version, editable } = body;
  return (subjectKind === 'equipment' || subjectKind === 'ingredient') &&
    text(subjectId) &&
    flag(subjectOffered) &&
    (state === 'active' || state === 'off') &&
    flag(onRecipes) &&
    text(updatedAt) &&
    typeof version === 'number' &&
    version >= 1 &&
    flag(editable)
    ? { ...shown, subjectKind, subjectId, subjectOffered, state, onRecipes, updatedAt, version, editable }
    : null;
}

export function decodeDeskAffiliatePage(value: unknown): DeskAffiliatePage | null {
  const body = record(value);
  const links = list(body?.['links'], decodeDeskAffiliateLink);
  const nextCursor = body?.['nextCursor'] ?? null;
  const editable = body?.['editable'];
  return links && (nextCursor === null || text(nextCursor)) && flag(editable) ? { links, nextCursor, editable } : null;
}

export function decodeAffiliateSubjects(value: unknown): readonly AffiliateSubject[] | null {
  return list(record(value)?.['subjects'], (item) => {
    const body = record(item);
    if (!body) return null;
    const { id, key, name } = body;
    return text(id) && text(key) && text(name) ? { id, key, name } : null;
  });
}
