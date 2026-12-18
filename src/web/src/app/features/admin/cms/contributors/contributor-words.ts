import { PcTone } from '@pantry-cooks/ui';

import { ContributorOrigin } from '../../../../models/contributor.models';

/** The desk's words for the server's origins. The values themselves are the server's. */
export const ORIGIN_WORDS: Readonly<Record<ContributorOrigin, string>> = {
  staff: 'PantryCooks staff',
  pantrypress: 'PantryPress creator',
  guest: 'Guest',
};

/** What choosing each origin means, said beside it, so nobody has to guess which one a person is. */
export const ORIGIN_HINTS: Readonly<Record<ContributorOrigin, string>> = {
  staff: 'Somebody who writes, edits, cooks or publishes for PantryCooks.',
  pantrypress:
    'A creator who publishes on PantryPress. They have no PantryCooks account, and their own site is linked.',
  guest: 'A guest cook, a freelance writer or a photographer, writing for us once or now and then.',
};

export function originTone(origin: ContributorOrigin): PcTone {
  // Never orange: Cooks orange is the commerce accent and nothing else (`.claude/rules/design-system.md`).
  if (origin === 'staff') return 'basil';
  return origin === 'pantrypress' ? 'amber' : 'neutral';
}
