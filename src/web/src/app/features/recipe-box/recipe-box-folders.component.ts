import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import {
  PcButtonComponent,
  PcDrawerComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcRuledListComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../models/account.models';
import { RecipeBoxFolder } from '../../models/recipe-box.models';
import { RecipeBoxApiService } from '../../services/recipe-box-api.service';

/** As long a folder name as the server keeps (`RecipeBoxLimits.FolderName`). */
export const MAX_FOLDER_NAME = 60;

/**
 * The recipe box's folders, in a drawer beside the box (RP.1.19, BR-03): make one, rename one, delete one.
 *
 * **Deleting a folder never deletes a recipe.** Every save on it becomes unsorted, which the drawer says before it
 * asks. The counts beside each name are the server's.
 */
@Component({
  selector: 'pc-recipe-box-folders',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PcButtonComponent, PcDrawerComponent, PcFieldComponent, PcNoticeComponent, PcRuledListComponent],
  templateUrl: './recipe-box-folders.component.html',
  styleUrl: './recipe-box-folders.component.scss',
})
export class RecipeBoxFoldersComponent {
  readonly open = input(false);
  readonly folders = input.required<readonly RecipeBoxFolder[]>();

  /** Something changed, so the page reads its folders and its list again. */
  readonly changed = output<void>();
  readonly closeRequested = output<void>();

  protected readonly maxName = MAX_FOLDER_NAME;

  private readonly api = inject(RecipeBoxApiService);

  protected readonly newName = signal('');
  protected readonly renaming = signal<string | null>(null);
  protected readonly renamedTo = signal('');
  protected readonly deleting = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly problem = signal<Problem | null>(null);

  protected readonly message = computed(() => {
    const problem = this.problem();
    if (!problem) return null;
    return problem.fieldErrors['name']?.[0] ?? problem.title;
  });

  protected async create(): Promise<void> {
    const name = this.newName().trim();
    if (name === '' || this.busy()) return;

    await this.run(
      () => this.api.createFolder(name),
      () => this.newName.set(''),
    );
  }

  protected startRename(folder: RecipeBoxFolder): void {
    this.problem.set(null);
    this.deleting.set(null);
    this.renaming.set(folder.id);
    this.renamedTo.set(folder.name);
  }

  protected cancelRename(): void {
    this.renaming.set(null);
    this.problem.set(null);
  }

  protected async rename(folder: RecipeBoxFolder): Promise<void> {
    const name = this.renamedTo().trim();
    if (name === '' || this.busy()) return;

    await this.run(
      () => this.api.renameFolder(folder.id, folder.version, name),
      () => this.renaming.set(null),
    );
  }

  protected askToDelete(folder: RecipeBoxFolder): void {
    this.problem.set(null);
    this.renaming.set(null);
    this.deleting.set(folder.id);
  }

  protected keepIt(): void {
    this.deleting.set(null);
  }

  protected async remove(folder: RecipeBoxFolder): Promise<void> {
    await this.run(
      () => this.api.deleteFolder(folder.id),
      () => this.deleting.set(null),
    );
  }

  /** One write, with its busy state, its refusal and the page's reload. */
  private async run(write: () => Promise<{ ok: boolean; problem?: Problem }>, done: () => void): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);

    const answer = (await write()) as { ok: boolean; problem?: Problem };
    this.busy.set(false);

    if (!answer.ok) {
      this.problem.set(answer.problem ?? null);
      return;
    }

    done();
    this.changed.emit();
  }
}
