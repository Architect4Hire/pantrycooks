import { SearchPage, SearchSort } from '../../models/search.models';

/** The orders a search page offers, in the words its select shows (RP.1.13). Most made waits for RP.3.8. */
export const SORT_OPTIONS: readonly { readonly value: SearchSort; readonly label: string }[] = [
  { value: 'relevance', label: 'Best match' },
  { value: 'quickest', label: 'Quickest' },
  { value: 'newest', label: 'Newest' },
  { value: 'top-rated', label: 'Top rated' },
];

const COUNT = new Intl.NumberFormat('en-US');

/** "1 recipe", "248 recipes", "About 25,000 recipes": the server's figure in words, nothing worked out. */
export function totalWords(page: SearchPage): string {
  if (page.total === 0) return 'No recipes';
  const count = COUNT.format(page.total);
  const noun = page.total === 1 ? 'recipe' : 'recipes';
  return page.totalIsEstimate ? `About ${count} ${noun}` : `${count} ${noun}`;
}

/** What the pager says, politely announced: how many cards are on screen out of the server's total. */
export function shownWords(shown: number, page: SearchPage): string {
  if (page.total === 0) return '';
  const total = COUNT.format(page.total);
  return page.totalIsEstimate
    ? `Showing ${COUNT.format(shown)} of about ${total}`
    : `Showing ${COUNT.format(shown)} of ${total}`;
}

/** The most ingredients a search reads, included and left out together: the server's own bound (RP.1.15). */
export const MAX_INGREDIENTS = 10;

/** What the folded filters panel says is on: "1 on", "3 on", or nothing. */
export function activeWords(count: number): string {
  return count === 0 ? '' : `${count} on`;
}

/**
 * A facet value's count, as the panel shows it (RP.1.16): the server's figure, grouped for reading. Nothing is worked
 * out here — 0 is shown as readily as 1,204, because 0 is an answer and not a gap.
 */
export function countWords(count: number): string {
  return COUNT.format(count);
}

/** The noun read beside a facet count, so "182" is spoken as "182 recipes". */
export const COUNT_LABEL: readonly [string, string] = ['recipe', 'recipes'];

/**
 * The first option of a facet answered by a select: what "narrow by nothing" reads as, in that facet's own words.
 * A facet with no entry here reads "Any".
 */
export const ANY_LABELS: Readonly<Record<string, string>> = {
  time: 'Any time',
  rating: 'Any rating',
  cuisine: 'Any cuisine',
  course: 'Any course',
  equipment: 'Any equipment',
  difficulty: 'Any level',
};
