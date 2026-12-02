import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * A search card's compact pantry match: "You have 9 of 12" and "3 to buy" over a thin bar.
 *
 * **The server's figures.** `have`, `need` and `toBuy` are what Household's pantry match returned for this
 * recipe (`.claude/rules/pantry.md`); the component prints them and never derives one from another. The bar's
 * length is the two figures drawn, not a decision.
 *
 * **Good is basil, everything else neutral.** At 75% or more of the ingredients in hand the bar draws basil, the
 * "have" colour; below it the bar is neutral, so a card never shouts "missing" at someone browsing. The words carry
 * the figures either way, and the bar is a `progressbar` named with the same sentence.
 */
@Component({
  selector: 'pc-match-bar',
  standalone: true,
  host: { '[attr.data-good]': 'good() ? "" : null' },
  templateUrl: './match-bar.component.html',
  styleUrl: './match-bar.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcMatchBarComponent {
  /** Ingredients the household has, as the server counted them. */
  readonly have = input.required<number>();
  /** Ingredients the recipe needs, as the server counted them. */
  readonly need = input.required<number>();
  /** Lines the household would have to buy, as the server counted them. */
  readonly toBuy = input.required<number>();

  protected readonly fraction = computed(() => drawnFraction(this.have(), this.need()));
  protected readonly good = computed(() => this.fraction() >= 0.75);
  protected readonly sentence = computed(() => `You have ${this.have()} of ${this.need()} ingredients`);
}

/** How much of a bar to draw for two of the server's figures. Presentation only: clamped, and empty for no need. */
export function drawnFraction(have: number, need: number): number {
  return need > 0 ? Math.min(1, Math.max(0, have / need)) : 0;
}
