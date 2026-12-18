import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** The icons `pc-icon` draws. Grown one at a time, by a control that needs one. */
export const PC_ICON_NAMES = [
  'trash',
  'warning',
  'menu',
  'close',
  'more',
  'check',
  'plus',
  'minus',
  'timer',
  'bookmark',
  'chevron-up',
  'chevron-down',
] as const;
export type PcIconName = (typeof PC_ICON_NAMES)[number];

/**
 * A small line icon for a control whose action is better shown than spelled out — `trash` for removing something —
 * or a mark beside a line of text that needs a second look — `warning` for a line that carries an open question. `menu`
 * and `close` open and close a navigation panel on a narrow screen. `more` is three dots, the face of a menu
 * button that holds a few extras. `check` marks something confirmed (a test-kitchen badge), `plus` and `minus` step a
 * count, `chevron-up` and `chevron-down` move a thing up and down an ordered list (an article's blocks, RP.4.4),
 * `timer` starts a step's timer and `bookmark` saves a recipe.
 * Either way it only repeats what the words beside it say.
 *
 * **A control's picture, not a picture.** `1.25em` square — a line drawing reads at a little above the text it stands in for — in `currentColor`, stroked like the library's drawn set (`pc-illustration`), so
 * it takes the size and colour of the button it sits in and follows the theme, the hover and a disabled state with
 * it. A drawing that fills a space is `pc-illustration`; a glyph a feature types is text.
 *
 * **It says nothing.** `aria-hidden` and not focusable: the control it sits in carries the name ("Remove step 2"),
 * as an icon-only `pcButton` must.
 *
 * **Use it rather than an inline `<svg>` in a feature**, which the page contract's `illustration` rule fails.
 */
@Component({
  selector: 'pc-icon',
  standalone: true,
  host: { 'aria-hidden': 'true', '[attr.data-name]': 'name()' },
  templateUrl: './icon.component.html',
  styleUrl: './icon.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcIconComponent {
  readonly name = input.required<PcIconName>();
}
