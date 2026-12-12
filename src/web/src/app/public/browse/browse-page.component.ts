import { DestroyRef, ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { PcButtonComponent, PcListShellComponent, PcPageHeadComponent } from '@pantry-cooks/ui';

import { injectPublicOrigin } from '../../core/public-origin';
import { canonicalUrl } from '../../core/seo/canonical';
import { PageHead } from '../../core/seo/page-head';
import { SITE_NAME } from '../../core/seo/structured-data';
import { hubPath } from '../../models/hub.models';
import { BROWSE_HEADING, BROWSE_LEDE, hubLinkWords } from '../hub/hub-words';
import { BrowseOutcome } from './browse-page.resolver';

/**
 * The public browse page (RP.1.18, BR-02): every category hub there is, grouped by kind — the page a hub's
 * breadcrumb leads to, the footer's "Browse", and the one place a crawler finds all of them from.
 *
 * A **library** of links rather than of cards: each row is a category and its count, which is all there is to know
 * before following it. The groups, their words, their order and every count are the server's.
 */
@Component({
  selector: 'pc-browse',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, PcButtonComponent, PcListShellComponent, PcPageHeadComponent],
  providers: [PageHead],
  templateUrl: './browse-page.component.html',
  styleUrl: './browse-page.component.scss',
})
export class BrowsePageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly head = inject(PageHead);
  private readonly origin = injectPublicOrigin();

  /** Where "Try again" goes: this page's own address, so a full load retries the read the server made. */
  protected readonly here = inject(Router).url;

  protected readonly heading = BROWSE_HEADING;
  protected readonly lede = BROWSE_LEDE;
  protected readonly hubLinkWords = hubLinkWords;
  protected readonly hubPath = hubPath;

  private readonly outcome = toSignal(this.route.data.pipe(map((data) => data['browse'] as BrowseOutcome)), {
    requireSync: true,
  });

  protected readonly groups = computed(() => {
    const outcome = this.outcome();
    return outcome.kind === 'ready' ? outcome.directory.groups : [];
  });

  protected readonly unavailable = computed(() => this.outcome().kind !== 'ready');

  constructor() {
    this.route.data.pipe(takeUntilDestroyed()).subscribe(() => {
      const unavailable = this.unavailable();
      const url = canonicalUrl('/browse', this.origin);
      this.head.show(
        {
          title: `${BROWSE_HEADING} · ${SITE_NAME}`,
          description: BROWSE_LEDE,
          canonical: url,

          // A page that could not load is not what a crawler should keep: the 503 says so, and so does this.
          noindex: unavailable,
          openGraph: unavailable
            ? null
            : { type: 'website', title: `${BROWSE_HEADING} · ${SITE_NAME}`, description: BROWSE_LEDE, url },
        },
        SITE_NAME,
      );
    });
    inject(DestroyRef).onDestroy(() => this.head.clear());
  }
}
