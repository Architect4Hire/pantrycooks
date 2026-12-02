import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * One thing the site has to settle before the visitor goes on reading: a bar across the foot of the window with
 * a heading, a short body and the answers, projected last.
 *
 * **About the site, not the page.** A `pc-notice` is one sentence about the thing on screen; this is the other
 * shape — it outlives the page under it, follows the visitor from a recipe to a search, and is the shell's to
 * draw. The privacy choices are the one in PantryCooks today.
 *
 * **It is not a dialog.** No scrim, no focus trap, no page `inert`, nothing made `aria-hidden`: a visitor may
 * read, scroll and click past it, and a crawler reads the page under it. A `role="region"` named by its own
 * heading, placed last in the document so the page's own content comes first in reading order. A choice that
 * genuinely blocks the page is a `pc-dialog`, and a privacy choice is not one.
 *
 * **Equal prominence is the consumer's to keep.** The actions slot takes them in the order it is given, and the
 * bar does nothing to make one louder than another — "Accept all" and "Reject all" are drawn alike on purpose,
 * because a bar that buries the refusal is not consent.
 *
 * **Presentation only.** When it shows, what it says and what the answers do are the consumer's; this draws no
 * close control of its own, because dismissing a question is not answering it.
 */
@Component({
  selector: 'pc-banner',
  standalone: true,
  templateUrl: './banner.component.html',
  styleUrl: './banner.component.css',
  host: { role: 'region', '[attr.aria-label]': 'heading()' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcBannerComponent {
  /** What the bar is about, shown and used as its region's name. Required in practice: it names the region. */
  readonly heading = input('');

  /** The heading's level, for a page whose outline it has to fit under. */
  readonly headingLevel = input<2 | 3>(2);
}
