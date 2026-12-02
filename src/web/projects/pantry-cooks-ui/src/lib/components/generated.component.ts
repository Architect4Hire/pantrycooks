import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

import { PcEnterDirective } from './enter.directive';

/** What a model made: words to read, a picture, or a reading of something the cook supplied. */
export type PcGeneratedKind = 'words' | 'picture' | 'reading';

/**
 * The label each kind carries. Fixed here, not passed in, so the product says one thing for one fact: the
 * features had four ways of saying it — "Written for you", "Written by AI", "AI generated", "Generated" — before
 * this. "Drafted", because words a model wrote are a draft until the cook accepts them.
 */
export const PC_GENERATED_LABELS: Readonly<Record<PcGeneratedKind, string>> = {
  words: 'Drafted by AI',
  picture: 'Made by AI',
  reading: 'Read by AI',
};

let nextId = 0;

/**
 * The mark that says a model made what sits beside it: a glyph and the words, never a colour alone.
 *
 * **Why alone as well as in `pc-generated`.** Most generated output already sits in something with its own edge — a
 * post's card, a section of a long-form piece, the field holding alt text — and wrapping that in a second surface
 * would draw a box in a box. There, this goes where the old badge went.
 *
 * **Neutral, on purpose.** It takes no tone. Purple on every page would put a second tone on four toned tools and
 * make a tone mean "made by AI", which DESIGN-SYSTEM.md, "Warmth inside the app", says no tone does. The dashed edge
 * says "draft" by its shape, and the words say it outright.
 *
 * **Provenance is the feature's text.** What made it and when, composed by the feature from what the server
 * returned — "Venice, flux-dev", "gpt-4o · 25 Oct, 08:30" — and left out, not guessed, when the server returned
 * none. Never a prompt body: that is the cook's material and is not repeated here (.claude/rules/ai.md).
 *
 * **Origin, not quality.** The words say a model made it and nothing about whether it is right. Any caution — check
 * the picture shows the dish, check the alt text against the picture — is the feature's sentence beside it.
 *
 * **What it does not own.** When it shows. The feature takes it away the moment the cook's own words replace
 * the model's, or the output is accepted.
 */
@Component({
  selector: 'pc-generated-label',
  standalone: true,
  template: `<span class="mark"
      ><span class="glyph" aria-hidden="true">✦</span><span class="words" [id]="labelId()">{{ label() }}</span></span
    >
    @if (provenance()) {
      <!-- Heard as "Made by AI, Venice, flux-dev": the pill's edge is the pause a sighted reader sees. -->
      <span class="pc-sr-only">, </span><span class="provenance">{{ provenance() }}</span>
    }`,
  styles: [
    `
      :host {
        display: inline-flex;
        flex-wrap: wrap;
        align-items: baseline;
        gap: var(--pc-space-1) var(--pc-space-2);
        font-size: var(--pc-font-size-sm);
        line-height: var(--pc-leading-tight);
      }
      .mark {
        display: inline-flex;
        align-items: baseline;
        gap: var(--pc-space-1);
        padding: 0.125rem var(--pc-space-2);
        border: 1px dashed var(--pc-border-control);
        border-radius: var(--pc-radius-full);
        color: var(--pc-text);
        font-weight: 700;
        white-space: nowrap;
      }
      .provenance {
        color: var(--pc-text-muted);
        overflow-wrap: anywhere;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcGeneratedLabelComponent {
  /** What was made. Chooses the words; there is no free-text label. */
  readonly kind = input<PcGeneratedKind>('words');
  /** What made it and when, as the feature writes it. Nothing is shown when it is empty. */
  readonly provenance = input('');
  /** The id of the words, for a surface that is named by them. */
  readonly labelId = input(`pc-generated-label-${nextId++}`);

  protected readonly label = computed(() => PC_GENERATED_LABELS[this.kind()]);
}

/**
 * One piece of generated output on a surface of its own: the label (and provenance) first, the output, then the
 * cook's decisions about it — accept, edit, discard — in `[pcGeneratedActions]`, which is always last and takes
 * no room when empty.
 *
 * **A group named by its label.** A screen reader entering it hears "Drafted by AI" before the content, so nobody
 * has to infer from styling whether what they are reading is already theirs.
 *
 * **A dashed, neutral edge.** `--pc-border-control`, the edge a cook already reads as "you can change this",
 * dashed because a draft is not finished. No tone and no fill of its own: it sits on any page, toned or not,
 * without saying anything a tone would.
 *
 * **What it does not own.** What the output is, whether it is shown, and what the actions do. It saves, accepts and
 * discards nothing.
 */
@Component({
  selector: 'pc-generated',
  standalone: true,
  imports: [PcGeneratedLabelComponent],
  // The result arrives once, as it is made. A regeneration is a new surface, so it arrives again.
  hostDirectives: [PcEnterDirective],
  host: {
    role: 'group',
    '[attr.aria-labelledby]': 'labelId',
  },
  template: `<pc-generated-label [kind]="kind()" [provenance]="provenance()" [labelId]="labelId" />
    <div class="content"><ng-content /></div>
    <div class="actions"><ng-content select="[pcGeneratedActions]" /></div>`,
  styles: [
    `
      :host {
        display: grid;
        grid-template-columns: minmax(0, 1fr);
        gap: var(--pc-space-3);
        padding: var(--pc-space-4);
        border: 1px dashed var(--pc-border-control);
        border-radius: var(--pc-radius-lg);
      }
      pc-generated-label {
        justify-self: start;
      }
      .actions {
        display: flex;
        flex-wrap: wrap;
        gap: var(--pc-space-2);
      }
      /* Last on purpose: :not(:has(> *)) adds no specificity, so only order puts it above .actions' display. */
      .actions:not(:has(> *)) {
        display: none;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcGeneratedComponent {
  /** What was made. Chooses the label's words. */
  readonly kind = input<PcGeneratedKind>('words');
  /** What made it and when, as the feature writes it. */
  readonly provenance = input('');

  protected readonly labelId = `pc-generated-${nextId++}`;
}
