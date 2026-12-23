import { hubPath } from '../../../../models/hub.models';

/** The words for each kind of term. A kind this browser has not been taught is shown by Catalog's own key for it. */
const FACET_WORDS: Readonly<Record<string, string>> = {
  cuisine: 'Cuisine',
  course: 'Course',
  'meal-type': 'Meal type',
  occasion: 'Occasion',
  season: 'Season',
  'main-ingredient': 'Main ingredient',
  technique: 'Technique',
  equipment: 'Equipment',
};

/** The first part of a hub's address, for the three kinds of term that have one (RP.1.18, PC-209). */
const HUB_KINDS: Readonly<Record<string, string>> = {
  cuisine: 'cuisines',
  'main-ingredient': 'ingredients',
  occasion: 'occasions',
};

export function facetWords(facet: string): string {
  return FACET_WORDS[facet] ?? facet;
}

/** The public page of a term, `/cuisines/italian`, or null for a kind that has none. */
export function hubAddress(facet: string, key: string): string | null {
  const kind = HUB_KINDS[facet];
  return kind ? hubPath(kind, key) : null;
}
