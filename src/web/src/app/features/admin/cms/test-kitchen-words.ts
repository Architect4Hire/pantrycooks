import { PcStatusPillTone } from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import { RecipeTestState } from '../../../models/recipe-test.models';

/** The desk's words for the server's two answers. The values themselves are the server's. */
export const TEST_STATE_WORDS: Readonly<Record<RecipeTestState, string>> = {
  tested: 'Tested',
  withdrawn: 'Withdrawn',
};

export function testStateTone(state: RecipeTestState): PcStatusPillTone {
  // Withdrawn is not a problem: the kitchen changed its mind, which is a record of something past rather than
  // something wrong.
  return state === 'tested' ? 'success' : 'stale';
}

/**
 * What to say when the test kitchen's routes refuse. Every refusal that is not one of these is the server's own
 * sentence, which is written for the person reading it.
 */
export function testRefusal(problem: Problem | null): string {
  if (!problem) return '';
  if (problem.status === 403) {
    return 'Recording a verdict is the test kitchen’s. Ask a platform administrator for the Test kitchen role.';
  }
  if (problem.status === 401) return 'Sign in again to use the desk.';
  return problem.title || 'That could not be done.';
}
