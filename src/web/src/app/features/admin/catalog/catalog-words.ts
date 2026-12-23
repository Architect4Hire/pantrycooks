import { PcStatusPillTone } from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import {
  AllergenSource,
  AllergenStatus,
  DietStatus,
  IngredientStatus,
  TaxonomyTermState,
} from '../../../models/catalog.models';

/** The catalogue pages' words for the server's states. The states themselves are the server's. */
export function statusLabel(status: IngredientStatus): string {
  return status === 'active' ? 'Active' : status === 'retired' ? 'Retired' : 'Merged';
}

export function statusTone(status: IngredientStatus): PcStatusPillTone {
  return status === 'active' ? 'success' : status === 'retired' ? 'stale' : 'neutral';
}

/** The same for a managed taxonomy term's states (AD-04, RP.4.5). */
export function termStateLabel(state: TaxonomyTermState): string {
  return state === 'active' ? 'Active' : state === 'retired' ? 'Retired' : 'Merged';
}

export function termStateTone(state: TaxonomyTermState): PcStatusPillTone {
  return state === 'active' ? 'success' : state === 'retired' ? 'stale' : 'neutral';
}

export const ALLERGEN_STATUS_WORDS: Readonly<Record<AllergenStatus | 'not-confirmed', string>> = {
  'not-confirmed': 'Not confirmed',
  contains: 'Contains',
  'does-not-contain': 'Does not contain',
};

export const DIET_STATUS_WORDS: Readonly<Record<DietStatus | 'not-confirmed', string>> = {
  'not-confirmed': 'Not confirmed',
  suitable: 'Suits it',
  'not-suitable': 'Does not suit it',
};

export const ALLERGEN_SOURCE_WORDS: Readonly<Record<AllergenSource, string>> = {
  'regulatory-list': 'The law names it (FD&C Act §201(qq))',
  'editor-review': 'An editor reviewed it',
};

/**
 * What to say when the catalogue's editors' routes refuse: a person without the `Editor` role is told so in words,
 * and everything else is the server's own sentence.
 */
export function catalogRefusal(problem: Problem | null, fallback: string): string {
  if (!problem) return fallback;
  if (problem.status === 403) {
    return 'This page is for catalogue editors. Ask a platform administrator for the Editor role.';
  }
  if (problem.status === 401) return 'Sign in again to edit the catalogue.';
  return problem.title || fallback;
}
