import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnDestroy, PLATFORM_ID, inject, input } from '@angular/core';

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
 *
 * **It keeps the foot of the window clear for focus.** While it exists it marks the document `data-pc-banner`,
 * which `global.scss` turns into `scroll-padding-block-end`: tabbing to a control at the bottom of a page scrolls
 * it above the bar instead of under it (WCAG 2.2, 2.4.11). The mark is cleared when the bar goes, and is never
 * set on the server.
 */
@Component({
  selector: 'pc-banner',
  standalone: true,
  templateUrl: './banner.component.html',
  styleUrl: './banner.component.css',
  host: { role: 'region', '[attr.aria-label]': 'heading()' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcBannerComponent implements OnDestroy {
  /** What the bar is about, shown and used as its region's name. Required in practice: it names the region. */
  readonly heading = input('');

  /** The heading's level, for a page whose outline it has to fit under. */
  readonly headingLevel = input<2 | 3>(2);

  private readonly document = inject(DOCUMENT);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  constructor() {
    if (this.isBrowser) {
      this.document.documentElement.setAttribute('data-pc-banner', '');
    }
  }

  ngOnDestroy(): void {
    if (this.isBrowser) {
      this.document.documentElement.removeAttribute('data-pc-banner');
    }
  }
}
