import { DOCUMENT } from '@angular/common';
import { CSP_NONCE, Injectable, inject } from '@angular/core';
import { Meta, MetaDefinition, Title } from '@angular/platform-browser';

import { StructuredData, serializeStructuredData } from './structured-data';

/** The id of a page's one structured-data script, so a hydrated or re-navigated page replaces it, never adds one. */
export const STRUCTURED_DATA_ID = 'pc-structured-data';

/** A picture a link preview shows: a crawlable rendition, absolute, with its size. */
export interface PageHeadImage {
  readonly url: string;
  readonly width: number;
  readonly height: number;
  /** The uploader's words for it, or nothing; never made up (`.claude/rules/media.md`). */
  readonly alt?: string | null;
}

/** What a public page says about itself in its `<head>` (RP.1.12, NF-06). */
export interface PageHeadContent {
  /** The tab's title, the site's name included. */
  readonly title: string;
  readonly description?: string | null;
  /** The page's canonical URL (`canonicalUrl`); none on a page with nothing to index. */
  readonly canonical?: string | null;
  /** `noindex`: a page that is not found, could not load, or is not public. */
  readonly noindex?: boolean;
  /** Open Graph, which link previews read; its `url` is the canonical one. */
  readonly openGraph?: {
    readonly type: 'article' | 'website' | 'profile';
    readonly title: string;
    readonly description?: string | null;
    readonly url: string;
    readonly image?: PageHeadImage | null;
  } | null;
  /** The page's one JSON-LD node. */
  readonly structuredData?: StructuredData | null;
}

/** The `<meta>` tags a page may write, by the attribute that names each; all are removed when the page goes. */
const OWNED_META = [
  'name="description"',
  'name="robots"',
  'property="og:type"',
  'property="og:site_name"',
  'property="og:title"',
  'property="og:description"',
  'property="og:url"',
  'property="og:image"',
  'property="og:image:width"',
  'property="og:image:height"',
  'property="og:image:alt"',
  'name="twitter:card"',
];

/**
 * A public page's `<head>`: its title, description, canonical link, robots, Open Graph tags and structured data
 * (`.claude/rules/seo-ssr.md`). Written on the server, which is what a crawler reads, and again in the browser, where
 * it finds the server's tags and replaces them rather than adding a second set. {@link clear} takes everything away
 * when the page goes. Provided by the page that uses it.
 *
 * The structured data is the one script a page writes. It is a data block, which the browser never runs, but it
 * carries the response's nonce all the same, so the document CSP needs nothing new for it.
 */
@Injectable()
export class PageHead {
  private readonly document = inject(DOCUMENT);
  private readonly meta = inject(Meta);
  private readonly title = inject(Title);
  private readonly nonce = inject(CSP_NONCE, { optional: true });

  show(content: PageHeadContent, siteName: string): void {
    this.clear();
    this.title.setTitle(content.title);
    if (content.noindex) this.meta.updateTag({ name: 'robots', content: 'noindex' });
    if (content.description) this.meta.updateTag({ name: 'description', content: content.description });
    if (content.canonical) {
      const link = this.document.createElement('link');
      link.setAttribute('rel', 'canonical');
      link.setAttribute('href', content.canonical);
      this.document.head.appendChild(link);
    }

    const graph = content.openGraph;
    if (graph) {
      const tags: MetaDefinition[] = [
        { property: 'og:type', content: graph.type },
        { property: 'og:site_name', content: siteName },
        { property: 'og:title', content: graph.title },
        { property: 'og:url', content: graph.url },
      ];
      if (graph.description) tags.push({ property: 'og:description', content: graph.description });
      if (graph.image) {
        tags.push(
          { property: 'og:image', content: graph.image.url },
          { property: 'og:image:width', content: String(graph.image.width) },
          { property: 'og:image:height', content: String(graph.image.height) },
        );
        if (graph.image.alt) tags.push({ property: 'og:image:alt', content: graph.image.alt });
      }
      tags.push({ name: 'twitter:card', content: graph.image ? 'summary_large_image' : 'summary' });
      for (const tag of tags) this.meta.updateTag(tag);
    }

    if (content.structuredData) {
      const script = this.document.createElement('script');
      script.id = STRUCTURED_DATA_ID;
      script.type = 'application/ld+json';
      if (this.nonce) script.setAttribute('nonce', this.nonce);
      script.textContent = serializeStructuredData(content.structuredData);
      this.document.head.appendChild(script);
    }
  }

  /** Takes away everything {@link show} wrote; the next page writes its own. */
  clear(): void {
    for (const selector of OWNED_META) this.meta.removeTag(selector);
    this.document.head.querySelector('link[rel="canonical"]')?.remove();
    this.document.getElementById(STRUCTURED_DATA_ID)?.remove();
  }
}
