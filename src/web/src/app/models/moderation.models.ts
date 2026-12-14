/**
 * The moderation queue as Community answers it (`/api/v1/admin/moderation`, RP.3.2, AD-02). Decoded at the boundary:
 * nothing here is trusted because a response said so.
 *
 * Every word and figure is the server's — the state an item is in, how many are waiting, what was decided and why.
 * The page draws them and works nothing out (`.claude/rules/frontend.md`, "Data and errors").
 */

/** What kind of thing an item is about. Only a recipe submission has a producer today (PC-255). */
export type ModerationKind = 'recipe-submission' | 'review' | 'photo' | 'report';

/** What a moderator may decide. Each is a person's: AI scoring orders the queue and decides nothing. */
export type ModerationDecision = 'approved' | 'rejected' | 'changes-requested';

/** Where an item is: waiting, or the decision in force on it. */
export type ModerationState = 'pending' | ModerationDecision;

/** What the queue may be asked for: one state, or every state at once. */
export type ModerationStateFilter = ModerationState | 'all';

export const MODERATION_KINDS: readonly ModerationKind[] = ['recipe-submission', 'review', 'photo', 'report'];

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

/** One item with every decision ever taken on it. */
export interface ModerationItemDetail {
  readonly item: ModerationItem;
  readonly decisions: readonly ModerationDecisionEntry[];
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

export function decodeModerationItem(value: unknown): ModerationItemDetail | null {
  const body = record(value);
  if (!body) return null;
  const decoded = item(body['item']);
  const decisions = list(body['decisions'], entry);
  return decoded && decisions ? { item: decoded, decisions } : null;
}
