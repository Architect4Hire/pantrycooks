import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { PcButtonComponent, PcDrawerComponent, PcFieldComponent, PcNoticeComponent } from '@pantry-cooks/ui';

import { Problem } from '../../models/account.models';
import { RecipeBoxApiService } from '../../services/recipe-box-api.service';

/** As long a note as the server keeps (`RecipeBoxLimits.Note`). The server refuses a longer one; this says so first. */
export const MAX_NOTE = 2000;

/** The code the server refuses a write made from an older version with. */
const STALE = 'recipes.recipe_box_note.stale.conflict';

let nextId = 0;

/**
 * The private note on a saved recipe, in a drawer beside the page it is about (RP.1.19, BR-03) — which is what an
 * edit to the record on screen that is not part of the page's own form opens in (`.claude/rules/frontend.md`).
 *
 * Used by the recipe page's recipe-box panel and by the recipe box itself, so a note is written the same way from
 * either. It reads the note when it opens and writes it from the version it read: a write made from an older one is
 * refused, and the drawer says so and reads again rather than overwriting what another tab wrote.
 *
 * Escape, the scrim and the close control ask to close; typed words are never dropped without being offered back,
 * so an unsaved note asks before it goes (`.claude/rules/frontend.md`, "Data and errors").
 */
@Component({
  selector: 'pc-recipe-note',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PcButtonComponent, PcDrawerComponent, PcFieldComponent, PcNoticeComponent],
  templateUrl: './recipe-note.component.html',
  styleUrl: './recipe-note.component.scss',
})
export class RecipeNoteComponent {
  /** The saved recipe the note is about. */
  readonly recipeId = input.required<string>();
  /** Its title, so the drawer says which recipe this note is on. */
  readonly title = input.required<string>();
  readonly open = input(false);

  /** The note as it now stands, for the page that opened this to show without reading again. */
  readonly written = output<string | null>();
  readonly closeRequested = output<void>();

  /** The ceiling in the hint's own words, so the template needs no pipe. */
  protected readonly maxNoteLabel = MAX_NOTE.toLocaleString('en-US');

  /** The field's id, unique per instance: `pc-field` names the control by it. */
  protected readonly fieldId = `recipe-note-${nextId++}`;

  private readonly api = inject(RecipeBoxApiService);

  private readonly saved = signal<string>('');
  private readonly version = signal(0);

  protected readonly draft = signal<string>('');
  protected readonly reading = signal(false);
  protected readonly saving = signal(false);
  protected readonly problem = signal<Problem | null>(null);
  protected readonly confirmingDiscard = signal(false);

  protected readonly dirty = computed(() => this.draft().trim() !== this.saved().trim());
  protected readonly tooLong = computed(() => this.draft().trim().length > MAX_NOTE);
  protected readonly stale = computed(() => this.problem()?.code === STALE);

  protected readonly message = computed(() => {
    const problem = this.problem();
    if (!problem) return null;
    if (problem.code === STALE)
      return 'This note changed in another tab. The newest one is below; your words are kept.';
    return problem.fieldErrors['text']?.[0] ?? problem.title;
  });

  constructor() {
    // Read when it opens, not when the page renders: a note nobody asked for is a request nobody needed.
    effect(() => {
      if (this.open()) void this.read();
    });
  }

  protected typed(value: string): void {
    this.draft.set(value);
    this.confirmingDiscard.set(false);
  }

  /** Escape, the scrim and the close control. Typed words are offered back before they go. */
  protected askToClose(): void {
    if (this.dirty()) {
      this.confirmingDiscard.set(true);
      return;
    }

    this.close();
  }

  protected discard(): void {
    this.draft.set(this.saved());
    this.close();
  }

  protected keepEditing(): void {
    this.confirmingDiscard.set(false);
  }

  protected async save(): Promise<void> {
    if (this.saving() || this.tooLong()) return;

    this.saving.set(true);
    this.problem.set(null);

    const answer = await this.api.writeNote(this.recipeId(), this.version(), this.draft().trim());
    this.saving.set(false);

    if (!answer.ok) {
      this.problem.set(answer.problem);

      // Another tab wrote first: show what it wrote beside what was typed here, and let the cook decide.
      if (answer.problem.code === STALE) await this.read(true);
      return;
    }

    this.saved.set(answer.value.text ?? '');
    this.draft.set(answer.value.text ?? '');
    this.version.set(answer.value.version);
    this.written.emit(answer.value.text);
    this.close();
  }

  private close(): void {
    this.confirmingDiscard.set(false);
    this.problem.set(null);
    this.closeRequested.emit();
  }

  private async read(keepDraft = false): Promise<void> {
    this.reading.set(true);
    const answer = await this.api.getNote(this.recipeId());
    this.reading.set(false);

    if (!answer.ok) {
      this.problem.set(answer.problem);
      return;
    }

    this.saved.set(answer.value.text ?? '');
    this.version.set(answer.value.version);
    if (!keepDraft) this.draft.set(answer.value.text ?? '');
  }
}
