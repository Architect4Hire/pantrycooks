import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { PcCheckRowComponent, PcRuledListComponent } from '@pantry-cooks/ui';

import { CheckOff } from '../../core/cooking/check-off';
import { RecipeLine } from '../../models/recipe.models';
import { scaledAmountWords, scaledNoteWords } from '../../public/recipe/recipe-words';

/**
 * A recipe's ingredient lines to tick off while prepping (RP.2.5, CK-05): a ruled list of `pc-check-row`s, each line
 * as the read asked for it — the server's scaled or converted amount as the row's quantity, the rest of the author's
 * words as its label, and what the server noted about it beside — or the author's own text.
 *
 * The checks are {@link CheckOff}'s, shared by every list of the same recipe in the tab — the recipe page, cook mode's
 * step and its drawer — and never sent anywhere. The server renders every line unchecked.
 *
 * `idPrefix` keeps each list's checkbox ids apart where one line appears twice on a page (cook mode's step and its
 * drawer).
 */
@Component({
  selector: 'pc-ingredient-checklist',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PcCheckRowComponent, PcRuledListComponent],
  templateUrl: './ingredient-checklist.component.html',
  styleUrl: './ingredient-checklist.component.scss',
})
export class IngredientChecklistComponent {
  private readonly checkOff = inject(CheckOff);

  readonly recipeId = input.required<string>();
  readonly lines = input.required<readonly RecipeLine[]>();
  readonly idPrefix = input('ingredient');
  /** What a line left as written says, in this read's terms ("not scaled: adjust it for 2 servings"). */
  readonly leftAloneWords = input('');

  protected readonly rows = computed(() =>
    this.lines().map((line) => {
      const scaled = line.scaled?.state === 'scaled' ? line.scaled : null;
      const notes = scaled
        ? scaledNoteWords(scaled)
        : line.scaled?.state === 'not-scaled' && this.leftAloneWords()
          ? [this.leftAloneWords()]
          : [];
      return {
        id: line.id,
        quantity: scaled ? scaledAmountWords(scaled) : '',
        label: scaled ? (scaled.rest ?? line.text) : line.text,
        notes,
      };
    }),
  );

  protected checked(lineId: string): boolean {
    return this.checkOff.isChecked(this.recipeId(), lineId);
  }

  protected set(lineId: string, checked: boolean): void {
    this.checkOff.set(this.recipeId(), lineId, checked);
  }
}
