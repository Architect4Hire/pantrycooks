/**
 * Who wrote the thing on screen: the byline a review, a check-in, a piece of editorial content and anything else of
 * somebody's carries.
 *
 * Its own module, because a review and a check-in carry one and a profile *is* one: putting it in either would make
 * the two import each other. The same is true of a contributor's byline (ED-09, RP.4.3) — a piece of editorial
 * content carries one and a contributor's page *is* one.
 *
 * The two are different things on purpose. A `ProfileByline` is a **cook** (CM-08, RP.3.9), read from the public
 * profile they chose to publish; a `ContributorByline` is somebody the **editorial desk** credits, which may be a
 * PantryPress creator with no PantryCooks account at all. Neither is read from the other.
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

/**
 * Who the editorial desk credits for a piece (ED-09, RP.4.3): one name under its title.
 *
 * **`linked` is the whole of the restriction on the page's side** — a byline links to a profile only when it is
 * public, so a contributor whose page is a draft, in review, approved or archived shows their name and no link. The
 * server says which; no page reads a state to decide (`.claude/rules/frontend.md`).
 *
 * **And no picture**, for `ProfileByline`'s reason: `pc-avatar` draws initials, and a list of pieces does not carry
 * a rendition per name for a 36-pixel circle (PC-348's rule).
 */
export interface ContributorByline {
  /** The contributor's own page, as the desk names it. What the desk's byline picker selects. */
  readonly id: string;
  /** The address their page is read at, whether or not it is public. */
  readonly slug: string;
  /** The name as the desk wrote it. Untrusted text. */
  readonly name: string;
  readonly linked: boolean;
}

export function decodeContributorByline(value: unknown): ContributorByline | null {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) return null;

  const r = value as Record<string, unknown>;
  if (typeof r['id'] !== 'string' || typeof r['slug'] !== 'string') return null;
  if (typeof r['name'] !== 'string' || typeof r['linked'] !== 'boolean') return null;

  return { id: r['id'], slug: r['slug'], name: r['name'], linked: r['linked'] };
}

/**
 * A whole byline, in the order the server gave it. An answer with no `byline` at all reads as nobody credited, so an
 * older response is not refused.
 */
export function decodeContributorBylines(value: unknown): ContributorByline[] | null {
  if (value === null || value === undefined) return [];
  if (!Array.isArray(value)) return null;

  const names: ContributorByline[] = [];
  for (const row of value) {
    const decoded = decodeContributorByline(row);
    if (decoded === null) return null;
    names.push(decoded);
  }

  return names;
}
