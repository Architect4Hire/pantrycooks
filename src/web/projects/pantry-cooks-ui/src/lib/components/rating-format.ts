/**
 * A rating as a person reads it: one decimal, dropped when it is zero (4.8, 5). One rule for the stars' spoken label
 * (`pc-rating`) and the figure printed beside them (`pc-recipe-card`), so the screen and a screen reader never
 * disagree. Not part of the public API: a feature prints the server's figure through these parts.
 */
export function formatRating(value: number): string {
  return Number.isInteger(value) ? String(value) : value.toFixed(1);
}
