/**
 * The moderation queue as Community answers it (`/api/v1/admin/moderation`, RP.3.2, AD-02). Decoded at the boundary:
 * nothing here is trusted because a response said so.
 *
 * Every word and figure is the server's — the state an item is in, how many are waiting, what was decided and why.
 * The page draws them and works nothing out (`.claude/rules/frontend.md`, "Data and errors").
 */

import { MadeItPicture, decodeMadeItPictures } from './made-it.models';

/**
 * What kind of thing an item is about. A recipe submission is Recipes', queued by event; a review (RP.3.7) and a
 * check-in (RP.3.8) are Community's own. `photo` and `report` have no producer yet (PC-337).
 */
export type ModerationKind = 'recipe-submission' | 'review' | 'made-it' | 'photo' | 'report';

/** What a moderator may decide. Each is a person's: AI scoring orders the queue and decides nothing. */
export type ModerationDecision = 'approved' | 'rejected' | 'changes-requested';

/** Where an item is: waiting, or the decision in force on it. */
export type ModerationState = 'pending' | ModerationDecision;

/** What the queue may be asked for: one state, or every state at once. */
export type ModerationStateFilter = ModerationState | 'all';

export const MODERATION_KINDS: readonly ModerationKind[] = [
  'recipe-submission',
  'review',
  'made-it',
  'photo',
  'report',
];

const KINDS: readonly string[] = MODERATION_KINDS;
const STATES: readonly string[] = ['pending', 'approved', 'rejected', 'changes-requested'];
const DECISIONS: readonly string[] = ['approved', 'rejected', 'changes-requested'];

/** One decision ever taken on an item, oldest first. */
export interface ModerationDecisionEntry {
  readonly decision: ModerationDecision;
  /** The moderator's words, or null. Required of a refusal and of a request for changes. */
  readonly reason: string | null;
  /** The moderator's account, or null once it has been deleted. */
  readonly decidedByAccountId: string | null;
  readonly decidedAt: string;
}

/** One row of the queue. The subject's content is its own service's; this is what the row shows. */
export interface ModerationItem {
  readonly id: string;
  readonly kind: ModerationKind;
  readonly subjectService: string;
  readonly subjectId: string;
  readonly subjectVersion: number;
  /** Its title as the author wrote it. */
  readonly title: string;
  readonly authorAccountId: string | null;
  readonly submittedAt: string;
  readonly queuedAt: string;
  readonly state: ModerationState;
  readonly decision: ModerationDecision | null;
  readonly reason: string | null;
  readonly decidedByAccountId: string | null;
  readonly decidedAt: string | null;
  /** What the next decision must name. */
  readonly version: number;
}

/**
 * The whole of a review's words, for an item that is one of Community's own (CM-03, RP.3.7). A moderator passing
 * words nobody could read would be a rubber stamp.
 */
export interface ModerationReview {
  readonly stars: number;
  readonly body: string;
  readonly bodyState: string;
  readonly recipeId: string;
  readonly recipeTitle: string | null;
  readonly recipeSlug: string | null;
}

/**
 * The whole of a check-in's note and every photograph of the reading being judged (CM-04, RP.3.8). "Photos go through
 * moderation" means nothing unless the moderator sees them, so the pictures are here and the page draws them.
 */
export interface ModerationMadeIt {
  readonly note: string | null;
  readonly contentState: string;
  readonly madeOn: string;
  readonly recipeId: string;
  readonly recipeTitle: string | null;
  readonly recipeSlug: string | null;
  readonly photos: readonly MadeItPicture[];
}

/** One item with every decision ever taken on it, and the subject Community owns, where it owns one. */
export interface ModerationItemDetail {
  readonly item: ModerationItem;
  readonly decisions: readonly ModerationDecisionEntry[];
  /** A review's own words, for an item of kind `review`; null for anything else. */
  readonly review: ModerationReview | null;
  /** A check-in's note and photographs, for an item of kind `made-it`; null for anything else. */
  readonly madeIt: ModerationMadeIt | null;
}

/** A page of the queue, oldest first; `nextCursor` is null on the last. */
export interface ModerationQueue {
  readonly items: readonly ModerationItem[];
  readonly nextCursor: string | null;
  /** How many are waiting altogether, whatever this page shows. The server's count, never the page's. */
  readonly waitingCount: number;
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

const kind = (value: unknown): value is ModerationKind => text(value) && KINDS.includes(value);
const state = (value: unknown): value is ModerationState => text(value) && STATES.includes(value);
const decision = (value: unknown): value is ModerationDecision => text(value) && DECISIONS.includes(value);
const decisionOrNull = (value: unknown): value is ModerationDecision | null => value === null || decision(value);

/** A list whose every item decodes, or null. */
function list<T>(value: unknown, decode: (item: unknown) => T | null): T[] | null {
  if (!Array.isArray(value)) return null;
  const items: T[] = [];
  for (const item of value) {
    const decoded = decode(item);
    if (decoded === null) return null;
    items.push(decoded);
  }
  return items;
}

function item(value: unknown): ModerationItem | null {
  const body = record(value);
  if (!body) return null;

  const { id, subjectService, subjectId, subjectVersion, title, submittedAt, queuedAt, version } = body;
  const authorAccountId = orNull(body['authorAccountId']);
  const reason = orNull(body['reason']);
  const decidedByAccountId = orNull(body['decidedByAccountId']);
  const decidedAt = orNull(body['decidedAt']);

  return text(id) &&
    kind(body['kind']) &&
    text(subjectService) &&
    text(subjectId) &&
    whole(subjectVersion) &&
    text(title) &&
    textOrNull(authorAccountId) &&
    text(submittedAt) &&
    text(queuedAt) &&
    state(body['state']) &&
    decisionOrNull(orNull(body['decision'])) &&
    textOrNull(reason) &&
    textOrNull(decidedByAccountId) &&
    textOrNull(decidedAt) &&
    whole(version)
    ? {
        id,
        kind: body['kind'],
        subjectService,
        subjectId,
        subjectVersion,
        title,
        authorAccountId,
        submittedAt,
        queuedAt,
        state: body['state'],
        decision: orNull(body['decision']) as ModerationDecision | null,
        reason,
        decidedByAccountId,
        decidedAt,
        version,
      }
    : null;
}

function entry(value: unknown): ModerationDecisionEntry | null {
  const body = record(value);
  if (!body) return null;

  const reason = orNull(body['reason']);
  const decidedByAccountId = orNull(body['decidedByAccountId']);

  return decision(body['decision']) && textOrNull(reason) && textOrNull(decidedByAccountId) && text(body['decidedAt'])
    ? { decision: body['decision'], reason, decidedByAccountId, decidedAt: body['decidedAt'] }
    : null;
}

export function decodeModerationQueue(value: unknown): ModerationQueue | null {
  const body = record(value);
  const items = list(body?.['items'], item);
  return body && items && textOrNull(orNull(body['nextCursor'])) && whole(body['waitingCount'])
    ? { items, nextCursor: orNull(body['nextCursor']) as string | null, waitingCount: body['waitingCount'] }
    : null;
}

function review(value: unknown): ModerationReview | null {
  const body = record(value);
  if (!body) return null;

  const recipeTitle = orNull(body['recipeTitle']);
  const recipeSlug = orNull(body['recipeSlug']);

  return whole(body['stars']) &&
    text(body['body']) &&
    text(body['bodyState']) &&
    text(body['recipeId']) &&
    textOrNull(recipeTitle) &&
    textOrNull(recipeSlug)
    ? {
        stars: body['stars'],
        body: body['body'],
        bodyState: body['bodyState'],
        recipeId: body['recipeId'],
        recipeTitle,
        recipeSlug,
      }
    : null;
}

function madeIt(value: unknown): ModerationMadeIt | null {
  const body = record(value);
  if (!body) return null;

  const note = orNull(body['note']);
  const recipeTitle = orNull(body['recipeTitle']);
  const recipeSlug = orNull(body['recipeSlug']);
  const photos = decodeMadeItPictures(body['photos']);

  return textOrNull(note) &&
    text(body['contentState']) &&
    text(body['madeOn']) &&
    text(body['recipeId']) &&
    textOrNull(recipeTitle) &&
    textOrNull(recipeSlug) &&
    photos !== null
    ? {
        note,
        contentState: body['contentState'],
        madeOn: body['madeOn'],
        recipeId: body['recipeId'],
        recipeTitle,
        recipeSlug,
        photos,
      }
    : null;
}

export function decodeModerationItem(value: unknown): ModerationItemDetail | null {
  const body = record(value);
  if (!body) return null;
  const decoded = item(body['item']);
  const decisions = list(body['decisions'], entry);
  if (!decoded || !decisions) return null;

  // Absent is null, and present-but-unreadable is a refusal: a subject a moderator cannot read is not one they may
  // decide about from a half-decoded answer.
  const held = orNull(body['review']);
  const made = orNull(body['madeIt']);
  const theReview = held === null ? null : review(held);
  const theMadeIt = made === null ? null : madeIt(made);
  if ((held !== null && theReview === null) || (made !== null && theMadeIt === null)) return null;

  return { item: decoded, decisions, review: theReview, madeIt: theMadeIt };
}
