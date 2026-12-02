import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

/** Where a step stands. `skipped` is a step the cook chose to pass over, which is not the same as done. */
export type PcStepStatus = 'upcoming' | 'current' | 'done' | 'skipped';

/** One step of a flow, as the stepper shows it. */
export interface PcStep {
  /** Stable for the life of the list; what a row is tracked by. */
  readonly id: string;
  /** The step's name, in the flow's own words. */
  readonly label: string;
  readonly status: PcStepStatus;
  /**
   * Whether the cook may go to this step from the list. Off unless the consumer says so, and never on the
   * current step. Only the flow knows which steps it can reach and how — what has to be saved first, what a step
   * still needs — so it decides, and moves itself when {@link PcStepperComponent.stepSelected} fires.
   */
  readonly selectable?: boolean;
}

/** A state is said in a word as well as a glyph and a fill, so it survives a display with no colour. */
const WORD: Readonly<Record<PcStepStatus, string>> = {
  upcoming: 'Not started',
  current: 'You are here',
  done: 'Done',
  skipped: 'Skipped',
};

const GLYPH: Readonly<Record<PcStepStatus, string>> = {
  upcoming: '○',
  current: '●',
  done: '✓',
  skipped: '↷',
};

/**
 * The steps of a flow, in order, saying where the cook is in it.
 *
 * **Why a component.** The content pipeline and Brand setup each drew this list, with the same words and
 * two different sets of glyphs. This is that list, once.
 *
 * **A read-out, unless the flow says otherwise.** By default a row is not a link and takes no click: a flow moves
 * by its own Back and Continue, which know what has to be saved first and what the step still needs. A flow that
 * can take the cook to a step itself marks that step `selectable`: its row becomes a button, named "Go to"
 * the step, that emits {@link stepSelected} with the step's id and does nothing else. Moving — saving first,
 * checking each step on the way — stays the flow's. The current step is never a button.
 *
 * **Every state is said three ways.** A glyph, a word under the step's name, and for the current step a
 * border and a fill. The glyph is decoration and is hidden from a screen reader; the word is what is read.
 * The current row also carries `aria-current="step"`.
 *
 * **What it does not own.** The landmark it sits in, or whether it is shown at all at a narrow width: the
 * consumer wraps it in its own `<nav>` or disclosure, beside its own progress bar. It knows nothing about what
 * a step is, what makes one reachable, or how a flow is saved.
 */
@Component({
  selector: 'pc-stepper',
  standalone: true,
  template: `@if (steps().length > 0) {
    <ol [attr.aria-label]="label()">
      @for (step of steps(); track step.id) {
        <li [attr.aria-current]="step.status === 'current' ? 'step' : null" [attr.data-status]="step.status">
          @if (step.selectable && step.status !== 'current') {
            <button type="button" class="row" (click)="stepSelected.emit(step.id)">
              <span class="glyph" aria-hidden="true">{{ glyph[step.status] }}</span>
              <span class="name"><span class="sr-only">Go to </span>{{ step.label }}</span>
              <span class="word">{{ word[step.status] }}</span>
            </button>
          } @else {
            <span class="row">
              <span class="glyph" aria-hidden="true">{{ glyph[step.status] }}</span>
              <span class="name">{{ step.label }}</span>
              <span class="word">{{ word[step.status] }}</span>
            </span>
          }
        </li>
      }
    </ol>
  }`,
  styles: [
    `
      :host {
        display: block;
      }
      ol {
        display: grid;
        gap: var(--pc-space-2);
        margin: 0;
        padding: 0;
        list-style: none;
      }
      li {
        border: 1px solid transparent;
        border-radius: var(--pc-radius-md);
        color: var(--pc-text-muted);
        overflow-wrap: anywhere;
      }
      /* The row is a span, or a button where the flow lets the cook go to that step: the same grid either way,
         so a step that can be clicked looks like one that cannot until it is pointed at or focused. */
      .row {
        display: grid;
        grid-template-columns: 1.5rem minmax(0, 1fr);
        column-gap: var(--pc-space-2);
        box-sizing: border-box;
        width: 100%;
        padding: var(--pc-space-2) var(--pc-space-3);
      }
      button.row {
        min-height: var(--pc-target-min);
        border: 0;
        border-radius: inherit;
        background: none;
        color: inherit;
        font: inherit;
        text-align: start;
        cursor: pointer;
      }
      button.row:hover {
        background: var(--pc-surface-subtle);
        color: var(--pc-text);
      }
      .sr-only {
        position: absolute;
        width: 1px;
        height: 1px;
        overflow: hidden;
        clip-path: inset(50%);
        white-space: nowrap;
      }
      /* The tool's tone, as the flow's progress (DESIGN-SYSTEM.md, "Warmth inside the app"): the primary's four on
         an untoned page. The glyph is the tone as text, so a light accent still reads beside the word. */
      li[aria-current='step'] {
        border-color: var(--pc-tone);
        background: var(--pc-tone-soft);
        color: var(--pc-text);
        font-weight: 700;
      }
      li[data-status='done'] .glyph {
        color: var(--pc-tone-text);
      }
      .glyph {
        grid-row: span 2;
        line-height: var(--pc-leading-normal);
      }
      .word {
        grid-column: 2;
        font-size: var(--pc-font-size-xs);
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcStepperComponent {
  /** What these are the steps of, for a screen reader: "Setup steps". Not shown. */
  readonly label = input.required<string>();
  /** The steps, in the order the flow takes them. Nothing is rendered for an empty list. */
  readonly steps = input.required<readonly PcStep[]>();
  /** A `selectable` step was chosen. The stepper moves nothing; the flow goes there, or says why it cannot. */
  readonly stepSelected = output<string>();

  protected readonly word = WORD;
  protected readonly glyph = GLYPH;
}
