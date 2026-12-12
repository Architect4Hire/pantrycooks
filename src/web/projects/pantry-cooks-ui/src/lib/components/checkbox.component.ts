import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';

let nextId = 0;

/**
 * A labelled checkbox with a drawn control.
 *
 * It exists because an unstyled `<input type="checkbox">` cannot meet this design system's own rules. The
 * browser paints it from the inherited `color-scheme`, which `themes.scss` sets per theme — so in dark mode the
 * *unchecked* box is a dark filled square, indistinguishable at a glance from a checked one — and it renders at
 * 13×13 with no author focus treatment, well under the 44px target. Fixing any of that requires
 * `appearance: none`, after which every state has to be drawn anyway. Drawn once here, rather than in each
 * feature that needs a checkbox.
 *
 * The real input stays in the DOM, focusable and in the accessibility tree; it is only visually replaced by the
 * box beside it. So keyboard behaviour, the `checked` semantics a screen reader announces, and form
 * participation are the browser's, not this component's: with `name` and `value` a plain `GET` form submits it,
 * which is how a filters panel works with JavaScript off.
 *
 * Checked reads as a glyph rather than as a colour — the fill is reinforcement, not the signal — and one set of
 * markup serves both themes, with every value a `--pc-*` token.
 *
 * The label is `--pc-font-size-sm`, the size of a form control. A surface read from further away sets
 * `--pc-checkbox-font-size` on the host to a type token; the box and the 44px target do not change.
 *
 * **An optional figure.** `count` draws a number at the line's end — a filter's "how many recipes this would give" —
 * with `countLabel`'s noun read beside it, so it is never spoken as a bare number. The consumer formats the figure;
 * nothing is worked out here, and 0 is shown as readily as 182, because 0 is an answer.
 */
@Component({
  selector: 'pc-checkbox',
  standalone: true,
  template: `<label [attr.for]="resolvedId()">
    <input
      type="checkbox"
      [id]="resolvedId()"
      [attr.name]="name() || null"
      [attr.value]="value() || null"
      [checked]="checked()"
      [disabled]="disabled()"
      (change)="onToggle($event)"
    />
    <span class="box" aria-hidden="true">
      @if (checked()) {
        <span class="glyph">✓</span>
      }
    </span>
    <span class="text">{{ label() }}</span>
    @if (count() !== null) {
      <span class="count">
        <span aria-hidden="true">{{ count() }}</span>
        <!-- The leading space is deliberate: it is what parts the label from the figure in the accessible name. -->
        <span class="pc-sr-only">&#32;{{ countSaid() }}</span>
      </span>
    }
  </label>`,
  styles: [
    `
      :host {
        display: inline-block;
      }
      label {
        position: relative;
        display: inline-flex;
        align-items: center;
        gap: var(--pc-space-2);
        min-height: var(--pc-target-min);
        color: var(--pc-text);
        font-size: var(--pc-checkbox-font-size, var(--pc-font-size-sm));
        cursor: pointer;
      }
      /* Visually replaced, never removed: still focusable, still announced, still a checkbox to a form. */
      input {
        position: absolute;
        width: 1px;
        height: 1px;
        margin: 0;
        padding: 0;
        opacity: 0;
        pointer-events: none;
      }
      .box {
        display: grid;
        place-items: center;
        flex: 0 0 auto;
        width: 1.25rem;
        height: 1.25rem;
        border: 1px solid var(--pc-border-control);
        border-radius: var(--pc-radius-sm);
        background: var(--pc-surface);
        color: var(--pc-primary-ink);
        font-size: 0.75rem;
        line-height: 1;
      }
      input:checked + .box {
        border-color: var(--pc-primary);
        background: var(--pc-primary);
      }
      label:hover input:not(:disabled) + .box {
        border-color: var(--pc-primary);
      }
      /* The same ring global.scss gives every other focused control, moved onto the box the input now stands for. */
      input:focus-visible + .box {
        outline: 3px solid var(--pc-focus);
        outline-offset: 2px;
      }
      input:disabled + .box {
        border-color: var(--pc-border);
        background: var(--pc-surface-subtle);
        color: var(--pc-text-faint);
      }
      input:disabled ~ .text {
        color: var(--pc-text-muted);
      }
      /* The figure sits at the line's end, in the muted ink a secondary fact is drawn in, and never alone: the
         hidden words beside it are what a screen reader reads, so "182" is never spoken as a bare number. */
      .count {
        margin-left: auto;
        padding-left: var(--pc-space-2);
        color: var(--pc-text-muted);
        font-variant-numeric: tabular-nums;
      }
      input:disabled ~ .count {
        color: var(--pc-text-faint);
      }
      :host([data-disabled]) label {
        cursor: not-allowed;
      }
      /* A line that carries a figure takes the row, so the figure sits at its end rather than beside the words. */
      :host([data-count]) {
        display: block;
      }
      :host([data-count]) label {
        width: 100%;
      }
    `,
  ],
  host: { '[attr.data-disabled]': 'disabled() || null', '[attr.data-count]': 'count() === null ? null : ""' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcCheckboxComponent {
  readonly label = input.required<string>();
  readonly checked = model(false);
  readonly disabled = input(false);

  /** Given only when something outside needs to name this control; otherwise one is generated. */
  readonly inputId = input('');

  /**
   * The name and value a plain form submits this box under, for a page that must work with JavaScript off. Given
   * together or not at all; without them the box is a control the feature reads from `checked`, as before.
   */
  readonly name = input('');
  readonly value = input('');

  /**
   * A figure beside the label, already formatted by the consumer — "182", "1,204". Null shows none. The server's
   * number, never worked out here.
   */
  readonly count = input<string | null>(null);

  /**
   * The noun for one and for several, so the figure is read as "182 recipes" rather than as a stray "182". Shown to
   * no one; the digits alone are what the eye reads.
   */
  readonly countLabel = input<readonly [string, string]>(['result', 'results']);

  /** Allocated once per instance, so the id is stable however often the template renders. */
  private readonly fallbackId = `pc-checkbox-${++nextId}`;

  protected readonly resolvedId = computed(() => this.inputId() || this.fallbackId);

  protected readonly countSaid = computed(() => {
    const count = this.count();
    if (count === null) return '';
    const [one, many] = this.countLabel();

    // "1" is the only singular there can be: the consumer formats the figure, so its digits are all there is to read.
    return `${count} ${count === '1' ? one : many}`;
  });

  protected onToggle(event: Event): void {
    this.checked.set((event.target as HTMLInputElement).checked);
  }
}
