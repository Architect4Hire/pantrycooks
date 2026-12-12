/** The words the home page writes around the server's rows (RP.1.17). Formatting only; nothing is worked out. */

export const HOME_TITLE = 'Find a recipe';

export const HOME_LEDE = 'Know what’s in your pantry, plan the week, shop once, and cook.';

/**
 * The accessible name of a row's "See all" link. The visible words are "See all", which is short and the same down
 * the page; the name adds the row's heading, so a screen reader hears which list it leads to and the name still
 * contains the visible label (WCAG 2.5.3). The heading is the server's and is not recased: "PantryCooks picks" would
 * come back wrong from any rule the page could apply to it.
 */
export function moreWords(heading: string): string {
  return `See all ${heading}`;
}
