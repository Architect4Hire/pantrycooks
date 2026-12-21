import { Problem } from '../../../../models/account.models';
import { AffiliateSubjectKind, DeskAffiliateLink } from '../../../../models/affiliate.models';

export const KIND_WORDS: Readonly<Record<AffiliateSubjectKind, string>> = {
  equipment: 'Equipment',
  ingredient: 'Ingredient',
};

/** Where a link shows, in a sentence, from the server's own answers about it. */
export function whereShown(link: DeskAffiliateLink): string {
  if (link.state === 'off') return 'Shown nowhere while it is off.';
  if (link.onRecipes) return `Shown on every recipe that uses ${link.subject}, and in any article that names it.`;
  return link.subjectOffered
    ? `Shown only in articles that name it: recipes show a newer link for ${link.subject}.`
    : `Shown only in articles that name it: the catalogue no longer offers ${link.subject}.`;
}

/** What to say when the links' routes refuse: a person without a desk role is told so, and the rest is the server's. */
export function affiliateRefusal(problem: Problem | null, fallback: string): string {
  if (!problem) return fallback;
  if (problem.status === 403) {
    return 'The affiliate links are the editorial desk’s, and an editor’s to change. Ask a platform administrator for the role.';
  }
  if (problem.status === 401) return 'Sign in again to work on the affiliate links.';
  return problem.title || fallback;
}
