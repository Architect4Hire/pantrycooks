import { ChangeDetectionStrategy, Component, afterNextRender, computed, inject, input, signal } from '@angular/core';
import {
  PcButtonComponent,
  PcIconComponent,
  PcMenuSelectComponent,
  PcMenuSelectOption,
  PcNoticeComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { RecipeBoxStore } from '../../core/recipe-box/recipe-box.store';
import { RecipeBoxApiService } from '../../services/recipe-box-api.service';
import { SessionService } from '../../services/session.service';
import { RecipeNoteComponent } from '../../shared/recipe-box/recipe-note.component';
import { SIGN_IN_HREF } from './kitchen-panel.component';

/** Where the account's whole box is, in the signed-in half. A full navigation: the other half of the site. */
const BOX_HREF = '/app/recipe-box';

/** What `folderId` null is called in the folder menu. */
const UNSORTED = 'unsorted';

/**
 * The recipe page's recipe-box card (RP.1.19, BR-03): save this recipe, shelve it, and write the private note on it.
 *
 * **Nothing personal on the server.** The server renders the signed-out prompt for every visitor, because it never
 * has the session (`.claude/rules/seo-ssr.md`), so the HTML a crawler and a cache see is the same for everyone. Once
 * the page is in the browser it asks the gateway who is signed in, and a signed-in cook gets the save control
 * instead — the same shape the pantry, plan and list panels use (`pc-kitchen-panel`).
 *
 * **The state is the server's.** Saved or not, which folder, whether there is a note: each is what the last answer
 * said, through `RecipeBoxStore`, so this card and a search card for the same recipe never disagree. Nothing is
 * assumed and then corrected.
 *
 * **Removing says what it costs.** The note is the save's, so taking the recipe out takes the note with it; the
 * card asks first when there is one to lose.
 */
@Component({
  selector: 'pc-recipe-box-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    PcButtonComponent,
    PcIconComponent,
    PcMenuSelectComponent,
    PcNoticeComponent,
    PcTopicCardComponent,
    RecipeNoteComponent,
  ],
  templateUrl: './recipe-box-panel.component.html',
  styleUrl: './recipe-box-panel.component.scss',
})
export class RecipeBoxPanelComponent {
  readonly recipeId = input.required<string>();
  readonly title = input.required<string>();

  protected readonly signInHref = SIGN_IN_HREF;
  protected readonly boxHref = BOX_HREF;

  private readonly api = inject(RecipeBoxApiService);
  private readonly session = inject(SessionService);

  protected readonly box = inject(RecipeBoxStore);

  protected readonly noteOpen = signal(false);
  protected readonly folders = signal<readonly PcMenuSelectOption[]>([]);
  protected readonly movingProblem = signal<string | null>(null);
  protected readonly confirmingRemoval = signal(false);

  protected readonly state = computed(() => this.box.state(this.recipeId()));
  protected readonly saved = computed(() => this.box.saved(this.recipeId()) === true);

  /**
   * Which of the card's three shapes to draw. One value rather than nested conditions, because each slot of
   * `pc-topic-card` is projected from its own block (NG8011): a signed-out visitor is asked to sign in, a signed-in
   * cook who has not saved it is offered the save, and one who has gets the shelf, the note and the removal.
   */
  protected readonly mode = computed<'signed-out' | 'not-saved' | 'saved'>(() =>
    !this.box.signedIn() ? 'signed-out' : this.saved() ? 'saved' : 'not-saved',
  );
  protected readonly busy = computed(() => this.box.busy(this.recipeId()));
  protected readonly hasNote = computed(() => this.state()?.hasNote === true);

  /** Which shelf it is on, as the menu's value: the unsorted answer is a word, because null is not one. */
  protected readonly folder = computed(() => this.state()?.folderId ?? UNSORTED);

  protected readonly folderName = computed(() => {
    const on = this.state()?.folderId;
    return this.folders().find((option) => option.value === on)?.label ?? null;
  });

  protected readonly problem = computed(() => this.movingProblem() ?? this.box.problem()?.title ?? null);

  constructor() {
    // Only in the browser, and only once: the server has no session to ask about.
    afterNextRender(async () => {
      await this.session.ensureChecked();
      await this.box.watch([this.recipeId()]);
      await this.readFolders();
    });
  }

  protected async toggle(): Promise<void> {
    if (this.saved()) {
      // Removing it removes the note with it, so a note is worth asking about first.
      if (this.hasNote() && !this.confirmingRemoval()) {
        this.confirmingRemoval.set(true);
        return;
      }

      this.confirmingRemoval.set(false);
    }

    this.movingProblem.set(null);
    await this.box.toggle(this.recipeId());
  }

  protected keepIt(): void {
    this.confirmingRemoval.set(false);
  }

  protected async shelve(value: string): Promise<void> {
    const folderId = value === UNSORTED ? null : value;
    if (folderId === (this.state()?.folderId ?? null)) return;

    this.movingProblem.set(null);
    const answer = await this.api.move(this.recipeId(), folderId);

    if (!answer.ok) {
      this.movingProblem.set(answer.problem.title);
      await this.readFolders();
      return;
    }

    this.box.remember([answer.value]);
  }

  protected noteWritten(): void {
    this.noteOpen.set(false);
    void this.box.watch([this.recipeId()]);
  }

  private async readFolders(): Promise<void> {
    if (!this.box.signedIn()) return;

    const answer = await this.api.getFolders();
    if (!answer.ok) return;

    this.folders.set([
      { value: UNSORTED, label: 'Unsorted' },
      ...answer.value.folders.map((shelf) => ({ value: shelf.id, label: shelf.name })),
    ]);
  }
}
