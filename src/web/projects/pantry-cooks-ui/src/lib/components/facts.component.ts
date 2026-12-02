import { booleanAttribute, ChangeDetectionStrategy, Component, input } from '@angular/core';

/** How a fact's term sits against its value. */
export type PcFactsLayout = 'stacked' | 'inline' | 'across';

/**
 * A list of facts about one thing: what kind of file, how many versions, when it was added.
 *
 * **Why a component.** Nineteen feature stylesheets declared a `.facts`. This is DAM's two, which are the two
 * there are: `stacked` on a page about the thing, where a small muted term sits over its value and a value
 * may run to a paragraph; and `inline` on a card in a list, where term and value share a line and there are
 * only ever a few short ones. A third, `across`, is a page's strip of a few short figures read before
 * anything else — a recipe's yield and times under its head — each a small term over its value, side by side
 * and wrapping onto another line rather than one fact to a line.
 *
 * **A real description list.** An attribute on the consumer's own `<dl>`, with `pcFact` on each `<div>`
 * inside it, because a `<dl>` may hold only `<div>`, `<dt>` and `<dd>` — a custom element between the list
 * and its terms would stop a screen reader announcing them as term and value.
 */
@Component({
  selector: 'dl[pcFacts]',
  standalone: true,
  template: '<ng-content />',
  host: { '[attr.data-layout]': 'layout()' },
  styles: [
    `
      :host {
        display: grid;
        grid-template-columns: minmax(0, 1fr);
        gap: var(--pc-space-3);
        margin: 0;
      }
      :host([data-layout='inline']) {
        gap: var(--pc-space-1);
        font-size: var(--pc-font-size-sm);
      }
      :host([data-layout='across']) {
        display: flex;
        flex-wrap: wrap;
        gap: var(--pc-space-3) var(--pc-space-8);
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcFactsComponent {
  /** `stacked` for a page about the thing; `inline` for a card in a list; `across` for a strip of short figures. */
  readonly layout = input<PcFactsLayout>('stacked');
}

/**
 * One fact in a `pcFacts` list: a term, and its value.
 *
 * The value is projected, so it can be a date through a pipe, a link, or a list of badges. `prose` keeps the
 * line breaks of a value that is the cook's own words; without it they collapse as any text's do.
 */
@Component({
  selector: 'div[pcFact]',
  standalone: true,
  template: `<dt>{{ label() }}</dt> <dd><ng-content /></dd>`,
  host: { '[class.pc-fact--prose]': 'prose()' },
  styles: [
    `
      dt {
        color: var(--pc-text-muted);
        font-size: var(--pc-font-size-xs);
      }
      dd {
        margin: 0;
        overflow-wrap: anywhere;
      }
      :host(.pc-fact--prose) dd {
        white-space: pre-wrap;
      }
      /* In a card the term and the value share a line and wrap together; the term takes the list's size
         rather than a smaller one, since it is already beside the thing it names. */
      :host-context(dl[data-layout='inline']) {
        display: flex;
        flex-wrap: wrap;
        gap: var(--pc-space-2);
      }
      :host-context(dl[data-layout='inline']) dt {
        font-size: inherit;
      }
      /* Across, a fact is read at a glance: the term stays small and over its value, and the value is bold. */
      :host-context(dl[data-layout='across']) dd {
        font-weight: 600;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcFactComponent {
  /** The term: what this fact is. */
  readonly label = input.required<string>();
  /** Keeps the value's own line breaks, for the cook's words. A bare `prose` attribute is enough. */
  readonly prose = input(false, { transform: booleanAttribute });
}
