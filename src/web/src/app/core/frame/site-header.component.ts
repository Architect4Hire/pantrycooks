import { ChangeDetectionStrategy, Component, afterNextRender, computed, inject, input } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter, map } from 'rxjs';
import { PcAvatarComponent, PcButtonComponent, PcLoadingBarComponent } from '@pantry-cooks/ui';

import { SessionService } from '../../services/session.service';

function isAccountDoor(url: string): boolean {
  return /^\/account\/(sign-in|sign-up)(?:[?#]|$)/.test(url);
}

/** Which half of the site the header is drawn in: the server-rendered public pages, or the signed-in app. */
export type SiteHalf = 'public' | 'app';

/**
 * The bar across the top of every page, in both halves (the mockups' `site-header`): the wordmark home, the
 * sections that exist, and the account. Its inside edge is the page's, `--pc-frame-width` less the one gutter,
 * so the wordmark sits directly above the page title.
 *
 * The two halves are one application built for two base hrefs (`/` and `/app/`), so a link to the other half is a
 * plain `href` and a full load; a link within the half is a `routerLink`.
 *
 * The server knows nothing about the visitor (`.claude/rules/seo-ssr.md`): a public page is rendered with "Sign in",
 * and the browser asks the gateway who is signed in once the page has rendered, as every personal panel does. In
 * the app the guards have usually asked already, and nothing shows until the answer is in.
 *
 * Its bottom edge carries `pc-loading-bar` for the wait between a click on a link and the page that answers it,
 * since every route's code loads lazily (DESIGN-SYSTEM.md, "A wait with no shape yet").
 */
@Component({
  selector: 'pc-site-header',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, RouterLinkActive, PcAvatarComponent, PcButtonComponent, PcLoadingBarComponent],
  templateUrl: './site-header.component.html',
  styleUrl: './site-header.component.scss',
})
export class SiteHeaderComponent {
  readonly half = input.required<SiteHalf>();

  private readonly sessions = inject(SessionService);
  private readonly router = inject(Router);

  /** A page on its way: the loading bar along the header's bottom edge, from the router and never from HTTP. */
  protected readonly navigating = computed(() => this.router.currentNavigation() !== null);

  /** On the sign-in and sign-up pages the page is the way in; the bar offering it again would only repeat it. */
  protected readonly onAccountDoor = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map((event) => isAccountDoor(event.urlAfterRedirects)),
    ),
    { initialValue: isAccountDoor(this.router.url) },
  );

  protected readonly account = computed(() => {
    const session = this.sessions.session();
    if (session.status === 'signed-in') return { kind: 'signed-in' as const, name: session.displayName };
    // In the app a guard is already asking; "Sign in" flashing at a signed-in cook would be wrong for a moment.
    if (session.status === 'checking' && this.half() === 'app') return { kind: 'pending' as const };
    return { kind: 'signed-out' as const };
  });

  constructor() {
    afterNextRender(() => void this.sessions.ensureChecked());
  }
}
