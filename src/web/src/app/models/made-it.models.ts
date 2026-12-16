/**
 * A recipe's "I made it" check-ins as Community answers them (`GET /api/v1/made-its`, `GET`/`PUT
 * /api/v1/me/made-its/{recipeId}`, CM-04, RP.3.8). Decoded at the boundary.
 *
 * Every figure is the server's: the counts are Community's and this page formats them and works out nothing
 * (`.claude/rules/frontend.md`, "Data and errors"). Every picture is the server's too — the `srcset`, the media type
 * and the intrinsic size — so nothing here builds a URL.
 */

import { ProfileByline, decodeProfileByline } from './byline.models';

/** Where a check-in's content is. The check-in counts at once; only what it shows waits for a person. */
export type MadeItContentState = 'none' | 'pending' | 'published' | 'rejected' | 'changes-requested';

const CONTENT_STATES: readonly string[] = ['none', 'pending', 'published', 'rejected', 'changes-requested'];

/** One rendition of a photograph. */
export interface MadeItRendition {
  readonly id: string;
  readonly url: string;
  readonly width: number;
  readonly height: number;
  readonly byteSize: number;
}

/** Every rendition of one format, with the `srcset` the page writes verbatim. */
export interface MadeItSource {
  readonly format: string;
  readonly mediaType: string;
  readonly srcset: string;
  readonly renditions: readonly MadeItRendition[];
}

/**
 * One photograph on a check-in.
 *
 * Structurally what `RecipePicture` is, so `pc-recipe-picture` draws it: the same `<picture>` with the same intrinsic
 * size and the same alt text rule — the uploader's own words, never a recipe's title.
 */
export interface MadeItPicture {
  readonly assetId: string;
  readonly width: number;
  readonly height: number;
  readonly altText: string | null;
  readonly rightsHolder: string | null;
  readonly attribution: string | null;
  readonly sources: readonly MadeItSource[];
}

/** A recipe's made-it figures. */
export interface MadeItFigures {
  /** How many times cooks have said they made it, whatever became of what they showed. */
  readonly madeItCount: number;
  /** How many of those have a note or photographs a moderator has published. */
  readonly galleryCount: number;
}

/**
 * One published check-in.
 *
 * `author` is the cook's public profile, and it is null wherever there is none (CM-08, RP.3.9).
 */
export interface MadeIt {
  readonly id: string;
  /** The day it was made, as `YYYY-MM-DD`. */
  readonly madeOn: string;
  readonly note: string | null;
  readonly publishedAt: string;
  readonly photos: readonly MadeItPicture[];
  readonly author: ProfileByline | null;
}

/** A recipe's figures and a page of its gallery. */
export interface RecipeMadeIts {
  readonly recipeId: string;
  readonly figures: MadeItFigures;
  readonly madeIts: readonly MadeIt[];
  readonly nextCursor: string | null;
}

/** The signed-in account's own check-in of one recipe for today, and why its content is where it is. */
export interface MyMadeIt {
  readonly recipeId: string;
  /** Today's check-in, or null when this account has not checked in today. */
  readonly id: string | null;
  readonly madeOn: string | null;
  readonly note: string | null;
  /** The note the gallery shows now, which may be an earlier reading of it. */
  readonly publishedNote: string | null;
  readonly photos: readonly MadeItPicture[];
  readonly contentState: MadeItContentState;
  /** The moderator's own words, for a refusal or a request for changes. */
  readonly reason: string | null;
  readonly updatedAt: string | null;
  /** How many days this account has said it made this recipe, today included. */
  readonly timesMade: number;
  readonly figures: MadeItFigures;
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

function decodeRendition(value: unknown): MadeItRendition | null {
  const r = record(value);
  if (!r || !text(r['id']) || !text(r['url'])) return null;
  if (!whole(r['width']) || !whole(r['height']) || !whole(r['byteSize'])) return null;

  return { id: r['id'], url: r['url'], width: r['width'], height: r['height'], byteSize: r['byteSize'] };
}

function decodeSource(value: unknown): MadeItSource | null {
  const r = record(value);
  if (!r || !text(r['format']) || !text(r['mediaType']) || !text(r['srcset'])) return null;

  const rows = r['renditions'];
  if (!Array.isArray(rows)) return null;

  const renditions: MadeItRendition[] = [];
  for (const row of rows) {
    const rendition = decodeRendition(row);
    if (!rendition) return null;
    renditions.push(rendition);
  }

  return { format: r['format'], mediaType: r['mediaType'], srcset: r['srcset'], renditions };
}

function decodePicture(value: unknown): MadeItPicture | null {
  const r = record(value);
  if (!r || !text(r['assetId'])) return null;
  if (!whole(r['width']) || !whole(r['height'])) return null;

  const altText = orNull(r['altText']);
  const rightsHolder = orNull(r['rightsHolder']);
  const attribution = orNull(r['attribution']);
  if (!textOrNull(altText) || !textOrNull(rightsHolder) || !textOrNull(attribution)) return null;

  const rows = r['sources'];
  if (!Array.isArray(rows)) return null;

  const sources: MadeItSource[] = [];
  for (const row of rows) {
    const source = decodeSource(row);
    if (!source) return null;
    sources.push(source);
  }

  return {
    assetId: r['assetId'],
    width: r['width'],
    height: r['height'],
    altText,
    rightsHolder,
    attribution,
    sources,
  };
}

/**
 * A list of photographs, or null when any one of them does not decode. Exported because the moderators' read carries
 * the same pictures (RP.3.8): a moderator draws a check-in's photographs from the same shape the gallery does.
 */
export function decodeMadeItPictures(value: unknown): MadeItPicture[] | null {
  if (!Array.isArray(value)) return null;

  const photos: MadeItPicture[] = [];
  for (const row of value) {
    const picture = decodePicture(row);
    if (!picture) return null;
    photos.push(picture);
  }

  return photos;
}

export function decodeMadeItFigures(value: unknown): MadeItFigures | null {
  const r = record(value);
  if (!r) return null;
  if (!whole(r['madeItCount']) || r['madeItCount'] < 0) return null;
  if (!whole(r['galleryCount']) || r['galleryCount'] < 0) return null;

  return { madeItCount: r['madeItCount'], galleryCount: r['galleryCount'] };
}

function decodeMadeIt(value: unknown): MadeIt | null {
  const r = record(value);
  if (!r || !text(r['id']) || !text(r['madeOn']) || !text(r['publishedAt'])) return null;

  const note = orNull(r['note']);
  if (!textOrNull(note)) return null;

  const photos = decodeMadeItPictures(r['photos']);
  if (!photos) return null;

  const rawAuthor = orNull(r['author']);
  const author = rawAuthor === null ? null : decodeProfileByline(rawAuthor);
  if (rawAuthor !== null && author === null) return null;

  return { id: r['id'], madeOn: r['madeOn'], note, publishedAt: r['publishedAt'], photos, author };
}

export function decodeRecipeMadeIts(value: unknown): RecipeMadeIts | null {
  const r = record(value);
  if (!r || !text(r['recipeId'])) return null;

  const figures = decodeMadeItFigures(r['figures']);
  if (!figures) return null;

  const rows = r['madeIts'];
  if (!Array.isArray(rows)) return null;

  const madeIts: MadeIt[] = [];
  for (const row of rows) {
    const madeIt = decodeMadeIt(row);
    if (!madeIt) return null;
    madeIts.push(madeIt);
  }

  const cursor = orNull(r['nextCursor']);
  if (!textOrNull(cursor)) return null;

  return { recipeId: r['recipeId'], figures, madeIts, nextCursor: cursor };
}

export function decodeMyMadeIt(value: unknown): MyMadeIt | null {
  const r = record(value);
  if (!r || !text(r['recipeId'])) return null;

  const figures = decodeMadeItFigures(r['figures']);
  if (!figures) return null;

  const id = orNull(r['id']);
  const madeOn = orNull(r['madeOn']);
  const note = orNull(r['note']);
  const publishedNote = orNull(r['publishedNote']);
  const reason = orNull(r['reason']);
  const updatedAt = orNull(r['updatedAt']);
  if (!textOrNull(id) || !textOrNull(madeOn) || !textOrNull(note)) return null;
  if (!textOrNull(publishedNote) || !textOrNull(reason) || !textOrNull(updatedAt)) return null;
  if (!text(r['contentState']) || !CONTENT_STATES.includes(r['contentState'])) return null;
  if (!whole(r['timesMade']) || r['timesMade'] < 0) return null;

  const photos = decodeMadeItPictures(r['photos']);
  if (!photos) return null;

  return {
    recipeId: r['recipeId'],
    id,
    madeOn,
    note,
    publishedNote,
    photos,
    contentState: r['contentState'] as MadeItContentState,
    reason,
    updatedAt,
    timesMade: r['timesMade'],
    figures,
  };
}
