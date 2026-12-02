import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * What a notice is about. The same four words `PcStatusPillComponent` uses for the equivalent states, so a
 * notice and a pill describing one situation cannot disagree about what to call it.
 */
export type PcNoticeTone = 'neutral' | 'success' | 'warning' | 'error';

const GLYPHS: Readonly<Record<PcNoticeTone, string>> = {
  neutral: 'ℹ',
  success: '✓',
  warning: '!',
  error: '!',
};

/**
 * One sentence the product has to say about the thing on screen: saved, refused, shelved, still working.
 *
 * **Why a component.** `RecipeEditorComponent` worked this shape out first as a `.banner` family — a soft tone
 * fill, a glyph, small text, an optional inline action — and every screen written after it either copied those
 * rules or drifted from them. Four stylesheets had their own by the time this was written.
 *
 * **Tone never carries the meaning on its own.** Each tone brings a glyph as well as a fill, because a cook
 * who cannot tell two hues apart still has to be able to tell "saved" from "could not save". A consumer may
 * replace the glyph (an archived recipe flies a flag) but not switch it off; what it must not do is rely on the
 * fill alone, which is why the glyph is not optional.
 *
 * **Liveness belongs to the consumer.** A notice announces nothing by itself: the consumer puts `role="status"`
 * or `role="alert"` on the element, because only the consumer knows whether this sentence interrupts. A live
 * region also has to be in the DOM *before* it has text to be announced reliably — hence {@link quiet}, which
 * keeps an always-present region invisible until it has something to say.
 *
 * **What it does not own.** Its own text, its own actions, and when it is showing. Content is projected, so an
 * inline `Reload latest` button or a link to a copy sits in the flow of the sentence it belongs to.
 */
@Component({
  selector: 'pc-notice',
  standalone: true,
  template: `@if (!quiet()) {
      <span class="glyph" aria-hidden="true">{{ resolvedGlyph() }}</span>
    }
    <span class="body"><ng-content /></span>`,
  styles: [
    `
      :host {
        display: flex;
        gap: var(--pc-space-3);
        /* Baseline, not centre: a one-line notice reads as centred anyway, and a three-line one keeps its
           glyph beside the first line instead of halfway down the paragraph. */
        align-items: baseline;
        margin: 0;
        padding: var(--pc-space-2) var(--pc-space-3);
        border-radius: var(--pc-radius-md);
        background: var(--pc-surface-subtle);
        color: var(--pc-text-muted);
        font-size: var(--pc-font-size-sm);
        line-height: var(--pc-leading-normal);
      }
      .glyph {
        flex: 0 0 auto;
        font-weight: 700;
      }
      /* A block in a flex row, so projected text and an inline button wrap inside it rather than pushing the
         row wider than its container. */
      .body {
        flex: 1 1 auto;
        min-width: 0;
      }
      :host(.pc-notice--success) {
        background: var(--pc-primary-soft);
        color: var(--pc-text);
      }
      :host(.pc-notice--success) .glyph {
        color: var(--pc-primary-text);
      }
      :host(.pc-notice--warning) {
        background: var(--pc-amber-soft);
        color: var(--pc-amber-text);
      }
      :host(.pc-notice--error) {
        background: var(--pc-danger-soft);
        color: var(--pc-danger);
      }
      /* An always-present live region with nothing to announce yet: no fill, no padding, no glyph, so an empty
         one leaves no mark on the layout it is waiting in. */
      :host(.pc-notice--quiet) {
        padding: 0;
        background: none;
      }
    `,
  ],
  host: {
    '[class.pc-notice--success]': "tone() === 'success' && !quiet()",
    '[class.pc-notice--warning]': "tone() === 'warning' && !quiet()",
    '[class.pc-notice--error]': "tone() === 'error' && !quiet()",
    '[class.pc-notice--quiet]': 'quiet()',
  },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcNoticeComponent {
  readonly tone = input<PcNoticeTone>('neutral');

  /**
   * Hold the space without drawing anything. For a live region that must exist before it has text: the fill,
   * the padding and the glyph all go, and what is left is the projected content.
   */
  readonly quiet = input(false);

  /** A different glyph for the same tone — a flag for something shelved. Never blank: see the class remarks. */
  readonly glyph = input('');

  protected readonly resolvedGlyph = computed(() => this.glyph() || GLYPHS[this.tone()]);
}
