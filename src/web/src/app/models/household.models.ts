/**
 * Households as the Household service answers them (`/api/v1/households`, AC-02, RP.5.1), decoded at the boundary. No
 * answer carries an account id or, for a member, an email address: people are known by the name they chose there.
 */

export type HouseholdKind = 'personal' | 'shared';
export type HouseholdRole = 'owner' | 'member';

export interface HouseholdSummary {
  readonly slug: string;
  readonly name: string;
  readonly kind: HouseholdKind;
  /** What the signed-in account is in it. */
  readonly role: HouseholdRole;
  readonly memberCount: number;
}

export interface Households {
  readonly households: readonly HouseholdSummary[];
  /** Whether the account may make or join another: the server's answer. */
  readonly mayAddMore: boolean;
}

export interface HouseholdMember {
  readonly id: string;
  /** Null only in a personal household, where nobody else reads it. */
  readonly name: string | null;
  readonly role: HouseholdRole;
  readonly isYou: boolean;
}

/** An invitation nobody has used yet. Only the owner is told of any. */
export interface HouseholdInvitation {
  readonly id: string;
  /** Where it was emailed, or null for a link. */
  readonly email: string | null;
  readonly expiresAt: string;
}

export interface Household {
  readonly slug: string;
  readonly name: string;
  readonly kind: HouseholdKind;
  readonly role: HouseholdRole;
  /** The name's version, which a rename sends back. */
  readonly version: number;
  readonly maxMembers: number;
  readonly members: readonly HouseholdMember[];
  readonly invitations: readonly HouseholdInvitation[];
}

export interface InvitationMade {
  readonly invitation: HouseholdInvitation;
  readonly emailed: boolean;
  /** The link to pass on, said this once; null when the invitation was emailed. */
  readonly link: string | null;
}

/** What an invitation is to, for the person who holds it. */
export interface InvitationPreview {
  readonly householdName: string;
  readonly invitedBy: string | null;
  readonly expiresAt: string;
  /** The household's address when this account is already in it. */
  readonly joinedSlug: string | null;
}

/** The server's bounds (`HouseholdLimits`), so a field stops at them. */
export const HOUSEHOLD_LIMITS = { name: 60, memberName: 50, email: 254 } as const;

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || text(value);
const whole = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);
const isKind = (value: unknown): value is HouseholdKind => value === 'personal' || value === 'shared';
const isRole = (value: unknown): value is HouseholdRole => value === 'owner' || value === 'member';

/** A list whose every item decodes, or null. */
function listOf<T>(value: unknown, decode: (item: unknown) => T | null): readonly T[] | null {
  if (!Array.isArray(value)) return null;
  const items = value.map(decode);
  return items.every((item): item is Awaited<T> => item !== null) ? (items as T[]) : null;
}

function decodeSummary(value: unknown): HouseholdSummary | null {
  const body = record(value);
  if (!body) return null;
  const { slug, name, kind, role, memberCount } = body;
  return text(slug) && text(name) && isKind(kind) && isRole(role) && whole(memberCount)
    ? { slug, name, kind, role, memberCount }
    : null;
}

export function decodeHouseholds(value: unknown): Households | null {
  const body = record(value);
  const households = listOf(body?.['households'], decodeSummary);
  const mayAddMore = body?.['mayAddMore'];
  return households && typeof mayAddMore === 'boolean' ? { households, mayAddMore } : null;
}

function decodeMember(value: unknown): HouseholdMember | null {
  const body = record(value);
  if (!body) return null;
  const { id, name, role, isYou } = body;
  return text(id) && textOrNull(name) && isRole(role) && typeof isYou === 'boolean' ? { id, name, role, isYou } : null;
}

function decodeInvitation(value: unknown): HouseholdInvitation | null {
  const body = record(value);
  if (!body) return null;
  const { id, email, expiresAt } = body;
  return text(id) && textOrNull(email) && text(expiresAt) ? { id, email, expiresAt } : null;
}

export function decodeHousehold(value: unknown): Household | null {
  const body = record(value);
  if (!body) return null;
  const { slug, name, kind, role, version, maxMembers } = body;
  const members = listOf(body['members'], decodeMember);
  const invitations = listOf(body['invitations'], decodeInvitation);
  return text(slug) &&
    text(name) &&
    isKind(kind) &&
    isRole(role) &&
    whole(version) &&
    whole(maxMembers) &&
    members &&
    invitations
    ? { slug, name, kind, role, version, maxMembers, members, invitations }
    : null;
}

export function decodeInvitationMade(value: unknown): InvitationMade | null {
  const body = record(value);
  if (!body) return null;
  const invitation = decodeInvitation(body['invitation']);
  const { emailed, link } = body;
  return invitation && typeof emailed === 'boolean' && textOrNull(link) ? { invitation, emailed, link } : null;
}

export function decodeInvitationPreview(value: unknown): InvitationPreview | null {
  const body = record(value);
  if (!body) return null;
  const { householdName, invitedBy, expiresAt, joinedSlug } = body;
  return text(householdName) && textOrNull(invitedBy) && text(expiresAt) && textOrNull(joinedSlug)
    ? { householdName, invitedBy, expiresAt, joinedSlug }
    : null;
}
