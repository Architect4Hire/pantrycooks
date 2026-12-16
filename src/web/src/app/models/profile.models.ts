/**
 * A cook's public profile as Community answers it (`GET /api/v1/profiles/{handle}` and its three sections,
 * `GET`/`PUT /api/v1/me/profile`, CM-08, RP.3.9). Decoded at the boundary.
 *
 * Everything here is the server's: the name, the sentence and the picture are the reading a moderator passed, the
 * figures are Community's own counts, and a recipe's average is divided in one place and formatted here
 * (`.claude/rules/frontend.md`, "Data and errors"). Nothing builds a URL: a picture arrives with its `srcset`, its
 * media type and its intrinsic size.
 */

import { ProfileByline, decodeProfileByline } from './byline.models';
import { MadeItPicture, decodeMadeItPictures } from './made-it.models';

export { decodeProfileByline };
export type { ProfileByline };

/** Where a profile's card is: its name, its sentence and its picture are judged together as one reading. */
export type ProfileContentState = 'pending' | 'published' | 'rejected' | 'changes-requested';

const CONTENT_STATES: readonly string[] = ['pending', 'published', 'rejected', 'changes-requested'];

/** What a profile has to show, in figures. Each counts only what is public. */
export interface ProfileFigures {
  readonly recipeCount: number;
  readonly reviewCount: number;
  readonly madeItCount: number;
}

/** One recipe on a profile. It carries no picture: Community's copy of the publications holds none. */
export interface ProfileRecipe {
  readonly recipeId: string;
  readonly title: string;
  readonly slug: string;
  readonly publishedAt: string;
  /** The average the server divided, or null when nobody has rated it. */
  readonly rating: number | null;
  readonly ratingCount: number;
}

/** One of a profile's published reviews. */
export interface ProfileReview {
  readonly id: string;
  readonly recipeId: string;
  readonly recipeTitle: string;
  readonly recipeSlug: string;
  readonly stars: number;
  readonly body: string;
  readonly publishedAt: string;
}

/** One of a profile's published "I made it" check-ins. */
export interface ProfileMadeIt {
  readonly id: string;
  readonly recipeId: string;
  readonly recipeTitle: string;
  readonly recipeSlug: string;
  /** The day it was made, as `YYYY-MM-DD`. */
  readonly madeOn: string;
  readonly note: string | null;
  readonly publishedAt: string;
  readonly photos: readonly MadeItPicture[];
}

/** One page of a profile's recipes. */
export interface ProfileRecipes {
  readonly recipes: readonly ProfileRecipe[];
  readonly nextCursor: string | null;
}

/** One page of a profile's reviews. */
export interface ProfileReviews {
  readonly reviews: readonly ProfileReview[];
  readonly nextCursor: string | null;
}

/** One page of a profile's check-ins. */
export interface ProfileMadeIts {
  readonly madeIts: readonly ProfileMadeIt[];
  readonly nextCursor: string | null;
}

/** A cook's public profile and the first page of each of its sections. */
export interface PublicProfile {
  readonly handle: string;
  readonly displayName: string;
  readonly bio: string | null;
  readonly picture: MadeItPicture | null;
  /** When the profile first became public: what "sharing here since" reads from. */
  readonly publishedAt: string;
  readonly figures: ProfileFigures;
  readonly recipes: ProfileRecipes;
  readonly reviews: ProfileReviews;
  readonly madeIts: ProfileMadeIts;
}

/** The signed-in account's own profile: what it last wrote, where that is and why. */
export interface MyProfile {
  /** Its public address, or null when this account has no profile yet. */
  readonly handle: string | null;
  readonly displayName: string | null;
  readonly bio: string | null;
  readonly picture: MadeItPicture | null;
  readonly contentState: ProfileContentState | null;
  /** The moderator's own words, for a refusal or a request for changes. */
  readonly reason: string | null;
  /** The name the public page shows now, which may be an earlier reading of it. */
  readonly publishedDisplayName: string | null;
  readonly publishedAt: string | null;
  readonly updatedAt: string | null;
  /** Whether the handle may still be chosen. The server's answer, never worked out from a null. */
  readonly handleEditable: boolean;
}

/** What a profile may be, as the server bounds it. The editor says these; the server enforces them. */
export const PROFILE_LIMITS = {
  handleMin: 3,
  handleMax: 30,
  displayNameMin: 2,
  displayNameMax: 50,
  bioMax: 280,
} as const;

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

/** One picture, through the same decoder every picture goes through. */
function decodePicture(value: unknown): MadeItPicture | null {
  const pictures = decodeMadeItPictures([value]);
  return pictures === null || pictures.length === 0 ? null : pictures[0];
}

function decodeFigures(value: unknown): ProfileFigures | null {
  const r = record(value);
  if (!r) return null;
  if (!whole(r['recipeCount']) || r['recipeCount'] < 0) return null;
  if (!whole(r['reviewCount']) || r['reviewCount'] < 0) return null;
  if (!whole(r['madeItCount']) || r['madeItCount'] < 0) return null;

  return { recipeCount: r['recipeCount'], reviewCount: r['reviewCount'], madeItCount: r['madeItCount'] };
}

function decodeRecipe(value: unknown): ProfileRecipe | null {
  const r = record(value);
  if (!r || !text(r['recipeId']) || !text(r['title']) || !text(r['slug']) || !text(r['publishedAt'])) return null;

  const rating = orNull(r['rating']);
  if (rating !== null && !(typeof rating === 'number' && rating >= 1 && rating <= 5)) return null;
  if (!whole(r['ratingCount']) || r['ratingCount'] < 0) return null;

  return {
    recipeId: r['recipeId'],
    title: r['title'],
    slug: r['slug'],
    publishedAt: r['publishedAt'],
    rating: rating as number | null,
    ratingCount: r['ratingCount'],
  };
}

function decodeReview(value: unknown): ProfileReview | null {
  const r = record(value);
  if (!r || !text(r['id']) || !text(r['recipeId']) || !text(r['body']) || !text(r['publishedAt'])) return null;
  if (!text(r['recipeTitle']) || !text(r['recipeSlug'])) return null;
  if (!stars(r['stars'])) return null;

  return {
    id: r['id'],
    recipeId: r['recipeId'],
    recipeTitle: r['recipeTitle'],
    recipeSlug: r['recipeSlug'],
    stars: r['stars'],
    body: r['body'],
    publishedAt: r['publishedAt'],
  };
}

function decodeMadeIt(value: unknown): ProfileMadeIt | null {
  const r = record(value);
  if (!r || !text(r['id']) || !text(r['recipeId']) || !text(r['madeOn']) || !text(r['publishedAt'])) return null;
  if (!text(r['recipeTitle']) || !text(r['recipeSlug'])) return null;

  const note = orNull(r['note']);
  if (!textOrNull(note)) return null;

  const photos = decodeMadeItPictures(r['photos']);
  if (!photos) return null;

  return {
    id: r['id'],
    recipeId: r['recipeId'],
    recipeTitle: r['recipeTitle'],
    recipeSlug: r['recipeSlug'],
    madeOn: r['madeOn'],
    note,
    publishedAt: r['publishedAt'],
    photos,
  };
}

/** One page of rows and its cursor, or null when any row does not decode. */
function decodePage<T>(
  value: unknown,
  key: string,
  decode: (row: unknown) => T | null,
): { rows: T[]; nextCursor: string | null } | null {
  const r = record(value);
  if (!r) return null;

  const raw = r[key];
  if (!Array.isArray(raw)) return null;

  const rows: T[] = [];
  for (const row of raw) {
    const decoded = decode(row);
    if (decoded === null) return null;
    rows.push(decoded);
  }

  const cursor = orNull(r['nextCursor']);
  if (!textOrNull(cursor)) return null;

  return { rows, nextCursor: cursor };
}

export function decodeProfileRecipes(value: unknown): ProfileRecipes | null {
  const page = decodePage(value, 'recipes', decodeRecipe);
  return page === null ? null : { recipes: page.rows, nextCursor: page.nextCursor };
}

export function decodeProfileReviews(value: unknown): ProfileReviews | null {
  const page = decodePage(value, 'reviews', decodeReview);
  return page === null ? null : { reviews: page.rows, nextCursor: page.nextCursor };
}

export function decodeProfileMadeIts(value: unknown): ProfileMadeIts | null {
  const page = decodePage(value, 'madeIts', decodeMadeIt);
  return page === null ? null : { madeIts: page.rows, nextCursor: page.nextCursor };
}

export function decodePublicProfile(value: unknown): PublicProfile | null {
  const r = record(value);
  if (!r || !text(r['handle']) || !text(r['displayName']) || !text(r['publishedAt'])) return null;

  const bio = orNull(r['bio']);
  if (!textOrNull(bio)) return null;

  const figures = decodeFigures(r['figures']);
  if (!figures) return null;

  const recipes = decodeProfileRecipes(r['recipes']);
  const reviews = decodeProfileReviews(r['reviews']);
  const madeIts = decodeProfileMadeIts(r['madeIts']);
  if (!recipes || !reviews || !madeIts) return null;

  const rawPicture = orNull(r['picture']);
  const picture = rawPicture === null ? null : decodePicture(rawPicture);
  if (rawPicture !== null && picture === null) return null;

  return {
    handle: r['handle'],
    displayName: r['displayName'],
    bio,
    picture,
    publishedAt: r['publishedAt'],
    figures,
    recipes,
    reviews,
    madeIts,
  };
}

export function decodeMyProfile(value: unknown): MyProfile | null {
  const r = record(value);
  if (!r) return null;

  const handle = orNull(r['handle']);
  const displayName = orNull(r['displayName']);
  const bio = orNull(r['bio']);
  const reason = orNull(r['reason']);
  const publishedDisplayName = orNull(r['publishedDisplayName']);
  const publishedAt = orNull(r['publishedAt']);
  const updatedAt = orNull(r['updatedAt']);
  if (!textOrNull(handle) || !textOrNull(displayName) || !textOrNull(bio) || !textOrNull(reason)) return null;
  if (!textOrNull(publishedDisplayName) || !textOrNull(publishedAt) || !textOrNull(updatedAt)) return null;
  if (typeof r['handleEditable'] !== 'boolean') return null;

  const state = orNull(r['contentState']);
  if (state !== null && !(text(state) && CONTENT_STATES.includes(state))) return null;

  const rawPicture = orNull(r['picture']);
  const picture = rawPicture === null ? null : decodePicture(rawPicture);
  if (rawPicture !== null && picture === null) return null;

  return {
    handle,
    displayName,
    bio,
    picture,
    contentState: state as ProfileContentState | null,
    reason,
    publishedDisplayName,
    publishedAt,
    updatedAt,
    handleEditable: r['handleEditable'],
  };
}
