/**
 * Articles as Editorial answers them (ED-02, RP.4.4): the blocks one is built from, what a reader reads at
 * `/articles/:slug`, and what the desk reads at `/api/v1/admin/cms/articles/:id`.
 *
 * Decoded at the boundary, like everything else. Every block says what kind it is, and the page draws it from that
 * word rather than from whichever field happens to be filled in.
 *
 * **A recipe block carries the recipe's id and nothing else**, and a product block an affiliate link's (GR-09, RP.4.6).
 * What each shows is read from Search and from Commerce when the page renders, so there is nothing here that could be a
 * stale copy of it.
 */

import { ContributorByline, decodeContributorBylines } from './byline.models';
import { EditorialItem, decodeEditorialItemFields } from './editorial.models';

/** What an article is built from. */
export type ArticleBlockKind = 'heading' | 'paragraph' | 'list' | 'recipe' | 'note' | 'product';

export const ARTICLE_BLOCK_KINDS: readonly ArticleBlockKind[] = [
  'heading',
  'paragraph',
  'list',
  'recipe',
  'note',
  'product',
];

const KINDS: readonly string[] = ARTICLE_BLOCK_KINDS;

/**
 * One block of an article. Every field its kind does not use is null, so nothing is inferred from a blank:
 * `heading`, `paragraph` and `note` carry `text`; `list` carries `items` and `ordered`; `recipe` carries `recipeId`; `product` carries
 * `affiliateLinkId`.
 */
export interface ArticleBlock {
  readonly kind: ArticleBlockKind;
  /** Untrusted text, as everything the desk types is. */
  readonly text: string | null;
  readonly items: readonly string[] | null;
  readonly ordered: boolean | null;
  readonly recipeId: string | null;
  readonly affiliateLinkId: string | null;
}

/** An article's public page: what a reader is told, and nothing of the desk's. */
export interface PublicArticle {
  readonly slug: string;
  readonly title: string;
  readonly summary: string | null;
  /** Whose names go under the title, each a link only where that contributor's page is published (RP.4.3). */
  readonly byline: readonly ContributorByline[];
  readonly blocks: readonly ArticleBlock[];
  readonly publishedAt: string | null;
  readonly updatedAt: string;
}

/** One article as the desk reads it: the piece, the editor's last words, and the body. */
export interface DeskArticle {
  readonly item: EditorialItem;
  /** What an editor last asked for, or null. The desk reads it and nobody else does. */
  readonly reviewNote: string | null;
  readonly blocks: readonly ArticleBlock[];
}

/** What the desk sends to save an article: its head and its whole body, from the version it was read at. */
export interface SaveArticle {
  readonly version: number;
  readonly title: string;
  /** Null keeps the current address, as every replace on this desk does. */
  readonly slug: string | null;
  readonly summary: string | null;
  /** Null leaves the body exactly as it is; an empty list empties the article. */
  readonly blocks: readonly ArticleBlock[] | null;
}

function record(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

const text = (value: unknown): value is string => typeof value === 'string';
const textOrNull = (value: unknown): value is string | null => value === null || typeof value === 'string';
const orNull = (value: unknown): unknown => (value === undefined ? null : value);
const flagOrNull = (value: unknown): value is boolean | null => value === null || typeof value === 'boolean';

function items(value: unknown): readonly string[] | null | false {
  if (value === null) return null;
  return Array.isArray(value) && value.every(text) ? [...value] : false;
}

/** One block, or null when the answer is not one — a kind this build does not know included. */
export function decodeArticleBlock(value: unknown): ArticleBlock | null {
  const r = record(value);
  if (!r || !text(r['kind']) || !KINDS.includes(r['kind'])) return null;

  const blockText = orNull(r['text']);
  const recipeId = orNull(r['recipeId']);
  const affiliateLinkId = orNull(r['affiliateLinkId']);
  const ordered = orNull(r['ordered']);
  const list = items(orNull(r['items']));

  if (!textOrNull(blockText) || !textOrNull(recipeId) || !textOrNull(affiliateLinkId)) return null;
  if (!flagOrNull(ordered) || list === false) return null;

  // What each kind needs, said here once: a list with no items and a recipe card with no recipe are answers the page
  // cannot draw, so they are refused rather than drawn empty.
  const kind = r['kind'] as ArticleBlockKind;
  if ((kind === 'heading' || kind === 'paragraph' || kind === 'note') && blockText === null) return null;
  if (kind === 'list' && (list === null || list.length === 0)) return null;
  if (kind === 'recipe' && recipeId === null) return null;
  if (kind === 'product' && affiliateLinkId === null) return null;

  return { kind, text: blockText, items: list, ordered, recipeId, affiliateLinkId };
}

function blocks(value: unknown): ArticleBlock[] | null {
  if (value === null || value === undefined) return [];
  if (!Array.isArray(value)) return null;

  const body: ArticleBlock[] = [];
  for (const row of value) {
    const block = decodeArticleBlock(row);
    if (block === null) return null;
    body.push(block);
  }

  return body;
}

export function decodePublicArticle(value: unknown): PublicArticle | null {
  const r = record(value);
  if (!r || !text(r['slug']) || !text(r['title']) || !text(r['updatedAt'])) return null;

  const summary = orNull(r['summary']);
  const publishedAt = orNull(r['publishedAt']);
  const byline = decodeContributorBylines(r['byline']);
  const body = blocks(r['blocks']);

  if (!textOrNull(summary) || !textOrNull(publishedAt) || byline === null || body === null) return null;

  return {
    slug: r['slug'],
    title: r['title'],
    summary,
    byline,
    blocks: body,
    publishedAt,
    updatedAt: r['updatedAt'],
  };
}

export function decodeDeskArticle(value: unknown): DeskArticle | null {
  const r = record(value);
  if (!r) return null;

  const item = decodeEditorialItemFields(r['item']);
  const reviewNote = orNull(r['reviewNote']);
  const body = blocks(r['blocks']);

  return item && textOrNull(reviewNote) && body !== null ? { item, reviewNote, blocks: body } : null;
}
