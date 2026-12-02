import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

import { drawnFraction } from './match-bar.component';
import { PcPantryStatusComponent } from './pantry-status.component';

/**
 * The recipe page's pantry banner: "You have 9 of 12 ingredients", a labelled bar, the missing and running-low
 * lines in words, and one projected action — "Add 3 missing to list".
 *
 * **The server's figures and lines.** `have`, `need`, `missing` and `low` are what Household's pantry match returned
 * for this recipe version (`.claude/rules/pantry.md`). Nothing here counts, compares or subtracts; the action's count
 * is the consumer's text, from the same response.
 *
 * **Personal, so never server-rendered with data.** It belongs to a signed-in household. On a public page the
 * consumer renders it only after the browser has hydrated the household's match from the BFF
 * (`.claude/rules/seo-ssr.md`); the server HTML holds a signed-out placeholder instead.
 *
 * **Words carry it.** The bar is a `progressbar` named "Ingredients in your pantry" with "9 of 12" as its value
 * text, and the missing and low lines are listed by name beside their status chips, so nothing rests on colour.
 */
@Component({
  selector: 'pc-pantry-match',
  standalone: true,
  imports: [PcPantryStatusComponent],
  templateUrl: './pantry-match.component.html',
  styleUrl: './pantry-match.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcPantryMatchComponent {
  /** Ingredients the household has, as the server counted them. */
  readonly have = input.required<number>();
  /** Ingredients the recipe needs, as the server counted them. */
  readonly need = input.required<number>();
  /** The names of the lines the household is missing, in the recipe's order. */
  readonly missing = input<readonly string[]>([]);
  /** The names of the lines the household is running low on, in the recipe's order. */
  readonly low = input<readonly string[]>([]);
  /** What the region is called for a screen reader. */
  readonly label = input('Pantry match');

  protected readonly fraction = computed(() => drawnFraction(this.have(), this.need()));
}
