/** The words a hub page writes around the server's answer (RP.1.18). Formatting only; nothing is worked out. */

import { HubFacts } from '../../models/hub.models';

/** The words above the browse page, and the breadcrumb every hub carries. */
export const BROWSE_TITLE = 'Browse';

export const BROWSE_HEADING = 'Browse recipes';

export const BROWSE_LEDE = 'Every cuisine, main ingredient and occasion our editors tag recipes with.';

/** A count as it is read: the server's figure, grouped, in the one locale this library is written in. */
export function countWords(count: number): string {
  return count.toLocaleString('en-US');
}

/** One of a hub's figures, as a `dl[pcFacts]` row: a label and the server's count. */
export interface HubFactRow {
  readonly label: string;
  readonly value: string;
}

/**
 * A hub's figures in the order they are read. Every one is the server's, including a 0, which is an answer: it says
 * a hub has nothing tested, or nothing quick, rather than leaving the page to guess.
 */
export function factRows(facts: HubFacts): readonly HubFactRow[] {
  return [
    { label: 'Recipes', value: countWords(facts.recipes) },
    { label: 'Tested in our kitchen', value: countWords(facts.tested) },
    { label: `Under ${countWords(facts.quickMinutes)} min`, value: countWords(facts.quick) },
  ];
}

/** The link into the search that means the same thing, when a hub holds more than it shows. */
export function seeAllWords(count: number, name: string): string {
  return `See all ${countWords(count)} ${name} recipes`;
}

/** The same link where the hub already shows everything it has: a way to narrow, not a way to see more. */
export function narrowWords(name: string): string {
  return `Narrow ${name} recipes in search`;
}

/**
 * The words above a hub's siblings — "Other cuisines", "Other main ingredients", "Other occasions". A kind this
 * page has not been taught reads "Other categories" rather than borrowing another kind's word, because the models
 * decode a kind they have not been taught and a fourth one may arrive before these words do.
 */
export function siblingsHeading(kind: string): string {
  switch (kind) {
    case 'cuisines':
      return 'Other cuisines';
    case 'ingredients':
      return 'Other main ingredients';
    case 'occasions':
      return 'Other occasions';
    default:
      return 'Other categories';
  }
}

/**
 * A hub link's own words: the term and how many recipes it holds, read as one phrase, so a count is never a bare
 * number beside a word. The heading and the count are both the server's.
 */
export function hubLinkWords(name: string, count: number): string {
  return `${name} · ${countWords(count)} ${count === 1 ? 'recipe' : 'recipes'}`;
}

/** The heading over a hub's landing copy: the page's own words around the server's heading, never a recasing of it. */
export function aboutWords(heading: string): string {
  return `About ${heading}`;
}

/** The heading over a hub's grid: the server's count and what it counts, as the search page says its total. */
export function gridWords(name: string, count: number): string {
  if (count === 0) return `No ${name} recipes yet`;
  return `${countWords(count)} ${name} ${count === 1 ? 'recipe' : 'recipes'}`;
}

/** What the grid's foot says, politely announced: how many cards are on screen out of the server's total. */
export function shownWords(shown: number, total: number): string {
  if (total === 0) return '';
  return `Showing ${countWords(shown)} of ${countWords(total)}`;
}
