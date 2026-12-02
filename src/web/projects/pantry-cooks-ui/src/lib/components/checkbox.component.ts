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
 * participation are the browser's, not this component's.
 *
 * Checked reads as a glyph rather than as a colour — the fill is reinforcement, not the signal — and one set of
 * markup serves both themes, with every value a `--pc-*` token.
 *
 * The label is `--pc-font-size-sm`, the size of a form control. A surface read from further away sets
 * `--pc-checkbox-font-size` on the host to a type token; the box and the 44px target do not change.
 */
@Component({
  selector: 'pc-checkbox',
  standalone: true,
  template: `<label [attr.for]="resolvedId()">
    <input
      type="checkbox"
      [id]="resolvedId()"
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
      :host([data-disabled]) label {
        cursor: not-allowed;
      }
    `,
  ],
  host: { '[attr.data-disabled]': 'disabled() || null' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcCheckboxComponent {
  readonly label = input.required<string>();
  readonly checked = model(false);
  readonly disabled = input(false);

  /** Given only when something outside needs to name this control; otherwise one is generated. */
  readonly inputId = input('');

  /** Allocated once per instance, so the id is stable however often the template renders. */
  private readonly fallbackId = `pc-checkbox-${++nextId}`;

  protected readonly resolvedId = computed(() => this.inputId() || this.fallbackId);

  protected onToggle(event: Event): void {
    this.checked.set((event.target as HTMLInputElement).checked);
  }
}
