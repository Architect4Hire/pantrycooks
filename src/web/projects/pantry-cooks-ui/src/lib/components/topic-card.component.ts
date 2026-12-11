import {
  booleanAttribute,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  input,
  viewChild,
} from '@angular/core';

import { PcCardComponent } from './card.component';

/**
 * The level of a topic card's heading: 2 under a page head, 3 inside something that already has one, 4 inside a
 * group that is itself under a section heading.
 */
export type PcTopicCardHeadingLevel = 2 | 3 | 4;

let nextId = 0;

/**
 * One topic on a page about a single thing: a heading, what there is to read about it, and what can be done
 * about it underneath.
 *
 * **Why a component.** DAM's detail page is a column of these — the picture, about it, where it came from,
 * its versions — each a `pc-card` holding a `.block`, and every other detail page had drawn its own. This is
 * that block as built: a display heading, a body held to a reading measure, and the actions at the bottom.
 *
 * **Reading measure by default.** A card stretches to the frame, and a paragraph that does too is a line
 * nobody can read. The body is capped at `--pc-measure-prose`; `wide` lifts the cap for a table or a preview,
 * which need the room a paragraph should not be given.
 *
 * **It names its own region.** The section is labelled by its heading, so a screen reader's region list reads
 * as the page's table of contents. `headingId` lets a page point something else at the same heading — a
 * scrolling table named by its card's title — and is generated when not given.
 *
 * **A menu in the corner.** `[pcTopicCardMenu]` places one control — a `pc-overflow-menu` — level with the
 * heading at the card's top right, for extras that are optional and not the card's point. It takes no room
 * when nothing is projected.
 *
 * **What it does not own.** Anything in the body, and which actions there are. The actions slot only places
 * them: last, in a row that wraps, and absent when nothing is projected.
 */
@Component({
  selector: 'pc-topic-card',
  standalone: true,
  imports: [PcCardComponent],
  host: { '[class.pc-topic-card--wide]': 'wide()' },
  template: `<pc-card [featured]="featured()">
    <section [attr.aria-labelledby]="resolvedHeadingId()">
      <div class="head">
        @switch (headingLevel()) {
          @case (3) {
            <h3 #title class="heading" tabindex="-1" [id]="resolvedHeadingId()">{{ heading() }}</h3>
          }
          @case (4) {
            <h4 #title class="heading" tabindex="-1" [id]="resolvedHeadingId()">{{ heading() }}</h4>
          }
          @default {
            <h2 #title class="heading" tabindex="-1" [id]="resolvedHeadingId()">{{ heading() }}</h2>
          }
        }
        <div class="corner"><ng-content select="[pcTopicCardMenu]" /></div>
      </div>
      <ng-content />
      <div class="actions"><ng-content select="[pcTopicCardActions]" /></div>
    </section>
  </pc-card>`,
  styles: [
    `
      :host {
        display: block;
      }
      section {
        display: grid;
        /* minmax(0, …) so a table or one long word scrolls or wraps inside the card instead of widening it. */
        grid-template-columns: minmax(0, 1fr);
        gap: var(--pc-space-3);
        max-width: var(--pc-measure-prose);
      }
      :host(.pc-topic-card--wide) section {
        max-width: none;
      }
      /* The heading and, when one is projected, the card's menu in its top-right corner. The heading takes the
         room and wraps; the menu keeps its own size and stays level with the first line. */
      .head {
        display: flex;
        align-items: flex-start;
        justify-content: space-between;
        gap: var(--pc-space-3);
      }
      .head .heading {
        flex: 1 1 auto;
        min-width: 0;
      }
      .corner {
        flex: none;
        /* The button is 44px and the heading's first line a little less, so lift it to sit level, not hang below. */
        margin-block: calc(var(--pc-space-2) * -1);
        margin-inline-end: calc(var(--pc-space-2) * -1);
      }
      .corner:not(:has(> *)) {
        display: none;
      }
      .heading {
        margin: 0;
        font: 500 var(--pc-font-size-xl) / 1.2 var(--pc-font-display);
        letter-spacing: var(--pc-tracking-display);
        color: var(--pc-text);
        overflow-wrap: anywhere;
      }
      /* A destination, never a tab stop. The ring shows only on :focus-visible: a flow moves focus here on every
         step, and after a click on Continue a ring round the step's title reads as something selected. A screen
         reader still lands here, and a cook moving by keyboard still sees where they are. */
      .heading:focus-visible {
        outline: 2px solid var(--pc-focus);
        outline-offset: 4px;
      }
      .actions {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: var(--pc-space-3);
      }
      .actions:not(:has(> *)) {
        display: none;
      }
      /* On paper (RP.1.11, PC-166) the topic flows as blocks, because a printer will not keep a grid row's heading
         with the row after it: the heading is held to what follows, so a sheet never ends on a topic's title. The
         gap becomes the head's margin and the actions', and the heading is set in points, a step under the page
         title's 20pt. */
      @media print {
        section {
          display: block;
        }
        .head {
          margin-block-end: var(--pc-space-3);
          break-after: avoid;
        }
        .heading {
          font-size: 13pt;
        }
        .actions {
          margin-block-start: var(--pc-space-3);
        }
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcTopicCardComponent {
  /** What this card is about. It heads the card and names its region. */
  readonly heading = input.required<string>();
  /** 2 under a page head; 3 when the card sits inside something that already has a heading; 4 a level below that. */
  readonly headingLevel = input<PcTopicCardHeadingLevel>(2);
  /** Lifts the reading measure, for a table or a preview. A bare `wide` attribute is enough. */
  readonly wide = input(false, { transform: booleanAttribute });
  /** The one topic on the page that matters most: `pc-card`'s `featured`. At most one per page. */
  readonly featured = input(false, { transform: booleanAttribute });
  /** The heading's id, for a page that labels something else by it. Generated when empty. */
  readonly headingId = input('');

  private readonly generatedId = `pc-topic-card-${nextId++}`;
  protected readonly resolvedHeadingId = computed(() => this.headingId() || this.generatedId);

  private readonly title = viewChild.required<ElementRef<HTMLElement>>('title');

  /**
   * Moves focus to the heading, for a card that has just replaced the one the cook was working in — the
   * next step of a flow. The heading is focusable by script and is never a tab stop.
   */
  focusHeading(): void {
    this.title().nativeElement.focus();
  }
}
