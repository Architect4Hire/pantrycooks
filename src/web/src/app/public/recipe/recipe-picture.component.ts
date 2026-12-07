import { ChangeDetectionStrategy, Component, booleanAttribute, computed, input } from '@angular/core';

import { RecipePicture } from '../../models/recipe.models';

/**
 * One of a recipe's pictures as a `<picture>`: a `<source>` per format in the server's order, and an `<img>` with the
 * intrinsic width and height so the space is held before a byte arrives (CLS, `.claude/rules/seo-ssr.md`). Every URL
 * and `srcset` is the server's, written as it came; the page chooses only `sizes`, which is its own layout.
 *
 * The alt text is the uploader's description of what is visible, or empty — never the recipe's title, which says
 * nothing about the pixels (`.claude/rules/media.md`). The picture that is the page's largest paint takes `priority`:
 * fetched first and never lazily; every other one waits until it is near the screen.
 */
@Component({
  selector: 'pc-recipe-picture',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './recipe-picture.component.html',
  styleUrl: './recipe-picture.component.scss',
})
export class RecipePictureComponent {
  readonly picture = input.required<RecipePicture>();
  /** The `sizes` attribute: how wide the picture is drawn at each width of the window. */
  readonly sizes = input('100vw');
  /** The page's largest paint: fetched with high priority and never lazily. */
  readonly priority = input(false, { transform: booleanAttribute });

  /** Every source but the last, which the `<img>` itself carries. */
  protected readonly sources = computed(() => this.picture().sources.slice(0, -1));
  protected readonly fallback = computed(() => this.picture().sources.at(-1) ?? null);
  protected readonly src = computed(() => this.fallback()?.renditions.at(-1)?.url ?? null);
}
