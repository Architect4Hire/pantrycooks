import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';

import { PcBadgeComponent } from './badge.component';
import { PcIconComponent } from './icon.component';
import { PcMediaCardComponent, PcMediaCardHeadingLevel } from './media-card.component';
import { formatRating } from './rating-format';
import { PcRatingComponent } from './rating.component';

/**
 * A recipe in a grid: a `pc-media-card` with a recipe's own facts.
 *
 * **What it shows.** The consumer's picture (`[pcRecipeCardPicture]`), a "Tested" badge when the test kitchen has
 * tested it, a save toggle, the consumer's own title link (`[pcRecipeCardTitle]`), the rating as stars and figure with
 * the consumer's count beside it, the time and level as facts, an optional `pc-match-bar` projected into the default
 * slot, and a few actions last (`[pcRecipeCardActions]`: Add to plan, add to list).
 *
 * **Tested is a fact, never a guess.** `tested` comes from Editorial's `RecipeTested`; an AI-adapted recipe is never
 * tested and never shows this badge (`.claude/rules/ai.md`).
 *
 * **Save is a toggle button.** `aria-pressed`, named "Save <title>" so a page of cards does not have twenty buttons
 * all called "Save". The visible word stays "Save" in both states and the title is visually hidden text, so the
 * name always contains what is shown (WCAG 2.2, 2.5.3); pressed swaps the bookmark for a check, so the state is not
 * colour alone. It emits `saveToggled`; saving is the feature's, and the pressed state is what the server says.
 *
 * **The figures are the server's.** The rating, the count text, the time and the level arrive formatted.
 */
@Component({
  selector: 'pc-recipe-card',
  standalone: true,
  imports: [PcBadgeComponent, PcIconComponent, PcMediaCardComponent, PcRatingComponent],
  templateUrl: './recipe-card.component.html',
  styleUrl: './recipe-card.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcRecipeCardComponent {
  /** The recipe's title in plain words, for the save button's name. The visible title is the projected link. */
  readonly title = input.required<string>();
  readonly tested = input(false);
  /** The server's average rating; 0 hides the stars. */
  readonly rating = input(0);
  /** The server's rating count as display text ("1.2k"). */
  readonly ratingCount = input('');
  /** Total time as display text ("45 min"). */
  readonly time = input('');
  /** Skill level as display text ("Easy"). */
  readonly level = input('');
  /** Whether the account has saved it; `null` hides the toggle (signed out, or not yet known). */
  readonly saved = input<boolean | null>(null);
  readonly headingLevel = input<PcMediaCardHeadingLevel>(3);

  readonly saveToggled = output<void>();

  /** The figure beside the stars, rounded exactly as the stars' spoken label is ("4.8 out of 5"). */
  protected readonly ratingText = computed(() => formatRating(this.rating()));
}
