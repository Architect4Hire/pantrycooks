import { ChangeDetectionStrategy, Component, afterNextRender, computed, inject, input, signal } from '@angular/core';
import {
  PcButtonComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcRatingComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { MyReview } from '../../models/review.models';
import { ReviewsApiService } from '../../services/reviews-api.service';
import { SessionService } from '../../services/session.service';
import { SIGN_IN_HREF } from './kitchen-panel.component';

/** The longest review Community takes, so the field says so before the server has to. */
export const MAX_REVIEW_LENGTH = 4000;

/**
 * The recipe page's "Your rating" card (CM-03, RP.3.7): rate it, and say how it went.
 *
 * **Nothing personal on the server.** The server renders the signed-out prompt for every visitor, because it never
 * has the session (`.claude/rules/seo-ssr.md`), so the HTML a crawler and a shared cache see is the same for
 * everyone. Once the page is in the browser it asks the gateway who is signed in and reads this account's own
 * rating.
 *
 * **The stars land; the words wait.** A rating is in the recipe's average as soon as it is written, and its words go
 * to a moderator first — which this card says, in the server's own state, rather than guessing. The words a
 * moderator already passed stay on the page while an edit waits.
 */
@Component({
  selector: 'pc-your-rating-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PcButtonComponent, PcFieldComponent, PcNoticeComponent, PcRatingComponent, PcTopicCardComponent],
  templateUrl: './your-rating-panel.component.html',
  styleUrl: './your-rating-panel.component.scss',
})
export class YourRatingPanelComponent {
  readonly recipeId = input.required<string>();

  private readonly api = inject(ReviewsApiService);
  private readonly session = inject(SessionService);

  protected readonly signInHref = SIGN_IN_HREF;
  protected readonly maxLength = MAX_REVIEW_LENGTH;

  /** What the server last said about this account's rating, or null before it has answered. */
  protected readonly mine = signal<MyReview | null>(null);
  protected readonly stars = signal(0);
  protected readonly words = signal('');
  protected readonly saving = signal(false);
  protected readonly problem = signal<string | null>(null);
  protected readonly saved = signal(false);

  protected readonly signedIn = computed(() => this.session.session().status === 'signed-in');

  /** The state the server says this account's words are in; nothing is assumed and then corrected. */
  protected readonly bodyState = computed(() => this.mine()?.bodyState ?? 'none');
  protected readonly reason = computed(() => this.mine()?.reason ?? null);
  protected readonly rated = computed(() => (this.mine()?.stars ?? null) !== null);
  protected readonly canSave = computed(() => this.stars() >= 1 && !this.saving());

  constructor() {
    // Only in the browser, and only once: the server has no session to ask about.
    afterNextRender(async () => {
      await this.session.ensureChecked();
      if (!this.signedIn()) return;

      const answer = await this.api.getMyReview(this.recipeId());
      if (!answer.ok) return;

      this.remember(answer.value);
    });
  }

  protected async save(): Promise<void> {
    if (!this.canSave()) return;

    this.saving.set(true);
    this.problem.set(null);
    this.saved.set(false);

    const written = this.words().trim();
    const answer = await this.api.writeMyReview(this.recipeId(), this.stars(), written.length === 0 ? null : written);

    this.saving.set(false);

    if (!answer.ok) {
      this.problem.set(answer.problem.title);
      return;
    }

    this.remember(answer.value);
    this.saved.set(true);
  }

  private remember(mine: MyReview): void {
    this.mine.set(mine);
    this.stars.set(mine.stars ?? 0);
    this.words.set(mine.body ?? '');
  }

  protected typed(event: Event): void {
    this.words.set((event.target as HTMLTextAreaElement).value);
  }
}
