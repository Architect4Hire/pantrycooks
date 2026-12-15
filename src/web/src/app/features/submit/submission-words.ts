import { PcStatusPillTone } from '@pantry-cooks/ui';

import { Problem } from '../../models/account.models';
import { ModerationDecision, ParseStatus, SubmissionStatus } from '../../models/submission.models';

/**
 * The words the submission pages use for the server's states, decisions and parse readings. The values themselves
 * are the server's; these are what a cook reads.
 */
export const STATUS_WORDS: Readonly<Record<SubmissionStatus, string>> = {
  draft: 'Draft',
  submitted: 'In review',
  'in-review': 'With a moderator',
  published: 'Published',
  hidden: 'Not published',
  retired: 'Withdrawn',
};

/** One sentence about where the recipe stands, which is what the page says instead of explaining the states. */
export const STATUS_SENTENCES: Readonly<Record<SubmissionStatus, string>> = {
  draft: 'Yours to write. Nobody else can see it.',
  submitted: 'Sent for review. A moderator reads every recipe before it is published.',
  'in-review': 'A moderator is reading it now.',
  published: 'Live on PantryCooks, where anyone can cook it.',
  hidden: 'Not published. Read what the moderators asked for below.',
  retired: 'Withdrawn from PantryCooks.',
};

export function statusTone(status: SubmissionStatus): PcStatusPillTone {
  if (status === 'published') return 'success';
  if (status === 'draft') return 'neutral';
  if (status === 'hidden' || status === 'retired') return 'error';
  return 'progress';
}

/** What a decision is called where its author reads it. */
export const DECISION_WORDS: Readonly<Record<ModerationDecision, string>> = {
  approved: 'Approved',
  rejected: 'Not published',
  'changes-requested': 'Changes asked for',
};

/**
 * What the ingredients step says beside a line about the parse. A cook is told whether PantryCooks understood the
 * line, never a confidence figure: the number is the server's own reason for asking a person, not a score to show.
 */
export const PARSE_WORDS: Readonly<Record<ParseStatus, string>> = {
  unparsed: 'Not read yet',
  'needs-review': 'We will check this one',
  parsed: 'Understood',
  confirmed: 'Checked by a person',
};

export function parseTone(status: ParseStatus): PcStatusPillTone {
  if (status === 'parsed' || status === 'confirmed') return 'success';
  return status === 'needs-review' ? 'warning' : 'neutral';
}

/**
 * What a refusal says, in the server's own words where it gave any. A problem the page cannot explain falls back to
 * <paramref name="fallback"/> rather than showing a code.
 */
export function submissionRefusal(problem: Problem | null, fallback: string): string {
  if (!problem) return '';
  const title = problem.title.trim();
  return title === '' ? fallback : title;
}

/**
 * Whether what stands in the way of sending is something the cook can fix here. An allowance that is spent and a
 * recipe that has moved on are not: those are said and left alone.
 */
export function canFixHere(problem: Problem | null): boolean {
  return problem !== null && problem.retry !== 'none' && !problem.code.endsWith('.exhausted');
}
