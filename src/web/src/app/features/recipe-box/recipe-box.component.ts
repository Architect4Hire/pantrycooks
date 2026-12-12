import { DOCUMENT, NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import {
  PcBadgeComponent,
  PcButtonComponent,
  PcCardGridComponent,
  PcChipComponent,
  PcChipGroupComponent,
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcFieldComponent,
  PcListShellComponent,
  PcListShellState,
  PcMediaCardComponent,
  PcMenuSelectComponent,
  PcMenuSelectOption,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcRecipeCardComponent,
  PcToolbarComponent,
} from '@pantry-cooks/ui';

import { RecipeBoxStore } from '../../core/recipe-box/recipe-box.store';
import { Problem } from '../../models/account.models';
import { RecipeBoxEntry, RecipeBoxFolder, UNSORTED } from '../../models/recipe-box.models';
import { RecipeBoxApiService } from '../../services/recipe-box-api.service';
import { RecipeNoteComponent } from '../../shared/recipe-box/recipe-note.component';
import { RecipeBoxFoldersComponent } from './recipe-box-folders.component';
import { DIFFICULTY_WORDS, minutesWords } from '../../public/recipe/recipe-words';
import { RecipePictureComponent } from '../../public/recipe/recipe-picture.component';

/** What the folder filter is set to: every save, the ones on no folder, or one folder's id. */
type Shelf = 'all' | typeof UNSORTED | string;

/**
 * The account's recipe box (RP.1.19, BR-03), a **library**: the head, a row of folder chips with the server's
 * counts, and the saves newest first as a grid of recipe cards with "Load more".
 *
 * A recipe that can no longer be read keeps its place, named by the title it was saved under and saying so — with
 * its note, which is the account's own and outlives the recipe (`.claude/rules/recipes.md`). Removing a save removes
 * its note, so the card asks before it does.
 *
 * Folders are managed in a drawer, and the note in one: an edit to the record on screen that is not part of the
 * page's own form opens in a drawer (`.claude/rules/frontend.md`).
 */
@Component({
  selector: 'pc-recipe-box',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    NgTemplateOutlet,
    PcBadgeComponent,
    PcButtonComponent,
    PcCardGridComponent,
    PcChipComponent,
    PcChipGroupComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcListShellComponent,
    PcMediaCardComponent,
    PcMenuSelectComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcRecipeCardComponent,
    PcToolbarComponent,
    RecipeNoteComponent,
    RecipeBoxFoldersComponent,
    RecipePictureComponent,
  ],
  templateUrl: './recipe-box.component.html',
  styleUrl: './recipe-box.component.scss',
})
export class RecipeBoxComponent {
  protected readonly minutesWords = minutesWords;
  protected readonly difficultyWords = DIFFICULTY_WORDS;
  protected readonly unsorted = UNSORTED;

  private readonly api = inject(RecipeBoxApiService);
  private readonly document = inject(DOCUMENT);
  private readonly box = inject(RecipeBoxStore);

  protected readonly shelf = signal<Shelf>('all');
  protected readonly entries = signal<readonly RecipeBoxEntry[]>([]);
  protected readonly folders = signal<readonly RecipeBoxFolder[]>([]);
  protected readonly unsortedCount = signal(0);
  protected readonly savedCount = signal(0);
  protected readonly nextCursor = signal<string | null>(null);

  protected readonly state = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);
  protected readonly loadingMore = signal(false);
  protected readonly actionProblem = signal<Problem | null>(null);
  protected readonly summary = signal('');

  protected readonly foldersOpen = signal(false);
  protected readonly noteFor = signal<RecipeBoxEntry | null>(null);
  protected readonly removing = signal<string | null>(null);
  protected readonly working = signal<ReadonlySet<string>>(new Set());

  /** The folder menu each card offers: every shelf there is, and "Unsorted" to take it off one. */
  protected readonly folderOptions = computed<readonly PcMenuSelectOption[]>(() => [
    { value: UNSORTED, label: 'Unsorted' },
    ...this.folders().map((folder) => ({ value: folder.id, label: folder.name })),
  ]);

  protected readonly filtered = computed(() => this.shelf() !== 'all');

  protected readonly errorMessage = computed(() => this.problem()?.title ?? 'Your recipe box could not be loaded.');

  /** Newest request wins: an answer to a filter the cook has since changed is dropped. */
  private generation = 0;

  constructor() {
    void this.load();
    void this.readFolders();
  }

  protected busy(recipeId: string): boolean {
    return this.working().has(recipeId);
  }

  protected folderOf(entry: RecipeBoxEntry): string {
    return entry.folderId ?? UNSORTED;
  }

  protected show(shelf: Shelf): void {
    if (this.shelf() === shelf) return;
    this.shelf.set(shelf);
    void this.load();
  }

  protected async load(): Promise<void> {
    const generation = ++this.generation;
    this.state.set('loading');
    this.problem.set(null);
    this.actionProblem.set(null);

    const page = await this.api.getBox(this.shelf() === 'all' ? null : this.shelf(), null);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.problem.set(page.problem);
      this.state.set('error');
      return;
    }

    this.entries.set(page.value.items);
    this.nextCursor.set(page.value.nextCursor);
    this.box.remember(page.value.items);
    this.state.set(page.value.items.length === 0 ? 'empty' : 'ready');
    this.summarise();
  }

  protected async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor || this.loadingMore()) return;
    const generation = this.generation;
    const firstNew = this.entries().length;

    this.loadingMore.set(true);
    const page = await this.api.getBox(this.shelf() === 'all' ? null : this.shelf(), cursor);
    this.loadingMore.set(false);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.actionProblem.set(page.problem);
      return;
    }

    this.entries.update((entries) => [...entries, ...page.value.items]);
    this.nextCursor.set(page.value.nextCursor);
    this.box.remember(page.value.items);
    this.summarise();

    // The first new card's title takes focus, so the cook carries on reading where the list grew.
    queueMicrotask(() => this.document.querySelectorAll<HTMLElement>('[data-entry-title]')[firstNew]?.focus());
  }

  protected async shelve(entry: RecipeBoxEntry, value: string): Promise<void> {
    const folderId = value === UNSORTED ? null : value;
    if (folderId === entry.folderId) return;

    this.mark(entry.recipeId, true);
    this.actionProblem.set(null);
    const answer = await this.api.move(entry.recipeId, folderId);
    this.mark(entry.recipeId, false);

    if (!answer.ok) {
      this.actionProblem.set(answer.problem);
      return;
    }

    this.replace(answer.value);
    this.box.remember([answer.value]);
    await this.readFolders();

    // A save moved out of the folder being shown leaves it, so the list it is in stays true.
    if (this.filtered()) await this.load();
  }

  protected askToRemove(entry: RecipeBoxEntry): void {
    this.removing.set(entry.recipeId);
  }

  protected keepIt(): void {
    this.removing.set(null);
  }

  protected async remove(entry: RecipeBoxEntry): Promise<void> {
    this.mark(entry.recipeId, true);
    this.actionProblem.set(null);
    const answer = await this.api.unsave(entry.recipeId);
    this.mark(entry.recipeId, false);
    this.removing.set(null);

    if (!answer.ok) {
      this.actionProblem.set(answer.problem);
      return;
    }

    this.box.forget(entry.recipeId);
    this.entries.update((entries) => entries.filter((kept) => kept.recipeId !== entry.recipeId));
    if (this.entries().length === 0) this.state.set('empty');
    this.summarise();
    await this.readFolders();
  }

  protected noteWritten(text: string | null): void {
    const open = this.noteFor();
    if (open) this.replace({ ...open, note: text });
    this.noteFor.set(null);
  }

  protected async foldersChanged(): Promise<void> {
    await this.readFolders();
    await this.load();
  }

  private async readFolders(): Promise<void> {
    const answer = await this.api.getFolders();
    if (!answer.ok) return;

    this.folders.set(answer.value.folders);
    this.unsortedCount.set(answer.value.unsortedCount);
    this.savedCount.set(answer.value.savedCount);

    // A folder that has gone cannot stay selected.
    const shelf = this.shelf();
    if (shelf !== 'all' && shelf !== UNSORTED && !answer.value.folders.some((folder) => folder.id === shelf)) {
      this.shelf.set('all');
    }
  }

  private replace(entry: RecipeBoxEntry): void {
    this.entries.update((entries) => entries.map((kept) => (kept.recipeId === entry.recipeId ? entry : kept)));
  }

  private mark(recipeId: string, busy: boolean): void {
    const next = new Set(this.working());
    if (busy) next.add(recipeId);
    else next.delete(recipeId);
    this.working.set(next);
  }

  private summarise(): void {
    const count = this.entries().length;
    const noun = count === 1 ? 'recipe' : 'recipes';
    this.summary.set(this.nextCursor() ? `Showing the first ${count} ${noun}.` : `Showing ${count} ${noun}.`);
  }
}
