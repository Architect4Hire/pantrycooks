import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';

let nextId = 0;

/**
 * Stars: a recipe's rating as a read-out, or an account's own rating as an input.
 *
 * **Read-out.** `mode="display"` (the default) is one `role="img"` named "4.8 out of 5", with the stars drawn by
 * clipping a full row to the figure. The figure is the server's aggregate; the count beside it ("1,240 ratings") is the
 * consumer's text, so it can be a link to the reviews.
 *
 * **Input.** `mode="input"` is a real radio group in a `fieldset` named by `label`: one radio per star, each named
 * "3 stars", so the arrow keys, Space and a screen reader's radio semantics are the browser's. The chosen value is a
 * two-way `model`; saving it (one rating per account per recipe) is the feature's.
 *
 * **Amber, edged.** Filled stars are `--pc-rating` (amber) outlined in `--pc-amber-text`; empty stars are outlined in
 * `--pc-border-control`, so the count of filled stars reads at 3:1 against the page whichever theme is on.
 */
@Component({
  selector: 'pc-rating',
  standalone: true,
  host: { '[attr.data-mode]': 'mode()' },
  templateUrl: './rating.component.html',
  styleUrl: './rating.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcRatingComponent {
  readonly mode = input<'display' | 'input'>('display');
  /** The rating: the server's average for a read-out, the account's own for an input (two-way). */
  readonly value = model(0);
  readonly max = input(5);
  /** The input's question ("Your rating"). The read-out is named by its figure. */
  readonly label = input('Your rating');

  protected readonly name = `pc-rating-${++nextId}`;
  protected readonly stars = computed(() => Array.from({ length: this.max() }, (_, i) => i + 1));
  protected readonly readout = computed(() => `${formatRating(this.value())} out of ${this.max()}`);
  protected readonly fill = computed(() =>
    this.max() > 0 ? Math.min(100, Math.max(0, (this.value() / this.max()) * 100)) : 0,
  );

  protected choose(star: number): void {
    this.value.set(star);
  }
}

/** One decimal, dropped when it is zero: 4.8, 5. */
function formatRating(value: number): string {
  return Number.isInteger(value) ? String(value) : value.toFixed(1);
}
