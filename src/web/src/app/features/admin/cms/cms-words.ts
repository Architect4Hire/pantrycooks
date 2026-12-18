import { PcStatusPillTone, PcTone } from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import { EditorialKind, EditorialState, EditorialVerb } from '../../../models/editorial.models';

/** The desk's words for the server's kinds, states and moves. The values themselves are the server's. */
export const KIND_WORDS: Readonly<Record<EditorialKind, string>> = {
  article: 'Article',
  menu: 'Menu',
  hub: 'Hub',
  newsletter: 'Newsletter',
  contributor: 'Contributor',
};

export const STATE_WORDS: Readonly<Record<EditorialState, string>> = {
  draft: 'Draft',
  'in-review': 'With an editor',
  approved: 'Approved',
  scheduled: 'Scheduled',
  published: 'Published',
  archived: 'Archived',
};

/** What each move's button says, and what it does in a sentence. */
export const VERB_WORDS: Readonly<Record<EditorialVerb, string>> = {
  submit: 'Send for review',
  approve: 'Approve',
  'request-changes': 'Ask for changes',
  schedule: 'Schedule',
  unschedule: 'Take off the schedule',
  publish: 'Publish now',
  archive: 'Archive',
};

export const VERB_SENTENCES: Readonly<Record<EditorialVerb, string>> = {
  submit: 'It goes to an editor, and its fields are fixed until somebody sends it back.',
  approve: 'It may then be scheduled or published by a publisher.',
  'request-changes': 'It goes back to its writer as a draft, with your words, to change and send again.',
  schedule: 'It goes live by itself at the time you name, published by Editorial’s worker.',
  unschedule: 'It goes back to approved, and nothing goes live until somebody says so.',
  publish: 'It becomes public now.',
  archive: 'It leaves the public and is kept. Nothing comes back out of the archive.',
};

export function stateTone(state: EditorialState): PcStatusPillTone {
  if (state === 'draft') return 'neutral';
  // Scheduled is on its way, not a problem: `warning` would read as something wrong with a piece that is simply
  // waiting for its instant.
  if (state === 'in-review' || state === 'scheduled') return 'progress';
  if (state === 'published') return 'success';
  return state === 'archived' ? 'stale' : 'neutral';
}

export function kindTone(kind: EditorialKind): PcTone {
  // Never orange: Cooks orange is the commerce accent and nothing else (`.claude/rules/design-system.md`).
  if (kind === 'article') return 'basil';
  if (kind === 'menu') return 'amber';
  return kind === 'hub' ? 'tomato' : 'neutral';
}

/**
 * What to say when the desk's routes refuse: a person without one of the four editorial roles is told so in words,
 * and everything else is the server's own sentence.
 */
export function deskRefusal(problem: Problem | null, fallback: string): string {
  if (!problem) return fallback;
  if (problem.status === 403) {
    return 'This page is for the editorial desk. Ask a platform administrator for the Writer, Editor, Test kitchen or Publisher role.';
  }
  if (problem.status === 401) return 'Sign in again to use the desk.';
  return problem.title || fallback;
}
