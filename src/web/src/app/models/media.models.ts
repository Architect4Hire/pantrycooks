/**
 * One picture an account has uploaded, as Media answers it (`/api/v1/media`, RP.1.1). Decoded at the boundary:
 * nothing here is trusted because a response said so.
 *
 * A page never builds a URL of its own from any of this. Until a picture is `ready` there is nothing to draw, and
 * when it is, the recipe it is named on answers its renditions.
 */

/** Where the picture is in the pipeline, as Media names it. */
export type MediaStatus = 'scanned' | 'processing' | 'ready' | 'rejected';

/** What a picture is uploaded for. A recipe's own photograph is the purpose a submission uses. */
export const RECIPE_PHOTO = 'recipe-photo';

/** What a cook's own photograph of a dish is uploaded for: a review's, and an "I made it" check-in's (RP.3.8). */
export const REVIEW_PHOTO = 'review-photo';

/** What the picture on a cook's public profile is uploaded for (CM-08, RP.3.9): a face, not a dish. */
export const PROFILE_PHOTO = 'profile-photo';

/** One uploaded picture. */
export interface MediaAsset {
  readonly id: string;
  readonly purpose: string;
  readonly status: MediaStatus;
  /** What is visible in it, in the uploader's own words, or null. Never made up from a recipe's title. */
  readonly altText: string | null;
  readonly width: number;
  readonly height: number;
  /** Why it was refused, as a stable code, or null. The page has a sentence for each. */
  readonly rejectionReason: string | null;
}

const STATUSES: readonly string[] = ['scanned', 'processing', 'ready', 'rejected'];

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
const orNull = (value: unknown): unknown => (value === undefined ? null : value);
const whole = (value: unknown): value is number => typeof value === 'number' && Number.isInteger(value);

export function decodeMediaAsset(value: unknown): MediaAsset | null {
  const body = record(value);
  if (!body) return null;

  const { id, purpose, status, width, height } = body;
  const altText = orNull(body['altText']);
  const rejectionReason = orNull(body['rejectionReason']);

  return text(id) &&
    text(purpose) &&
    text(status) &&
    STATUSES.includes(status) &&
    whole(width) &&
    whole(height) &&
    textOrNull(altText) &&
    textOrNull(rejectionReason)
    ? { id, purpose, status: status as MediaStatus, altText, width, height, rejectionReason }
    : null;
}
