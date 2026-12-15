import { Injectable, inject } from '@angular/core';

import { canonicalUrl } from '../../core/seo/canonical';
import { PageHead, STRUCTURED_DATA_ID } from '../../core/seo/page-head';
import { SITE_NAME, absoluteUrl } from '../../core/seo/structured-data';
import { RecipePage } from './recipe-page.resolver';
import { crawlableRenditions, recipePath, recipeStructuredData } from './recipe-structured-data';

export { STRUCTURED_DATA_ID };

/**
 * The recipe page's `<head>` (RP.1.10, RP.1.12, `.claude/rules/seo-ssr.md`): its title, description, canonical
 * link, Open Graph tags and schema.org `Recipe` JSON-LD for a recipe, and `noindex` for a page that has none. What
 * each says is decided here; writing it, and taking it away when the page goes, is {@link PageHead}'s.
 *
 * The canonical URL is the recipe's page on the canonical origin (PC-171). A syndicated recipe's would be its
 * source's, through {@link canonicalUrl}, once Recipes answers one; it answers none yet.
 */
@Injectable()
export class RecipeHead {
  private readonly head = inject(PageHead);

  show(page: RecipePage, origin: string): void {
    if (page.kind !== 'ready') {
      this.head.show(
        {
          title: page.kind === 'not-found' ? `Recipe not found · ${SITE_NAME}` : `Recipe unavailable · ${SITE_NAME}`,
          noindex: true,
        },
        SITE_NAME,
      );
      return;
    }

    const recipe = page.recipe;
    const canonical = canonicalUrl(recipePath(recipe.slug), origin);
    const image = recipe.heroPicture ? crawlableRenditions(recipe.heroPicture)[0] : undefined;
    this.head.show(
      {
        title: `${recipe.title} · ${SITE_NAME}`,
        description: recipe.summary,
        canonical,
        openGraph: {
          type: 'article',
          title: recipe.title,
          description: recipe.summary,
          url: canonical,
          image: image
            ? {
                url: absoluteUrl(image.url, origin),
                width: image.width,
                height: image.height,
                alt: recipe.heroPicture?.altText,
              }
            : null,
        },
        // The rating the page itself shows, from the same read (CM-03, RP.3.7), so the structured data can never
        // claim a rating the page does not.
        structuredData: recipeStructuredData(recipe, origin, page.reviews?.rating ?? null),
      },
      SITE_NAME,
    );
  }

  /** Takes away everything {@link show} wrote; the next page writes its own. */
  clear(): void {
    this.head.clear();
  }
}
