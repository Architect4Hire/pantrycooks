/**
 * The editorial desk as Editorial answers it (`/api/v1/admin/cms`, AD-01, RP.4.1). Decoded at the boundary: nothing
 * here is trusted because a response said so.
 *
 * Every word and figure is the server's — the state a piece is in, what this caller may do to it next, and whether
 * they may change it. The page draws them and works nothing out (`.claude/rules/frontend.md`, "Data and errors"): a
 * page that decided for itself which buttons a state allows would be a second copy of the workflow.
 */

import { ContributorByline, decodeContributorBylines } from './byline.models';

/**
 * What the desk publishes. An article's body is RP.4.4's; menus, hubs and newsletters follow. A `contributor` is a
 * page too (ED-09, RP.4.3) — the name a byline points at — and is made at its own route, not the desk's generic
 * create.
 */
export type EditorialKind = 'article' | 'menu' | 'hub' | 'newsletter' | 'contributor';

/** Where a piece is: `Draft → InReview → Approved → Scheduled → Published → Archived`. */
export type EditorialState = 'draft' | 'in-review' | 'approved' | 'scheduled' | 'published' | 'archived';

/** One move through the workflow, as the server names it. */
export type EditorialVerb =
  'submit' | 'approve' | 'request-changes' | 'schedule' | 'unschedule' | 'publish' | 'archive';

/**
 * One move this caller may take, and what taking it needs. The requirements are the server's and travel beside the
 * verb: a page that knew which moves need words, or a time, would be a second copy of the workflow (PC-363).
 */
export interface EditorialMove {
  readonly verb: EditorialVerb;
  readonly needsNote: boolean;
  readonly needsInstant: boolean;
}

export const EDITORIAL_KINDS: readonly EditorialKind[] = ['article', 'menu', 'hub', 'newsletter', 'contributor'];

/**
 * The kinds the desk's own list and its generic create work in. A contributor's page is written and read on the
 * contributors' page of the desk, because what only a contributor has does not fit a piece's own form.
 */
export const EDITORIAL_PIECE_KINDS: readonly EditorialKind[] = ['article', 'menu', 'hub', 'newsletter'];

export const EDITORIAL_STATES: readonly EditorialState[] = [
  'draft',
  'in-review',
  'approved',
  'scheduled',
  'published',
  'archived',
];

const KINDS: readonly string[] = EDITORIAL_KINDS;
const STATES: readonly string[] = EDITORIAL_STATES;
const VERBS: readonly string[] = [
  'submit',
  'approve',
  'request-changes',
  'schedule',
  'unschedule',
  'publish',
  'archive',
];

/** One piece on the desk. */
export interface EditorialItem {
  readonly id: string;
  readonly kind: EditorialKind;
  readonly state: EditorialState;
  /** Its title as its writer typed it. Untrusted text. */
  readonly title: string;
  readonly slug: string;
  readonly summary: string | null;
  /**
   * Who worked on it at the desk, or null once that account has been deleted. **Not the byline**: this is whose
   * piece it is in the workflow, and `byline` is whose name a reader sees (ED-09, RP.4.3).
   */
  readonly writerAccountId: string | null;
  /**
   * The names under the title, in order, and whether each is a link — which it is only where the desk has published
   * that contributor's page. Empty where the desk has named nobody.
   */
  readonly byline: readonly ContributorByline[];
  readonly createdAt: string;
  readonly updatedAt: string;
  /** When it goes live, while it is scheduled; null in every other state. */
  readonly scheduledFor: string | null;
  /** When it first became public, or null. Archiving does not unsay it. */
  readonly publishedAt: string | null;
  /** What the next save or move must name. */
  readonly version: number;
  /**
   * What this caller may do to it next, and what each of those moves needs. The server's answer, from the workflow,
   * their own roles and whose piece it is.
   */
  readonly available: readonly EditorialMove[];
  /** Whether this caller may change its fields. */
  readonly editable: boolean;
}

/** One piece, and the words an editor last sent it back with. */
export interface EditorialItemDetail {
  readonly item: EditorialItem;
  /** What an editor last asked for, or null. Untrusted text; the desk reads it and nobody else does. */
  readonly reviewNote: string | null;
}

/** A page of the desk, newest change first; `nextCursor` is null on the last. */
export interface EditorialDesk {
  readonly items: readonly EditorialItem[];
  readonly nextCursor: string | null;
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
/** Undefined reads as null: an optional field the server added later is absent from an older answer. */
const orNull = (value: unknown): unknown => (value === undefined ? null : value);
const whole = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);
const flag = (value: unknown): value is boolean => typeof value === 'boolean';

const kind = (value: unknown): value is EditorialKind => text(value) && KINDS.includes(value);
const state = (value: unknown): value is EditorialState => text(value) && STATES.includes(value);

/** The moves the server offered, dropping any verb this build does not know rather than refusing the answer. */
function moves(value: unknown): EditorialMove[] | null {
  if (!Array.isArray(value)) return null;

  const offered: EditorialMove[] = [];
  for (const row of value) {
    const move = record(row);
    if (!move) return null;
    if (!text(move['verb']) || !VERBS.includes(move['verb'])) continue;
    if (!flag(move['needsNote']) || !flag(move['needsInstant'])) return null;
    offered.push({
      verb: move['verb'] as EditorialVerb,
      needsNote: move['needsNote'],
      needsInstant: move['needsInstant'],
    });
  }

  return offered;
}

/**
 * One piece as the desk answers it. Exported because a contributor's page is a piece too, and its own answer carries
 * this inside it (`contributor.models.ts`) — one decoder, so the two cannot drift.
 */
export function decodeEditorialItemFields(value: unknown): EditorialItem | null {
  const body = record(value);
  if (!body) return null;

  const { id, title, slug, createdAt, updatedAt, version } = body;
  const summary = orNull(body['summary']);
  const writerAccountId = orNull(body['writerAccountId']);
  const scheduledFor = orNull(body['scheduledFor']);
  const publishedAt = orNull(body['publishedAt']);
  const available = moves(body['available']);
  const byline = decodeContributorBylines(body['byline']);

  return text(id) &&
    kind(body['kind']) &&
    state(body['state']) &&
    text(title) &&
    text(slug) &&
    textOrNull(summary) &&
    textOrNull(writerAccountId) &&
    text(createdAt) &&
    text(updatedAt) &&
    textOrNull(scheduledFor) &&
    textOrNull(publishedAt) &&
    whole(version) &&
    available !== null &&
    byline !== null &&
    flag(body['editable'])
    ? {
        id,
        kind: body['kind'],
        state: body['state'],
        title,
        slug,
        summary,
        writerAccountId,
        byline,
        createdAt,
        updatedAt,
        scheduledFor,
        publishedAt,
        version,
        available,
        editable: body['editable'],
      }
    : null;
}

export function decodeEditorialDesk(value: unknown): EditorialDesk | null {
  const body = record(value);
  if (!body || !Array.isArray(body['items'])) return null;

  const items: EditorialItem[] = [];
  for (const row of body['items']) {
    const decoded = decodeEditorialItemFields(row);
    if (decoded === null) return null;
    items.push(decoded);
  }

  return textOrNull(orNull(body['nextCursor']))
    ? { items, nextCursor: orNull(body['nextCursor']) as string | null }
    : null;
}

export function decodeEditorialItem(value: unknown): EditorialItemDetail | null {
  const body = record(value);
  if (!body) return null;

  const piece = decodeEditorialItemFields(body['item']);
  const reviewNote = orNull(body['reviewNote']);

  return piece && textOrNull(reviewNote) ? { item: piece, reviewNote } : null;
}
