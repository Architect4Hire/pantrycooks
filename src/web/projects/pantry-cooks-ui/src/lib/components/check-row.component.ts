import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';

let nextId = 0;

/**
 * One line to tick off: an ingredient while prepping, an item on a shopping list.
 *
 * **A checkbox, drawn.** The real `<input type="checkbox">` stays in the DOM, focusable and announced, and is drawn
 * over by a box with a tick — the same treatment as `PcCheckboxComponent`, for the same reason: the native box
 * follows `color-scheme` and reads as checked in the dark theme. The whole line is its label, 44px tall.
 *
 * **Checked is struck through, dimmed and still read.** The quantity and the words are struck and muted so the
 * eye moves past them, but nothing is hidden: a screen reader hears "1 knob fresh ginger, checkbox, checked".
 *
 * **Quantity and status are the server's.** `quantity` is the display text the server formatted for this line
 * (`.claude/rules/api-contract.md`, "Quantities"); a trailing status — a projected `pc-pantry-status`, or any text —
 * goes in `[pcCheckRowStatus]` and sits outside the label so it is not read as part of the item's name.
 */
@Component({
  selector: 'pc-check-row',
  standalone: true,
  host: { '[attr.data-checked]': 'checked() || null', '[attr.data-disabled]': 'disabled() || null' },
  templateUrl: './check-row.component.html',
  styleUrl: './check-row.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcCheckRowComponent {
  /** The item's words ("fresh ginger, grated"). */
  readonly label = input.required<string>();
  /** The server's display amount for this line ("1 tbsp"). Shown before the words. */
  readonly quantity = input('');
  /** Ticked or not; two-way. */
  readonly checked = model(false);
  readonly disabled = input(false);
  /** Given only when something outside needs to name this control; otherwise one is generated. */
  readonly inputId = input('');

  private readonly fallbackId = `pc-check-row-${++nextId}`;
  protected readonly resolvedId = computed(() => this.inputId() || this.fallbackId);

  protected onToggle(event: Event): void {
    this.checked.set((event.target as HTMLInputElement).checked);
  }
}
