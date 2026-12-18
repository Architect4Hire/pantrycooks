/**
 * schema.org JSON-LD that any public page writes (RP.1.12, NF-06): the serializer every structured-data script goes
 * through, and the `Article` and `VideoObject` builders the article (RP.4.4) and video (RP.10.17) pages will use. A
 * recipe's own builder is the recipe page's (`recipeStructuredData`), a hub's is {@link collectionPageStructuredData}
 * and a cook's is {@link profilePageStructuredData}.
 *
 * Every builder takes what the owning service answered and writes it down; none works anything out. URLs are
 * absolute on the canonical origin before they arrive here.
 */

/** A JSON-LD node: plain data, serialized by {@link serializeStructuredData}. */
export type StructuredData = { readonly [key: string]: unknown };

/** The product's own name: the publisher of its pages, and the author of an editorial recipe until bylines arrive. */
export const SITE_NAME = 'PantryCooks';

/** A URL the server answered — relative to whoever served the page — made absolute on the public origin. */
export function absoluteUrl(url: string, origin: string): string {
  return new URL(url, `${origin}/`).href;
}

/** Who wrote something: a person with a public profile, or an organization (PantryCooks' editors). */
export interface StructuredDataAuthor {
  readonly kind: 'person' | 'organization';
  readonly name: string;
  /** Their public page; a byline links to a profile only when it is public (`.claude/rules/community.md`). */
  readonly url?: string | null;
}

/** What an article page knows about its article (RP.4.4), every URL absolute. */
export interface ArticleStructuredDataInput {
  /** The page's canonical URL. */
  readonly url: string;
  /** The origin the site is published on, for the publisher. */
  readonly origin: string;
  readonly headline: string;
  readonly description?: string | null;
  /** The lead picture's renditions, widest first. */
  readonly images: readonly string[];
  /** ISO 8601. */
  readonly datePublished: string;
  /** ISO 8601. */
  readonly dateModified?: string | null;
  /** In byline order; none when the article has no byline. */
  readonly authors: readonly StructuredDataAuthor[];
}

/** schema.org `Article` for one published article: only what Editorial answered. */
export function articleStructuredData(input: ArticleStructuredDataInput): StructuredData {
  const data: Record<string, unknown> = {
    '@context': 'https://schema.org',
    '@type': 'Article',
    '@id': `${input.url}#article`,
    headline: input.headline,
    url: input.url,
    mainEntityOfPage: input.url,
    datePublished: input.datePublished,
    publisher: { '@type': 'Organization', name: SITE_NAME, url: `${input.origin}/` },
  };
  if (input.description) data['description'] = input.description;
  if (input.images.length > 0) data['image'] = [...input.images];
  if (input.dateModified) data['dateModified'] = input.dateModified;
  if (input.authors.length > 0) data['author'] = input.authors.map(authorNode);
  return data;
}

/** One link in a page's breadcrumb trail, in order from the site's root. */
export interface BreadcrumbStep {
  readonly name: string;
  /** Its absolute URL. */
  readonly url: string;
}

/** What a category hub knows about itself (RP.1.18, BR-02), every URL absolute. */
export interface CollectionPageStructuredDataInput {
  /** The page's canonical URL. */
  readonly url: string;
  /** The origin the site is published on, for the publisher. */
  readonly origin: string;
  readonly name: string;
  readonly description?: string | null;
  /** The trail to this page, from the root: Browse › Italian recipes, as the page's breadcrumb reads. */
  readonly breadcrumb: readonly BreadcrumbStep[];
  /** The recipes on the page, in the order shown: each one's name and its absolute URL. */
  readonly items: readonly BreadcrumbStep[];
}

/**
 * schema.org `CollectionPage` for a category hub, with the recipes it shows as an `ItemList` and its trail as a
 * `BreadcrumbList`. Only the recipes on the page are listed, in the order the page draws them: the rest are behind
 * the search this hub stands for, and a list naming recipes the page does not show would say more than the page.
 */
export function collectionPageStructuredData(input: CollectionPageStructuredDataInput): StructuredData {
  const data: Record<string, unknown> = {
    '@context': 'https://schema.org',
    '@type': 'CollectionPage',
    '@id': `${input.url}#collection`,
    name: input.name,
    url: input.url,
    isPartOf: { '@type': 'WebSite', name: SITE_NAME, url: `${input.origin}/` },
    publisher: { '@type': 'Organization', name: SITE_NAME, url: `${input.origin}/` },
  };
  if (input.description) data['description'] = input.description;
  if (input.breadcrumb.length > 0) {
    data['breadcrumb'] = {
      '@type': 'BreadcrumbList',
      itemListElement: input.breadcrumb.map((step, at) => ({
        '@type': 'ListItem',
        position: at + 1,
        name: step.name,
        item: step.url,
      })),
    };
  }
  if (input.items.length > 0) {
    data['mainEntity'] = {
      '@type': 'ItemList',
      numberOfItems: input.items.length,
      itemListElement: input.items.map((item, at) => ({
        '@type': 'ListItem',
        position: at + 1,
        name: item.name,
        url: item.url,
      })),
    };
  }
  return data;
}

/** What a public profile knows about itself (CM-08, RP.3.9), every URL absolute. */
export interface ProfilePageStructuredDataInput {
  /** The page's canonical URL. */
  readonly url: string;
  /** The origin the site is published on, for the publisher. */
  readonly origin: string;
  /** The name a moderator passed. */
  readonly name: string;
  /** The sentence under it, or null. */
  readonly description?: string | null;
  /** The profile picture's renditions, widest first; none when there is no picture. */
  readonly images: readonly string[];
  /** When the profile first became public, ISO 8601. */
  readonly dateCreated: string;
  /**
   * Other addresses that are the same person — a contributor's own site, where the desk named one (ED-09, RP.4.3).
   * Never anything a reader of the page is not also shown.
   */
  readonly sameAs?: readonly string[];
}

/**
 * schema.org `ProfilePage` for one person, whose `mainEntity` is the `Person` it is about: a cook's own profile
 * (CM-08, RP.3.9) or a contributor's page on the editorial desk (ED-09, RP.4.3).
 *
 * **Only what the account chose to make public**: the name, the sentence and the picture a moderator passed. No
 * email address, no account id and nothing a visitor cannot already read on the page — a crawler is told exactly
 * what a reader is told. Nothing of their recipes, reviews or check-ins is listed here: each of those has its own
 * page, which says what it is, and naming them twice would say more about a person than their page does.
 */
export function profilePageStructuredData(input: ProfilePageStructuredDataInput): StructuredData {
  const person: Record<string, unknown> = {
    '@type': 'Person',
    '@id': `${input.url}#person`,
    name: input.name,
    url: input.url,
  };
  if (input.description) person['description'] = input.description;
  if (input.images.length > 0) person['image'] = [...input.images];
  if (input.sameAs && input.sameAs.length > 0) person['sameAs'] = [...input.sameAs];

  return {
    '@context': 'https://schema.org',
    '@type': 'ProfilePage',
    '@id': `${input.url}#profile`,
    url: input.url,
    dateCreated: input.dateCreated,
    isPartOf: { '@type': 'WebSite', name: SITE_NAME, url: `${input.origin}/` },
    mainEntity: person,
  };
}

/** A caption track for a video: WebVTT, in one language. */
export interface VideoCaption {
  /** The track's absolute URL. */
  readonly url: string;
  /** BCP 47, `en-US`. */
  readonly language: string;
}

/** What a page knows about a video it shows (RP.10.17), every URL absolute. */
export interface VideoStructuredDataInput {
  readonly name: string;
  readonly description: string;
  /** Poster frames, widest first. Google asks for at least one. */
  readonly thumbnailUrls: readonly string[];
  /** ISO 8601. */
  readonly uploadDate: string;
  /** Whole seconds, as Media measured them. */
  readonly durationSeconds?: number | null;
  /** The stream's manifest or file. */
  readonly contentUrl?: string | null;
  /** A player page for the video, when there is one. */
  readonly embedUrl?: string | null;
  /** Every caption track. A video is never published without one (`.claude/rules/community.md`, ED-03). */
  readonly captions: readonly VideoCaption[];
}

/**
 * schema.org `VideoObject` for one published video, or null for a video with no captions or no poster frame: a
 * video without captions is never published (ED-03), so a page cannot describe one to a crawler, and Google
 * refuses a video without a thumbnail.
 *
 * The duration is the server's seconds written as `PT{n}S`, which ISO 8601 allows at any size (`PT90S`), so the
 * page divides nothing.
 */
export function videoStructuredData(input: VideoStructuredDataInput): StructuredData | null {
  if (input.captions.length === 0 || input.thumbnailUrls.length === 0) return null;
  const data: Record<string, unknown> = {
    '@context': 'https://schema.org',
    '@type': 'VideoObject',
    name: input.name,
    description: input.description,
    thumbnailUrl: [...input.thumbnailUrls],
    uploadDate: input.uploadDate,
    caption: input.captions.map((track) => ({
      '@type': 'MediaObject',
      contentUrl: track.url,
      inLanguage: track.language,
      encodingFormat: 'text/vtt',
    })),
  };
  const seconds = input.durationSeconds;
  if (typeof seconds === 'number' && Number.isInteger(seconds) && seconds > 0) data['duration'] = `PT${seconds}S`;
  if (input.contentUrl) data['contentUrl'] = input.contentUrl;
  if (input.embedUrl) data['embedUrl'] = input.embedUrl;
  return data;
}

function authorNode(author: StructuredDataAuthor): StructuredData {
  const node: Record<string, unknown> = {
    '@type': author.kind === 'person' ? 'Person' : 'Organization',
    name: author.name,
  };
  if (author.url) node['url'] = author.url;
  return node;
}

/** U+2028 and U+2029, written by code point so no raw separator sits in this file. */
const LINE_SEPARATOR = new RegExp(String.fromCharCode(0x2028), 'g');
const PARAGRAPH_SEPARATOR = new RegExp(String.fromCharCode(0x2029), 'g');

/**
 * JSON for a `<script type="application/ld+json">`, safe to put in one: `<`, `>` and `&` are escaped so no text in
 * a recipe can close the element or open a comment, and U+2028 and U+2029 so the result is also valid JavaScript.
 * The JSON parses to exactly the same data.
 */
export function serializeStructuredData(data: StructuredData): string {
  return JSON.stringify(data)
    .replace(/</g, '\\u003c')
    .replace(/>/g, '\\u003e')
    .replace(/&/g, '\\u0026')
    .replace(LINE_SEPARATOR, '\\u2028')
    .replace(PARAGRAPH_SEPARATOR, '\\u2029');
}
