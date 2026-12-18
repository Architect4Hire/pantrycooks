/**
 * Contributors as Editorial answers them (ED-09, RP.4.3): the pages whose names go under a piece's title, the
 * byline a reader sees, and what a visitor reads at `/contributors/:slug`.
 *
 * Decoded at the boundary, like everything else. Every word is the server's — where a contributor comes from, and
 * whether their name is a link — because a page that worked either out from a state would be a second copy of the
 * workflow (`.claude/rules/frontend.md`).
 */

import { EditorialItem, decodeEditorialItemFields } from './editorial.models';

/** Where a contributor comes from, which is what a reader is told under their name. */
export type ContributorOrigin = 'staff' | 'pantrypress' | 'guest';

export const CONTRIBUTOR_ORIGINS: readonly ContributorOrigin[] = ['staff', 'pantrypress', 'guest'];

const ORIGINS: readonly string[] = CONTRIBUTOR_ORIGINS;

/** One contributor as the desk reads them: the piece their page is, and what only a contributor has. */
export interface DeskContributor {
  /** The page itself: the name is its title, the address its slug, the bio its summary. */
  readonly item: EditorialItem;
  readonly origin: ContributorOrigin;
  /** Their own site, or null. */
  readonly externalUrl: string | null;
  /** Whether this page is the caller's own byline. */
  readonly mine: boolean;
  /** Whether any account holds it — never whose. */
  readonly claimed: boolean;
}

/** A page of the desk's contributors, newest change first; `nextCursor` is null on the last. */
export interface ContributorDesk {
  readonly contributors: readonly DeskContributor[];
  readonly nextCursor: string | null;
}

/**
 * A contributor's public page. It exists only while the desk has published it: everything else — a draft, one in
 * review, one approved, one archived, an address nobody has taken — is the same 404.
 */
export interface PublicContributor {
  readonly slug: string;
  /** The name a reader sees. Untrusted text. */
  readonly name: string;
  /** The sentence or two under it, or null. */
  readonly bio: string | null;
  readonly origin: ContributorOrigin;
  /** Their own site, or null. */
  readonly externalUrl: string | null;
  readonly publishedAt: string | null;
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
const orNull = (value: unknown): unknown => (value === undefined ? null : value);
const flag = (value: unknown): value is boolean => typeof value === 'boolean';
const origin = (value: unknown): value is ContributorOrigin => text(value) && ORIGINS.includes(value);

function contributor(value: unknown): DeskContributor | null {
  const body = record(value);
  if (!body) return null;

  const item = decodeEditorialItemFields(body['item']);
  const externalUrl = orNull(body['externalUrl']);

  return item && origin(body['origin']) && textOrNull(externalUrl) && flag(body['mine']) && flag(body['claimed'])
    ? { item, origin: body['origin'], externalUrl, mine: body['mine'], claimed: body['claimed'] }
    : null;
}

export function decodeDeskContributor(value: unknown): DeskContributor | null {
  return contributor(value);
}

export function decodeContributorDesk(value: unknown): ContributorDesk | null {
  const body = record(value);
  if (!body || !Array.isArray(body['contributors'])) return null;

  const contributors: DeskContributor[] = [];
  for (const row of body['contributors']) {
    const decoded = contributor(row);
    if (decoded === null) return null;
    contributors.push(decoded);
  }

  return textOrNull(orNull(body['nextCursor']))
    ? { contributors, nextCursor: orNull(body['nextCursor']) as string | null }
    : null;
}

export function decodePublicContributor(value: unknown): PublicContributor | null {
  const body = record(value);
  if (!body) return null;

  const { slug, name } = body;
  const bio = orNull(body['bio']);
  const externalUrl = orNull(body['externalUrl']);
  const publishedAt = orNull(body['publishedAt']);

  return text(slug) &&
    text(name) &&
    textOrNull(bio) &&
    origin(body['origin']) &&
    textOrNull(externalUrl) &&
    textOrNull(publishedAt)
    ? { slug, name, bio, origin: body['origin'], externalUrl, publishedAt }
    : null;
}

/** What the desk sends to make a contributor's page. */
export interface CreateContributor {
  readonly name: string;
  readonly slug: string;
  readonly bio: string | null;
  readonly origin: ContributorOrigin;
  readonly externalUrl: string | null;
  /**
   * Whether this is the caller's own byline. The server reads the account from the session; a request never carries
   * one, so the desk cannot point a page at somebody else's account.
   */
  readonly mine: boolean;
}

/**
 * What the desk sends to save one. `slug` left null keeps the current address, as every replace on this desk does;
 * `mine` left null leaves whose byline it is alone, which is what a save about the words sends.
 */
export interface SaveContributor {
  readonly version: number;
  readonly name: string;
  readonly slug: string | null;
  readonly bio: string | null;
  readonly origin: ContributorOrigin;
  readonly externalUrl: string | null;
  readonly mine: boolean | null;
}
