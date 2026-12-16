import { PcStatusPillTone, PcTone } from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import { ModerationDecision, ModerationKind, ModerationState } from '../../../models/moderation.models';

/** The queue's words for the server's kinds, states and decisions. The values themselves are the server's. */
export const KIND_WORDS: Readonly<Record<ModerationKind, string>> = {
  'recipe-submission': 'Recipe',
  review: 'Review',
  'made-it': 'Made it',
  photo: 'Photo',
  report: 'Report',
};

export const STATE_WORDS: Readonly<Record<ModerationState, string>> = {
  pending: 'Waiting',
  approved: 'Approved',
  rejected: 'Refused',
  'changes-requested': 'Changes asked for',
};

/** What a moderator's button says, and what it does in a sentence. */
export const DECISION_WORDS: Readonly<Record<ModerationDecision, string>> = {
  approved: 'Approve',
  rejected: 'Refuse',
  'changes-requested': 'Ask for changes',
};

export const DECISION_SENTENCES: Readonly<Record<ModerationDecision, string>> = {
  approved: 'It becomes public once the service that owns it has published it.',
  rejected: 'It stays out of the public, and its author is shown your reason.',
  'changes-requested': 'It goes back to its author with your words, to change and send again.',
};

export function stateTone(state: ModerationState): PcStatusPillTone {
  if (state === 'pending') return 'progress';
  if (state === 'approved') return 'success';
  return state === 'rejected' ? 'error' : 'warning';
}

export function kindTone(kind: ModerationKind): PcTone {
  if (kind === 'recipe-submission') return 'basil';
  if (kind === 'report') return 'tomato';
  return kind === 'made-it' ? 'amber' : 'neutral';
}

/** Whether a decision is refused without the moderator's words (PC-258). The server refuses it either way. */
export function needsReason(decision: ModerationDecision): boolean {
  return decision !== 'approved';
}

/**
 * What to say when the queue's routes refuse: a person without the `Moderator` role is told so in words, and
 * everything else is the server's own sentence.
 */
export function moderationRefusal(problem: Problem | null, fallback: string): string {
  if (!problem) return fallback;
  if (problem.status === 403) {
    return 'This page is for moderators. Ask a platform administrator for the Moderator role.';
  }
  if (problem.status === 401) return 'Sign in again to moderate.';
  return problem.title || fallback;
}
