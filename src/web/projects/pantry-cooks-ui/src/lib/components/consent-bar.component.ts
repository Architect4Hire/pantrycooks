import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  inject,
  input,
} from '@angular/core';

let nextId = 0;

/** Where the bar sits: held to the bottom of the window, or where it stands (the showcase, a settings preview). */
export type PcConsentBarPlacement = 'viewport' | 'inline';

/**
 * A question every visitor is asked once, held at the bottom of the window until it is answered: the consent banner.
 * The words, the choices and what an answer does are the consumer's; this is the place it sits.
 *
 * **Not a dialog.** It does not trap focus, lock the page or make it inert: a visitor may read the page first. It is a
 * region named by its `heading`, reached in reading order after the page, so a keyboard or screen reader finds it
 * without being forced into it.
 *
 * **Nothing hides under it.** Held to the window, it covers the page's last lines; while it is there the document's
 * `scroll-padding-bottom` is its own height, so a control that takes focus scrolls clear of it (WCAG 2.2 2.4.11,
 * Focus Not Obscured). That is set in the browser only, after render, and put back when the bar goes.
 *
 * **It shifts nothing.** Fixed to the window, it takes no room in the page, so a bar that arrives after the page has
 * rendered moves nothing under the reader (Core Web Vitals, CLS). A consumer shows it only in the browser: whether it
 * is needed depends on what this browser already said, which a server-rendered page cannot know.
 *
 * A sheet edged with `--pc-card-edge`, above the page and the shell, below a drawer's scrim and every modal. Its body
 * scrolls on its own when the window is short. Never printed.
 */
@Component({
  selector: 'pc-consent-bar',
  standalone: true,
  host: {
    role: 'region',
    '[attr.aria-labelledby]': 'headingId',
    '[attr.data-placement]': 'placement()',
  },
  templateUrl: './consent-bar.component.html',
  styleUrl: './consent-bar.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcConsentBarComponent {
  /** What is being asked, said as the region's name: "Your privacy choices". */
  readonly heading = input.required<string>();

  /** `viewport` (the default) holds it to the bottom of the window; `inline` draws it where it stands. */
  readonly placement = input<PcConsentBarPlacement>('viewport');

  protected readonly headingId = `pc-consent-bar-${nextId++}`;

  constructor() {
    const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    const root = inject(DOCUMENT).documentElement;
    let observer: ResizeObserver | null = null;
    let before: string | null = null;

    afterNextRender(() => {
      if (this.placement() !== 'viewport' || typeof ResizeObserver === 'undefined') return;
      before = root.style.scrollPaddingBottom;
      const keepClear = () => (root.style.scrollPaddingBottom = `${Math.ceil(host.getBoundingClientRect().height)}px`);
      keepClear();
      observer = new ResizeObserver(keepClear);
      observer.observe(host);
    });

    inject(DestroyRef).onDestroy(() => {
      if (!observer) return;
      observer.disconnect();
      root.style.scrollPaddingBottom = before ?? '';
    });
  }
}
