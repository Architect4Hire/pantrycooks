import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  ViewEncapsulation,
  computed,
  inject,
  viewChild,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ActivatedRouteSnapshot, ActivationEnd, Router, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';

import { ACCOUNT_DOORS, AccountDoor, DoorPhoto, doorPhoto } from './door-photos';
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
  /** An account door (`data: { door }`): the page beside a photograph, with no header or footer. */
  readonly door: AccountDoor | null;
  /**
   * A full-screen flow (`data: { frame: 'focus' }`, cook mode, RP.2.3): the page alone, with no header, footer or skip
   * link, in either half, and its tone honoured in the public half too.
   */
  readonly focus: boolean;
}

/**
 * The deepest matched route that names a width, a tone or a door wins; anything not one of the steps is ignored.
 * A door is the signed-in half's only: a public page frames its own sections.
 */
export function pageFrameOf(root: ActivatedRouteSnapshot): PageFrame {
  let width: PageWidth = 'standard';
  let tone: PageTone | null = null;
  let door: AccountDoor | null = null;
  let focus = false;
  for (let route: ActivatedRouteSnapshot | null = root; route; route = route.firstChild) {
    const askedWidth: unknown = route.data['pageWidth'];
    if (typeof askedWidth === 'string' && WIDTHS.includes(askedWidth)) width = askedWidth as PageWidth;
    const askedTone: unknown = route.data['tone'];
    if (typeof askedTone === 'string' && TONES.includes(askedTone)) tone = askedTone as PageTone;
    const askedDoor: unknown = route.data['door'];
    if (typeof askedDoor === 'string' && (ACCOUNT_DOORS as readonly string[]).includes(askedDoor))
      door = askedDoor as AccountDoor;
    if (route.data['frame'] === 'focus') focus = true;
  }
  return { width, tone, door, focus };
}

/** What the browser is told about the photograph's shown width, so it fetches the smallest rendition that fills it. */
const DOOR_PHOTO_SIZES = '(min-width: 56rem) 52vw, 100vw';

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
 * - **At an account door** (`data: { door }` — signing in, signing up, a password, an address confirmed) there is
 *   no header, footer or skip link: the page sits in one narrow column under the logo, which links home, beside a
 *   food photograph with a line of the product's voice over it (DESIGN-SYSTEM.md, "An account door"). The
 *   photograph is decoration (`alt=""`) in a labelled `aside` after `main`, so a screen reader meets the form first;
 *   the grid draws it on the left. Below 56rem it is a short band above the column. The router outlet stays where
 *   it is, so moving between a door and any other page never re-creates the page.
 *
 * - **In a full-screen flow** (`data: { frame: 'focus' }` — cook mode) there is no header, footer or skip link in
 *   either half: the page is the whole screen, with its own way back, and the route's tone is set on `<main>` in the
 *   public half too, so cook mode is tomato wherever it is served from.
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
    '[attr.data-frame]': 'door() ? "door" : frame().focus ? "focus" : null',
  },
  templateUrl: './site-frame.component.html',
  styleUrls: ['./site-frame.component.scss', './site-frame.door.scss'],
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

  /** The account door this page is, in the signed-in half only. */
  protected readonly door = computed(() => (this.half === 'app' ? this.frame().door : null));

  protected readonly photo = computed<DoorPhoto | null>(() => {
    const door = this.door();
    return door ? doorPhoto(door) : null;
  });

  protected readonly photoSizes = DOOR_PHOTO_SIZES;

  /** A full-screen flow: no header, footer or skip link. */
  protected readonly focus = computed(() => this.frame().focus);

  /** The tone on `<main>`: the app's areas, and a full-screen flow's in either half. */
  protected readonly tone = computed(() => (this.half === 'app' || this.focus() ? this.frame().tone : null));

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
