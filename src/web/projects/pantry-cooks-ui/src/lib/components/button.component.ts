import { ChangeDetectionStrategy, Component, input } from '@angular/core';

import { PcSpinnerComponent } from './spinner.component';

export type PcButtonVariant = 'primary' | 'secondary' | 'ghost' | 'text' | 'danger';
export type PcButtonSize = 'sm' | 'md' | 'lg';

@Component({
  selector: 'button[pcButton], a[pcButton]',
  standalone: true,
  imports: [PcSpinnerComponent],
  template: `@if (busy()) {
      <pc-spinner />
    }
    <ng-content />`,
  host: {
    '[class]': "'pc-button pc-button--' + variant() + ' pc-button--' + size()",
    '[class.pc-button--full]': 'fullWidth()',
    '[attr.aria-busy]': "busy() ? 'true' : null",
  },
  styles: [
    `
      :host {
        border: 1px solid transparent;
        border-radius: var(--pc-radius-md);
        display: inline-flex;
        align-items: center;
        justify-content: center;
        gap: var(--pc-space-2);
        cursor: pointer;
        font-weight: 600;
        line-height: 1.2;
        letter-spacing: 0.005em;
        text-decoration: none;
        transition:
          transform var(--pc-duration-fast) var(--pc-ease),
          background var(--pc-duration-fast),
          border-color var(--pc-duration-fast),
          box-shadow var(--pc-duration-fast),
          color var(--pc-duration-fast);
      }
      :host(:active) {
        transform: translateY(0) scale(0.985);
      }
      :host(:disabled),
      :host([aria-disabled='true']) {
        opacity: 0.52;
        cursor: not-allowed;
        pointer-events: none;
      }
      :host(.pc-button--sm) {
        min-height: var(--pc-target-min);
        padding: 0 var(--pc-space-3);
        font-size: var(--pc-font-size-sm);
      }
      :host(.pc-button--md) {
        min-height: var(--pc-target-min);
        padding: 0 var(--pc-space-5);
        font-size: var(--pc-font-size-control);
      }
      :host(.pc-button--lg) {
        min-height: 3.125rem;
        padding: 0 var(--pc-space-6);
        font-size: var(--pc-font-size-md);
      }
      :host(.pc-button--primary) {
        background: var(--pc-primary);
        color: var(--pc-primary-ink);
        box-shadow:
          0 1px 2px color-mix(in srgb, var(--pc-primary) 30%, transparent),
          0 6px 16px color-mix(in srgb, var(--pc-primary) 20%, transparent);
      }
      :host(.pc-button--primary:hover) {
        background: var(--pc-primary-hover);
        color: var(--pc-primary-ink);
        transform: translateY(-1px);
        box-shadow:
          0 2px 4px color-mix(in srgb, var(--pc-primary) 30%, transparent),
          0 10px 24px color-mix(in srgb, var(--pc-primary) 26%, transparent);
      }
      :host(.pc-button--secondary) {
        background: var(--pc-surface);
        color: var(--pc-text);
        border-color: var(--pc-border-control);
        box-shadow: 0 1px 2px color-mix(in srgb, var(--pc-text) 6%, transparent);
      }
      :host(.pc-button--secondary:hover),
      :host(.pc-button--ghost:hover) {
        border-color: var(--pc-primary);
        background: var(--pc-primary-soft);
        color: var(--pc-primary-text);
      }
      :host(.pc-button--ghost) {
        background: transparent;
        color: var(--pc-text);
        border-color: var(--pc-border-strong);
      }
      :host(.pc-button--text) {
        background: transparent;
        color: var(--pc-primary-text);
        padding-inline: var(--pc-space-2);
      }
      :host(.pc-button--text:hover) {
        text-decoration: underline;
      }
      :host(.pc-button--danger) {
        background: var(--pc-danger);
        color: var(--pc-ink-on-accent);
      }
      :host(.pc-button--danger:hover) {
        color: var(--pc-ink-on-accent);
        filter: brightness(0.92);
        transform: translateY(-1px);
      }
      :host(.pc-button--full) {
        width: 100%;
      }
      /* Busy is working, not refusing: full strength, as a chosen option card's button is, whatever the consumer set
       to stop a second press. Its pc-spinner is the label's size and colour, so it suits every variant and theme. */
      :host([aria-busy='true']) {
        opacity: 1;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcButtonComponent {
  readonly variant = input<PcButtonVariant>('primary');
  readonly size = input<PcButtonSize>('md');
  readonly fullWidth = input(false);

  /**
   * The cook's own action is in flight — a save, a submit, a request. Sets `aria-busy` and draws a small spinner
   * before the label, hidden from a screen reader, which already hears `aria-busy` and the label's own words. The
   * words ("Saving…") are the consumer's, and so is whether the button is `disabled` or `aria-disabled` while it
   * waits, because that choice decides whether focus survives the press and each consumer has made it already.
   */
  readonly busy = input(false);
}
