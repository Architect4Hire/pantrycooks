import { ChangeDetectionStrategy, Component, ElementRef, ViewEncapsulation, inject, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ActivatedRouteSnapshot, ActivationEnd, Router, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';

import { SiteFooterComponent } from './site-footer.component';
import { SiteHalf, SiteHeaderComponent } from './site-header.component';

/** The three widths a signed-in page may ask for with `data: { pageWidth }` (DESIGN-SYSTEM.md, "The frame"). */
export type PageWidth = 'reading' | 'standard' | 'wide';

/** The areas that carry a tone, set by a route's `data: { tone }` and by nothing else. */
export type PageTone = 'basil' | 'orange' | 'amber' | 'tomato';

const WIDTHS: readonly string[] = ['reading', 'standard', 'wide'];
const TONES: readonly string[] = ['basil', 'orange', 'amber', 'tomato'];

interface PageFrame {
  readonly width: PageWidth;
  readonly tone: PageTone | null;
}

/** The deepest matched route that names a width or a tone wins; anything not one of the steps is ignored. */
export function pageFrameOf(root: ActivatedRouteSnapshot): PageFrame {
  let width: PageWidth = 'standard';
  let tone: PageTone | null = null;
  for (let route: ActivatedRouteSnapshot | null = root; route; route = route.firstChild) {
    const askedWidth: unknown = route.data['pageWidth'];
    if (typeof askedWidth === 'string' && WIDTHS.includes(askedWidth)) width = askedWidth as PageWidth;
    const askedTone: unknown = route.data['tone'];
    if (typeof askedTone === 'string' && TONES.includes(askedTone)) tone = askedTone as PageTone;
  }
  return { width, tone };
}

/**
 * The frame every page sits in, in both halves: a skip link, the site header, the page, the site footer. It is the
 * layout route of each half's table, with `data: { half }`.
 *
 * - **In the app** `<main>` is the page frame (DESIGN-SYSTEM.md, "The frame"): it owns the one gutter, the space
 *   above and below the page, the page's width (`data: { pageWidth }`, standard unless a route asks), the area's tone
 *   (`data: { tone }`), and the stack of the page's top-level blocks `--pc-page-stack` apart. A routed page frames
 *   nothing of its own.
 * - **On a public page** `<main>` frames nothing: each section frames itself from the public tokens, so a band can
 *   run the full width behind it (DESIGN-SYSTEM.md, "The public page").
 *
 * The header, the footer and the page share one centred column: the standard width, or the wide one when the page
 * is wide (`--pc-frame-width`). A reading-width page keeps the column's left edge rather than centring itself, so
 * its title sits under the wordmark on every page.
 *
 * Unencapsulated, because what it lays out — the routed page's element — is created by the router and carries none
 * of this component's style attributes. Every selector starts at `pc-site-frame`.
 */
@Component({
  selector: 'pc-site-frame',
  changeDetection: ChangeDetectionStrategy.OnPush,
  encapsulation: ViewEncapsulation.None,
  imports: [RouterOutlet, SiteHeaderComponent, SiteFooterComponent],
  host: {
    '[attr.data-half]': 'half',
    '[attr.data-page-width]': 'half === "app" ? frame().width : null',
  },
  templateUrl: './site-frame.component.html',
  styleUrl: './site-frame.component.scss',
})
export class SiteFrameComponent {
  private readonly router = inject(Router);

  private readonly route = inject(ActivatedRoute).snapshot;

  protected readonly half: SiteHalf = this.route.data['half'] === 'app' ? 'app' : 'public';

  protected readonly frame = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof ActivationEnd),
      map((event) => pageFrameOf(event.snapshot.root)),
    ),
    { initialValue: pageFrameOf(this.route.root) },
  );

  private readonly main = viewChild.required<ElementRef<HTMLElement>>('main');

  /**
   * "Skip to content" moves focus rather than following `#main`: under the app's `/app/` base href a bare fragment
   * resolves to `/app/#main` and would reload the app.
   */
  protected skip(event: Event): void {
    event.preventDefault();
    this.main().nativeElement.focus();
  }
}
