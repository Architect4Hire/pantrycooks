/**
 * Who wrote the thing on screen, where they have a public profile (CM-08, RP.3.9): the byline a review, a check-in
 * and anything else of an account's carries.
 *
 * Its own module, because a review and a check-in carry one and a profile *is* one: putting it in either would make
 * the two import each other.
 */

/**
 * Who wrote it.
 *
 * Null wherever there is no published profile — an account that never made one, one waiting for a moderator, one
 * refused, one deleted — which is what every review and every check-in answered before profiles existed (PC-329). A
 * name is shown because its owner chose to show one, never because Community holds an account id.
 *
 * **No picture.** The avatar beside a byline draws initials; carrying every byline's renditions would put three
 * formats of several widths on the page once per row, for a 36-pixel circle. The picture is on the profile page.
 */
export interface ProfileByline {
  readonly handle: string;
  readonly displayName: string;
}

export function decodeProfileByline(value: unknown): ProfileByline | null {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) return null;

  const r = value as Record<string, unknown>;
  if (typeof r['handle'] !== 'string' || typeof r['displayName'] !== 'string') return null;

  return { handle: r['handle'], displayName: r['displayName'] };
}
