import { ContributorOrigin } from '../../models/contributor.models';

/** Where a contributor's page is read: the address, and the path a byline links to. */
export function contributorPath(slug: string): string {
  return `/contributors/${slug}`;
}

/**
 * What a reader is told under the name, from the server's own word for where this contributor comes from. The words
 * are the page's; which of them to say is Editorial's (ED-09, RP.4.3).
 */
export const ORIGIN_WORDS: Readonly<Record<ContributorOrigin, string>> = {
  staff: 'Writes for PantryCooks',
  pantrypress: 'Publishes on PantryPress',
  guest: 'Guest contributor',
};

/** What a contributor's own site link says, where they have one. */
export const ORIGIN_SITE_WORDS: Readonly<Record<ContributorOrigin, string>> = {
  staff: 'Their own site',
  pantrypress: 'Their PantryPress site',
  guest: 'Their own site',
};

/** When this page first went live, in words, or nothing when the server named no instant. */
export function sinceWords(publishedAt: string | null): string {
  if (!publishedAt) return '';

  const when = new Date(publishedAt);
  if (Number.isNaN(when.getTime())) return '';

  const month = when.toLocaleDateString('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' });
  return `On PantryCooks since ${month}`;
}
