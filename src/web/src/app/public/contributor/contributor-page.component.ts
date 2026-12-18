import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import {
  PcAvatarComponent,
  PcBackLinkComponent,
  PcButtonComponent,
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { injectPublicOrigin } from '../../core/public-origin';
import { canonicalUrl } from '../../core/seo/canonical';
import { PageHead } from '../../core/seo/page-head';
import { SITE_NAME, profilePageStructuredData } from '../../core/seo/structured-data';
import { ContributorOutcome } from './contributor-page.resolver';
import { ORIGIN_SITE_WORDS, ORIGIN_WORDS, contributorPath, sinceWords } from './contributor-words';

/**
 * A contributor's public page (ED-09, RP.4.3): a **detail page** about one person the editorial desk credits — the
 * name a reader sees, the sentence under it, where they come from, and their own site where they have one.
 *
 * **This page is what a byline links to**, and it exists only while the desk has published it: a page that is a
 * draft, with an editor, approved and waiting for a publisher, or archived answers the same 404 as an address nobody
 * has taken, which is the prompt's own restriction (`.claude/rules/community.md`, "Bylines link to a profile only
 * when it is public").
 *
 * **A contributor is not a cook.** A cook's profile is Community's, written by the account about itself (CM-08,
 * RP.3.9); this is the desk's page about somebody it credits, who may be a PantryPress creator with no PantryCooks
 * account at all.
 *
 * **In the server HTML**, read before the page renders, so it reads with JavaScript off
 * (`.claude/rules/seo-ssr.md`). Nothing personal to the visitor is on it, so there is nothing here to hydrate.
 */
@Component({
  selector: 'pc-contributor',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcAvatarComponent,
    PcBackLinkComponent,
    PcButtonComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcTopicCardComponent,
  ],
  providers: [PageHead],
  templateUrl: './contributor-page.component.html',
  styleUrl: './contributor-page.component.scss',
})
export class ContributorPageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly head = inject(PageHead);
  private readonly origin = injectPublicOrigin();

  /** Where "Try again" goes: this page's own address, so a full load retries the read the server made. */
  protected readonly here = inject(Router).url;

  protected readonly originWords = ORIGIN_WORDS;
  protected readonly siteWords = ORIGIN_SITE_WORDS;
  protected readonly sinceWords = sinceWords;

  protected readonly outcome = toSignal(
    this.route.data.pipe(map((data) => data['contributor'] as ContributorOutcome)),
    { requireSync: true },
  );

  protected readonly contributor = computed(() => {
    const outcome = this.outcome();
    return outcome.kind === 'ready' ? outcome.contributor : null;
  });

  /** The heading of a page that has nobody to show: one head serves every state (DESIGN-SYSTEM.md). */
  protected readonly heading = computed(() => {
    const outcome = this.outcome();
    switch (outcome.kind) {
      case 'ready':
        return outcome.contributor.name;
      case 'not-found':
        return 'There is nobody at this address';
      default:
        return 'This page could not be loaded';
    }
  });

  constructor() {
    // Written as the data arrives rather than from an effect, so the server has the head in hand before it
    // serializes the page.
    this.route.data.pipe(takeUntilDestroyed()).subscribe(() => {
      const contributor = this.contributor();

      if (!contributor) {
        this.head.show({ title: `${this.heading()} · ${SITE_NAME}`, noindex: true }, SITE_NAME);
        return;
      }

      const url = canonicalUrl(contributorPath(contributor.slug), this.origin);
      const description = contributor.bio ?? ORIGIN_WORDS[contributor.origin];
      const title = `${contributor.name} · ${SITE_NAME}`;

      this.head.show(
        {
          title,
          description,
          canonical: url,
          openGraph: { type: 'profile', title, description, url, image: null },
          structuredData: profilePageStructuredData({
            url,
            origin: this.origin,
            name: contributor.name,
            description: contributor.bio,

            // No picture: a contributor's page carries none until a prompt gives Editorial a Media projection, and
            // alt text is never made up from a name (`.claude/rules/media.md`).
            images: [],
            dateCreated: contributor.publishedAt ?? '',

            // Their own site, where the desk named one: the same link the page shows and nothing more.
            sameAs: contributor.externalUrl ? [contributor.externalUrl] : [],
          }),
        },
        SITE_NAME,
      );
    });
  }
}
