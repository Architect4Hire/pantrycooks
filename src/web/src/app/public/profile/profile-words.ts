/**
 * The words a profile page puts round the server's figures (CM-08, RP.3.9). Every number here is Community's; these
 * only make it a sentence (`.claude/rules/frontend.md`, "Data and errors").
 */

const count = (value: number) => new Intl.NumberFormat('en-US').format(value);

/** Where a cook's page is read: `/profiles/sam-cooks`, the one address a byline links to. */
export function profilePath(handle: string): string {
  return `/profiles/${handle}`;
}

/** The lede under a cook's name: when they started sharing here. */
export function sinceWords(publishedAt: string): string {
  const at = new Date(publishedAt);
  if (Number.isNaN(at.getTime())) return '';

  const month = new Intl.DateTimeFormat('en-US', { timeZone: 'UTC', year: 'numeric', month: 'long' }).format(at);
  return `Sharing recipes on PantryCooks since ${month}`;
}

/** How many recipes this cook has published, as the figures strip reads it. */
export function recipeCountWords(value: number): string {
  return value === 1 ? '1 recipe' : `${count(value)} recipes`;
}

/** How many reviews of theirs the public reads. */
export function reviewCountWords(value: number): string {
  return value === 1 ? '1 review' : `${count(value)} reviews`;
}

/** How many of their check-ins the galleries show. */
export function madeItCountWords(value: number): string {
  return value === 1 ? '1 check-in' : `${count(value)} check-ins`;
}

/** A section's heading, with the server's count in it: "Recipes (4)". */
export function sectionHeading(name: string, value: number): string {
  return value > 0 ? `${name} (${count(value)})` : name;
}

/** What a cook's rating of a recipe says, in a review's row. */
export function starsWords(stars: number): string {
  return `${stars} out of 5`;
}

/** The date a review or a check-in became public, written the same way in both renders. */
export function onWords(at: string): string {
  const instant = new Date(at);
  if (Number.isNaN(instant.getTime())) return '';

  return new Intl.DateTimeFormat('en-US', {
    timeZone: 'UTC',
    year: 'numeric',
    month: 'long',
    day: 'numeric',
  }).format(instant);
}
