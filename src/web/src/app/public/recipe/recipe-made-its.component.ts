import { afterNextRender, computed, inject, input, signal, ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  PcAvatarComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCardGridComponent,
  PcLightboxComponent,
  PcNoticeComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { MadeIt, MadeItPicture, RecipeMadeIts } from '../../models/made-it.models';
import { MadeItsApiService } from '../../services/made-its-api.service';
import { SessionService } from '../../services/session.service';
import { RecipePictureComponent } from './recipe-picture.component';
import { madeItWords, madeOnWords } from './recipe-words';

/**
 * What other cooks made (CM-04, RP.3.8): how many have made this recipe, and the photographs and notes a moderator
 * has passed.
 *
 * **In the server HTML.** The gallery is read when the page renders, so it is there with JavaScript off
 * (`.claude/rules/seo-ssr.md`). "Show more" reads the next page in the browser; without script, the first page is
 * what there is.
 *
 * **The count and the gallery say different things, and the card says both.** A check-in counts the moment it is
 * written and what it shows waits for a person (PC-336), so a recipe may honestly read "12 cooks have made this" with
 * three cards under it. Neither figure stands for the other, and the browser works out neither.
 *
 * **Published content only, and a name only where the cook published a profile** (CM-08, RP.3.9). A check-in waiting
 * for a moderator is nobody's business but its author's; a published card carries the cook's name and links to their
 * profile when they have one, and is otherwise its day, its note and its photographs.
 */
@Component({
  selector: 'pc-recipe-made-its',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcAvatarComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCardGridComponent,
    PcLightboxComponent,
    PcNoticeComponent,
    PcTopicCardComponent,
    RecipePictureComponent,
  ],
  templateUrl: './recipe-made-its.component.html',
  styleUrl: './recipe-made-its.component.scss',
})
export class RecipeMadeItsComponent {
  readonly recipeId = input.required<string>();
  /** What the page was rendered with, or null when Community did not answer. */
  readonly read = input.required<RecipeMadeIts | null>();

  private readonly api = inject(MadeItsApiService);
  private readonly session = inject(SessionService);

  /** The pages read in the browser since, in order; the first page is always the server's. */
  private readonly more = signal<readonly MadeIt[]>([]);
  private readonly cursor = signal<string | null>(null);
  private readonly started = signal(false);

  /**
   * The same first page, read again in the browser for a signed-in visitor (CM-13, RP.3.10).
   *
   * **Why there are two reads.** The server renders this page without a session, which is what keeps a public page
   * identical for every visitor and cacheable at a shared layer (`.claude/rules/gateway.md`); a block is a reader's
   * own setting, so the server cannot apply it while it renders. The browser asks again once it knows there is a
   * session, and that answer — which has the block applied — replaces the server's list. A signed-out visitor, a
   * crawler and the server HTML all read the public page, as they did before.
   *
   * Only before "Show more" has been pressed: replacing page one under pages already read would show a row twice.
   */
  private readonly reread = signal<RecipeMadeIts | null>(null);

  protected readonly loading = signal(false);
  protected readonly failed = signal(false);

  /** The picture shown large, or null. One at a time: `pc-lightbox` knows one picture. */
  protected readonly enlarged = signal<{ readonly picture: MadeItPicture; readonly madeOn: string } | null>(null);

  /** A day written as a date, in UTC in both renders, so a cook east of UTC is not told the wrong day. */
  protected readonly madeOnWords = madeOnWords;

  /** The server's page, or the browser's own read of it where one has landed. */
  private readonly page = computed(() => this.reread() ?? this.read());

  protected readonly figures = computed(() => this.page()?.figures ?? null);
  protected readonly countWords = computed(() => madeItWords(this.figures()?.madeItCount ?? 0));

  protected readonly madeIts = computed(() => [...(this.page()?.madeIts ?? []), ...this.more()]);

  /** Whether there is another page: the server's cursor until the page has read one of its own. */
  protected readonly nextCursor = computed(() => (this.started() ? this.cursor() : (this.page()?.nextCursor ?? null)));

  constructor() {
    // Only in the browser, and only once: the server has no session to ask about.
    afterNextRender(async () => {
      await this.session.ensureChecked();
      if (this.session.session().status !== 'signed-in' || this.started()) return;

      const answer = await this.api.getMadeIts(this.recipeId());
      if (!answer.ok || this.started()) return;

      this.reread.set(answer.value);
    });
  }

  /**
   * Whether the count is larger than the gallery, so the card says why rather than reading as a gallery that lost
   * cards: the rest are bare check-ins, or are still with the moderators.
   */
  protected readonly someNotShown = computed(() => {
    const figures = this.figures();
    return figures !== null && figures.madeItCount > figures.galleryCount;
  });

  protected show(madeIt: MadeIt, picture: MadeItPicture): void {
    this.enlarged.set({ picture, madeOn: madeIt.madeOn });
  }

  protected async showMore(): Promise<void> {
    const from = this.nextCursor();
    if (from === null || this.loading()) return;

    this.loading.set(true);
    this.failed.set(false);

    const answer = await this.api.getMadeIts(this.recipeId(), from);

    this.loading.set(false);

    if (!answer.ok) {
      this.failed.set(true);
      return;
    }

    this.started.set(true);
    this.more.update((held) => [...held, ...answer.value.madeIts]);
    this.cursor.set(answer.value.nextCursor);
  }
}
