import { Problem } from '../../models/account.models';
import { HOUSEHOLD_LIMITS, HouseholdRole, HouseholdSummary } from '../../models/household.models';

export const ROLE_WORDS: Readonly<Record<HouseholdRole, string>> = { owner: 'Owner', member: 'Member' };

/** How many people are in it, in words. */
export function peopleWords(household: Pick<HouseholdSummary, 'kind' | 'memberCount'>): string {
  return household.memberCount === 1 ? 'Just you' : `${household.memberCount} people`;
}

/** What the household's name field starts as for a member: the account's own name, cut to what the server keeps. */
export function suggestedName(displayName: string): string {
  return displayName.trim().slice(0, HOUSEHOLD_LIMITS.memberName).trim();
}

/** The refusal to say under one field, or ''. */
export function fieldProblem(problem: Problem | null, field: string): string {
  return problem?.fieldErrors[field]?.[0] ?? '';
}

/** A refusal that is about no field on the screen, so it is said above the form. */
export function wholeProblem(problem: Problem | null): string {
  return problem && Object.keys(problem.fieldErrors).length === 0 ? problem.title : '';
}
