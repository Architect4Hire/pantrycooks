import { PcStatusPillTone } from '@pantry-cooks/ui';

import { Problem } from '../../models/account.models';
import { AssistKind, ModerationDecision, ParseStatus, SubmissionStatus } from '../../models/submission.models';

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

/**
 * What each piece of AI help is called on the review step (AI-04, RP.3.6). The words a cook reads; the kinds are
 * the server's.
 */
export const ASSIST_HEADINGS: Readonly<Record<AssistKind, string>> = {
  'recipe.tags': 'Tags',
  'recipe.line-parse': 'Ingredients',
  'recipe.nutrition': 'Nutrition',
};

/** One sentence about what each piece of help is, printed above whatever came back. */
export const ASSIST_LEDES: Readonly<Record<AssistKind, string>> = {
  'recipe.tags': 'Words people browse by that might suit this recipe.',
  'recipe.line-parse': 'What the lines we were unsure of might be naming.',
  'recipe.nutrition': 'A rough idea of what a serving contains.',
};

/** What "take this" is called for each, so the button names what it does. */
export const ASSIST_ACCEPTS: Readonly<Record<AssistKind, string>> = {
  'recipe.tags': 'Add these tags',
  'recipe.line-parse': 'Use these readings',
  'recipe.nutrition': 'Keep this estimate',
};

/**
 * Why there is nothing, in words. The codes are the server's — Recipes' own for a question it did not ask, and the
 * AI service's for work it could not do — and a code the page has not been taught falls back to a plain sentence
 * rather than being shown.
 */
export const ASSIST_REASONS: Readonly<Record<string, string>> = {
  'recipes.assist.no_lines_need_reading': 'We understood every ingredient line, so there was nothing to check.',
  'recipes.assist.servings_missing': 'Say how many it serves and we can work out the nutrition.',
  'recipes.assist.no_terms_offered': 'There are no tags to choose from yet.',
  'ai.recipe-assist.recipes_unavailable': 'We could not read the recipe just then. You can ask again.',
  'ai.recipe-assist.draft_not_found': 'This recipe had moved on by the time we read it.',
  'ai.recipe-assist.nothing_to_read': 'There was nothing in the recipe to read yet.',
  'ai.recipe-line-parse.no_lines_need_reading': 'We understood every ingredient line, so there was nothing to check.',
  'ai.recipe-nutrition.servings_missing': 'Say how many it serves and we can work out the nutrition.',
  'ai.recipe-tags.terms_not_offered': 'There are no tags to choose from yet.',
  'ai.allowance.exhausted': 'You have used all the AI help in your allowance this month.',
  'ai.provider.not_configured': 'PantryCooks cannot read recipes over just now.',
};

/** The sentence for one reason, or a plain one where the page has not been taught that code. */
export function assistReason(code: string | null): string {
  if (!code) return '';
  return ASSIST_REASONS[code] ?? 'We could not read this one over. You can ask again.';
}
