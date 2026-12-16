import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import {
  PcAvatarComponent,
  PcButtonComponent,
  PcNoticeComponent,
  PcRatingComponent,
  PcRuledListComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { RecipeReviews, Review } from '../../models/review.models';
import { ReviewsApiService } from '../../services/reviews-api.service';
import { ratingWords } from './recipe-words';

/**
 * What other cooks said (CM-03, RP.3.7): the recipe's rating, and its published reviews.
 *
 * **In the server HTML.** The reviews are read when the page renders, so they are there with JavaScript off
 * (`.claude/rules/seo-ssr.md`). "Show more" reads the next page in the browser; without script, the first page is
 * what there is.
 *
 * **Published words only, and a name only where its writer published a profile** (CM-08, RP.3.9, which closes
 * PC-329). A review waiting for a moderator is nobody's business but its author's; a published one carries its
 * writer's name and links to their profile when they have one, and is otherwise its stars, its words and when they
 * were published — which is what every review read before profiles existed.
 */
@Component({
  selector: 'pc-recipe-reviews',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe,
    RouterLink,
    PcAvatarComponent,
    PcButtonComponent,
    PcNoticeComponent,
    PcRatingComponent,
    PcRuledListComponent,
    PcTopicCardComponent,
  ],
  templateUrl: './recipe-reviews.component.html',
  styleUrl: './recipe-reviews.component.scss',
})
export class RecipeReviewsComponent {
  readonly recipeId = input.required<string>();
  /** What the page was rendered with, or null when Community did not answer. */
  readonly read = input.required<RecipeReviews | null>();

  private readonly api = inject(ReviewsApiService);

  /** The pages read in the browser since, in order; the first page is always the server's. */
  private readonly more = signal<readonly Review[]>([]);
  private readonly cursor = signal<string | null>(null);
  private readonly started = signal(false);

  protected readonly loading = signal(false);
  protected readonly failed = signal(false);

  protected readonly rating = computed(() => this.read()?.rating ?? null);
  protected readonly ratingWords = computed(() => {
    const figures = this.rating();
    return figures === null ? '' : ratingWords(figures.average, figures.ratingCount);
  });

  protected readonly reviews = computed(() => [...(this.read()?.reviews ?? []), ...this.more()]);

  /** Whether there is another page: the server's cursor until the page has read one of its own. */
  protected readonly nextCursor = computed(() => (this.started() ? this.cursor() : (this.read()?.nextCursor ?? null)));

  protected async showMore(): Promise<void> {
    const from = this.nextCursor();
    if (from === null || this.loading()) return;

    this.loading.set(true);
    this.failed.set(false);

    const answer = await this.api.getReviews(this.recipeId(), from);

    this.loading.set(false);

    if (!answer.ok) {
      this.failed.set(true);
      return;
    }

    this.started.set(true);
    this.more.update((held) => [...held, ...answer.value.reviews]);
    this.cursor.set(answer.value.nextCursor);
  }
}
