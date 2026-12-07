import { DOCUMENT } from '@angular/common';
import { CSP_NONCE, Injectable, inject } from '@angular/core';
import { Meta, MetaDefinition, Title } from '@angular/platform-browser';

import { RecipePage } from './recipe-page.resolver';
import {
  SITE_NAME,
  absoluteUrl,
  crawlableRenditions,
  recipePath,
  recipeStructuredData,
  serializeStructuredData,
} from './recipe-structured-data';

/** The id of the page's one structured-data script, so a hydrated or re-navigated page replaces it, never adds one. */
export const STRUCTURED_DATA_ID = 'pc-recipe-structured-data';

/** The `<meta>` tags this page may write, by the attribute that names each; all are removed when the page goes. */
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
 * The recipe page's `<head>` (RP.1.10, `.claude/rules/seo-ssr.md`): its title, description, canonical link, Open
 * Graph tags and schema.org `Recipe` JSON-LD for a recipe, and `noindex` for a page that has none. Written on the
 * server, which is what a crawler reads, and again in the browser, where it finds the server's tags and replaces
 * them rather than adding a second set. {@link clear} takes everything away when the page goes.
 *
 * The structured data is the one script the page writes. It is a data block, which the browser never runs, but it
 * carries the response's nonce all the same, so the document CSP needs nothing new for it.
 */
@Injectable()
export class RecipeHead {
  private readonly document = inject(DOCUMENT);
  private readonly meta = inject(Meta);
  private readonly title = inject(Title);
  private readonly nonce = inject(CSP_NONCE, { optional: true });

  show(page: RecipePage, origin: string): void {
    this.clear();
    if (page.kind !== 'ready') {
      this.title.setTitle(
        page.kind === 'not-found' ? `Recipe not found · ${SITE_NAME}` : `Recipe unavailable · ${SITE_NAME}`,
      );
      this.meta.updateTag({ name: 'robots', content: 'noindex' });
      return;
    }

    const recipe = page.recipe;
    const canonical = absoluteUrl(recipePath(recipe.slug), origin);
    this.title.setTitle(`${recipe.title} · ${SITE_NAME}`);
    this.setCanonical(canonical);

    const tags: MetaDefinition[] = [
      { property: 'og:type', content: 'article' },
      { property: 'og:site_name', content: SITE_NAME },
      { property: 'og:title', content: recipe.title },
      { property: 'og:url', content: canonical },
    ];
    if (recipe.summary) {
      tags.push(
        { name: 'description', content: recipe.summary },
        { property: 'og:description', content: recipe.summary },
      );
    }
    const image = recipe.heroPicture ? crawlableRenditions(recipe.heroPicture)[0] : undefined;
    if (recipe.heroPicture && image) {
      tags.push(
        { property: 'og:image', content: absoluteUrl(image.url, origin) },
        { property: 'og:image:width', content: String(image.width) },
        { property: 'og:image:height', content: String(image.height) },
      );
      if (recipe.heroPicture.altText) tags.push({ property: 'og:image:alt', content: recipe.heroPicture.altText });
    }
    tags.push({ name: 'twitter:card', content: image ? 'summary_large_image' : 'summary' });
    for (const tag of tags) this.meta.updateTag(tag);

    const script = this.document.createElement('script');
    script.id = STRUCTURED_DATA_ID;
    script.type = 'application/ld+json';
    if (this.nonce) script.setAttribute('nonce', this.nonce);
    script.textContent = serializeStructuredData(recipeStructuredData(recipe, origin));
    this.document.head.appendChild(script);
  }

  /** Takes away everything {@link show} wrote; the next page writes its own. */
  clear(): void {
    for (const selector of OWNED_META) this.meta.removeTag(selector);
    this.document.head.querySelector('link[rel="canonical"]')?.remove();
    this.document.getElementById(STRUCTURED_DATA_ID)?.remove();
  }

  private setCanonical(href: string): void {
    const link = this.document.createElement('link');
    link.setAttribute('rel', 'canonical');
    link.setAttribute('href', href);
    this.document.head.appendChild(link);
  }
}
