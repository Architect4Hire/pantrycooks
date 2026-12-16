/**
 * A recipe's ratings and reviews as Community answers them (`GET /api/v1/reviews`, `GET`/`PUT
 * /api/v1/me/reviews/{recipeId}`, CM-03, RP.3.7). Decoded at the boundary.
 *
 * Every figure is the server's: the average is worked out once, in Community, and this page formats it and works out
 * nothing (`.claude/rules/frontend.md`, "Data and errors").
 */

import { ProfileByline, decodeProfileByline } from './byline.models';

/** Where a review's words are. The stars count from the moment they are written; only the words wait for a person. */
export type ReviewBodyState = 'none' | 'pending' | 'published' | 'rejected' | 'changes-requested';

const BODY_STATES: readonly string[] = ['none', 'pending', 'published', 'rejected', 'changes-requested'];

/** A recipe's rating figures. */
export interface RecipeRating {
  /** The average, or null for a recipe nobody has rated — never 0, because nobody rated it nought. */
  readonly average: number | null;
  readonly ratingCount: number;
  /** How many of those ratings carry words a moderator has published. */
  readonly reviewCount: number;
}

/**
 * One published review.
 *
 * `author` is its writer's public profile, and it is null wherever there is none (CM-08, RP.3.9): a name is shown
 * because its owner chose to show one, never because Community holds an account id.
 */
export interface Review {
  readonly id: string;
  readonly stars: number;
  readonly body: string;
  readonly publishedAt: string;
  readonly author: ProfileByline | null;
}

/** A recipe's figures and a page of its published reviews. */
export interface RecipeReviews {
  readonly recipeId: string;
  readonly rating: RecipeRating;
  readonly reviews: readonly Review[];
  readonly nextCursor: string | null;
}

/** The signed-in account's own rating of one recipe, and why its words are where they are. */
export interface MyReview {
  readonly recipeId: string;
  /** One to five, or null when this account has not rated the recipe. */
  readonly stars: number | null;
  readonly body: string | null;
  readonly bodyState: ReviewBodyState;
  /** The moderator's own words, for a refusal or a request for changes. */
  readonly reason: string | null;
  /** The words the public reads now, which may be an earlier reading of them. */
  readonly publishedBody: string | null;
  readonly updatedAt: string | null;
  readonly rating: RecipeRating;
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
const whole = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);
const orNull = (value: unknown): unknown => (value === undefined ? null : value);

const stars = (value: unknown): value is number => whole(value) && value >= 1 && value <= 5;

export function decodeRecipeRating(value: unknown): RecipeRating | null {
  const r = record(value);
  if (!r) return null;

  const average = orNull(r['average']);
  if (average !== null && !(typeof average === 'number' && average >= 1 && average <= 5)) return null;
  if (!whole(r['ratingCount']) || r['ratingCount'] < 0) return null;
  if (!whole(r['reviewCount']) || r['reviewCount'] < 0) return null;

  return { average: average as number | null, ratingCount: r['ratingCount'], reviewCount: r['reviewCount'] };
}

function decodeReview(value: unknown): Review | null {
  const r = record(value);
  if (!r || !text(r['id']) || !text(r['body']) || !text(r['publishedAt'])) return null;
  if (!stars(r['stars'])) return null;

  const rawAuthor = orNull(r['author']);
  const author = rawAuthor === null ? null : decodeProfileByline(rawAuthor);
  if (rawAuthor !== null && author === null) return null;

  return { id: r['id'], stars: r['stars'], body: r['body'], publishedAt: r['publishedAt'], author };
}

export function decodeRecipeReviews(value: unknown): RecipeReviews | null {
  const r = record(value);
  if (!r || !text(r['recipeId'])) return null;

  const rating = decodeRecipeRating(r['rating']);
  if (!rating) return null;

  const rows = r['reviews'];
  if (!Array.isArray(rows)) return null;

  const reviews: Review[] = [];
  for (const row of rows) {
    const review = decodeReview(row);
    if (!review) return null;
    reviews.push(review);
  }

  const cursor = orNull(r['nextCursor']);
  if (!textOrNull(cursor)) return null;

  return { recipeId: r['recipeId'], rating, reviews, nextCursor: cursor };
}

export function decodeMyReview(value: unknown): MyReview | null {
  const r = record(value);
  if (!r || !text(r['recipeId'])) return null;

  const rating = decodeRecipeRating(r['rating']);
  if (!rating) return null;

  const mine = orNull(r['stars']);
  if (mine !== null && !stars(mine)) return null;

  const body = orNull(r['body']);
  const reason = orNull(r['reason']);
  const published = orNull(r['publishedBody']);
  const updatedAt = orNull(r['updatedAt']);
  if (!textOrNull(body) || !textOrNull(reason) || !textOrNull(published) || !textOrNull(updatedAt)) return null;
  if (!text(r['bodyState']) || !BODY_STATES.includes(r['bodyState'])) return null;

  return {
    recipeId: r['recipeId'],
    stars: mine as number | null,
    body,
    bodyState: r['bodyState'] as ReviewBodyState,
    reason,
    publishedBody: published,
    updatedAt,
    rating,
  };
}
