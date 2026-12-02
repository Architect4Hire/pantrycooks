import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

import { PcSpinnerComponent } from './spinner.component';

export type PcStatusPillTone = 'neutral' | 'progress' | 'success' | 'warning' | 'error' | 'stale';
const PC_STATUS_PILL_DEFAULT_ICONS: Record<PcStatusPillTone, string> = {
  neutral: '○',
  progress: '◐',
  success: '✓',
  warning: '▲',
  error: '✕',
  stale: '↻',
};
/**
 * A state, in a word, with a glyph and a tone that add nothing the word does not say.
 *
 * **`busy` is a process running now** — a request queued or being worked on, which the page updates on its own. It
 * draws `pc-spinner` in place of the glyph, still under reduced motion, so the one thing on the page that is
 * actually happening is the one that moves. It is opt-in, not the `progress` tone's: "Drafting" on a card is a state
 * the cook's work is in, not something turning over. Leave it off when the page no longer knows the process is
 * running — its checks are failing — rather than spin over a state that may be stale. Like the glyph, it is
 * `aria-hidden`; the word is what is read.
 */
@Component({
  selector: 'pc-status-pill',
  standalone: true,
  imports: [PcSpinnerComponent],
  template:
    '@if (busy()) {<pc-spinner class="icon" />} @else if (!iconHidden()) {<span class="icon" aria-hidden="true">{{ displayIcon() }}</span>}<span class="label"><ng-content /></span>',
  host: { '[attr.data-tone]': 'tone()', '[attr.data-busy]': 'busy() ? "" : null' },
  styles: [
    `
      :host {
        display: inline-flex;
        align-items: center;
        gap: var(--pc-space-1);
        min-height: 1.5rem;
        padding: 0 0.55rem;
        border-radius: var(--pc-radius-full);
        font-size: var(--pc-font-size-xs);
        font-weight: 700;
        background: var(--pc-surface-subtle);
        color: var(--pc-text-muted);
      }
      :host([data-tone='progress']) {
        background: var(--pc-primary-soft);
        color: var(--pc-primary-text);
      }
      :host([data-tone='success']) {
        background: var(--pc-primary-soft);
        color: var(--pc-primary-text);
      }
      :host([data-tone='warning']) {
        background: var(--pc-amber-soft);
        color: var(--pc-amber-text);
      }
      :host([data-tone='error']) {
        background: var(--pc-danger-soft);
        color: var(--pc-danger);
      }
      :host([data-tone='stale']) {
        background: var(--pc-surface-raised);
        color: var(--pc-text-muted);
      }
      .icon {
        font-size: 0.85em;
        line-height: 1;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcStatusPillComponent {
  readonly tone = input<PcStatusPillTone>('neutral');
  readonly icon = input<string>();
  readonly iconHidden = input(false);
  /** A process running now: a spinner in place of the glyph. Shown even when `iconHidden` is set. */
  readonly busy = input(false);
  readonly displayIcon = computed(() => this.icon() ?? PC_STATUS_PILL_DEFAULT_ICONS[this.tone()]);
}
