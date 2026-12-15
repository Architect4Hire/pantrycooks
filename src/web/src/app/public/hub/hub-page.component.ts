import { DestroyRef, ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardGridComponent,
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcListShellComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcRecipeCardComponent,
} from '@pantry-cooks/ui';

import { injectPublicOrigin } from '../../core/public-origin';
import { RecipeBoxStore } from '../../core/recipe-box/recipe-box.store';
import { canonicalUrl } from '../../core/seo/canonical';
import { PageHead } from '../../core/seo/page-head';
import { SITE_NAME, collectionPageStructuredData } from '../../core/seo/structured-data';
import { hubPath } from '../../models/hub.models';
import { RecipePictureComponent } from '../recipe/recipe-picture.component';
import { DIFFICULTY_WORDS, minutesWords, ratingCountWords } from '../recipe/recipe-words';
import { HubOutcome } from './hub-page.resolver';
import {
  BROWSE_TITLE,
  aboutWords,
  countWords,
  factRows,
  gridWords,
  hubLinkWords,
  narrowWords,
  seeAllWords,
  shownWords,
  siblingsHeading,
} from './hub-words';

/**
 * A public category hub (RP.1.18, BR-02): a **library** of one cuisine, main ingredient or occasion — its own
 * landing copy, its figures, a grid of recipe cards, and the hubs beside it. Served at `/cuisines/:key`,
 * `/ingredients/:key` and `/occasions/:key`, one indexable address each.
 *
 * The hub is read by {@link hubPageResolver} before the page renders, so the server's HTML holds the copy and the
 * cards and the page reads with JavaScript off; "See all" and every hub link are plain links.
 *
 * Everything on it is the server's: the heading, the copy, the counts, the order of the cards, which siblings to
 * offer and whether the page should be indexed at all. The page draws them and works nothing out
 * (`.claude/rules/frontend.md`).
 */
@Component({
  selector: 'pc-hub',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardGridComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcRecipeCardComponent,
    RecipePictureComponent,
  ],
  providers: [PageHead],
  templateUrl: './hub-page.component.html',
  styleUrl: './hub-page.component.scss',
})
export class HubPageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly head = inject(PageHead);
  private readonly origin = injectPublicOrigin();

  /** Where "Try again" goes: this page's own address, so a full load retries the read the server made. */
  protected readonly here = inject(Router).url;

  protected readonly browseTitle = BROWSE_TITLE;
  protected readonly browseAllWords = 'See every category';
  protected readonly aboutWords = aboutWords;
  protected readonly gridWords = gridWords;
  protected readonly shownWords = shownWords;
  protected readonly difficultyWords = DIFFICULTY_WORDS;
  protected readonly minutesWords = minutesWords;

  /** The count beside a card's stars, as the server counted it (CM-03, RP.3.7). */
  protected readonly ratingCountWords = ratingCountWords;
  protected readonly countWords = countWords;
  protected readonly hubLinkWords = hubLinkWords;
  protected readonly hubPath = hubPath;

  protected readonly outcome = toSignal(this.route.data.pipe(map((data) => data['hub'] as HubOutcome)), {
    requireSync: true,
  });

  protected readonly hub = computed(() => {
    const outcome = this.outcome();
    return outcome.kind === 'ready' ? outcome.hub : null;
  });

  /**
   * The hub's figures, or none for a hub with no recipes: there, "Recipes 0 · Tested 0 · Under 30 min 0" says
   * three times what the empty state below says once, so the empty state is where that hub's nothing is said.
   * Wherever the strip is drawn, every figure in it is drawn, a 0 included.
   */
  protected readonly facts = computed(() => {
    const hub = this.hub();
    return hub && hub.facts.recipes > 0 ? factRows(hub.facts) : [];
  });

  /** The words of the link into search: "see all" where there is more, "narrow" where there is not. */
  protected readonly searchWords = computed(() => {
    const hub = this.hub();
    if (!hub || hub.facts.recipes === 0) return null;
    return hub.facts.recipes > hub.recipes.length ? seeAllWords(hub.facts.recipes, hub.name) : narrowWords(hub.name);
  });

  protected readonly siblingsHeading = computed(() => {
    const hub = this.hub();
    return hub ? siblingsHeading(hub.kind) : '';
  });

  /**
   * The siblings nav names itself by the heading the page prints. Built from the hub rather than from a counter, so
   * the id the server wrote and the id the browser builds are the same one.
   */
  protected readonly siblingsId = computed(() => {
    const hub = this.hub();
    return hub ? `pc-hub-siblings-${hub.kind}-${hub.key}` : 'pc-hub-siblings';
  });

  /** The heading of a page that has no hub to show: one head serves every state (DESIGN-SYSTEM.md). */
  protected readonly heading = computed(() => {
    const outcome = this.outcome();
    switch (outcome.kind) {
      case 'ready':
        return outcome.hub.heading;
      case 'not-found':
        return 'There is no such category';
      default:
        return 'This category could not be loaded';
    }
  });

  /** Whether each card's recipe is in the account's recipe box (RP.1.19); `null` hides its toggle. */
  protected readonly box = inject(RecipeBoxStore);

  constructor() {
    // One read for the recipes on screen. Nothing on the server, and nothing for a visitor who is not signed in.
    effect(() => void this.box.watch(this.hub()?.recipes.map((recipe) => recipe.id) ?? []));

    // Written as the data arrives rather than from an effect, so the server has the head in hand before it
    // serializes the page.
    this.route.data.pipe(takeUntilDestroyed()).subscribe(() => {
      const hub = this.hub();
      if (!hub) {
        this.head.show({ title: `${this.heading()} · ${SITE_NAME}`, noindex: true }, SITE_NAME);
        return;
      }

      const url = canonicalUrl(hubPath(hub.kind, hub.key), this.origin);
      this.head.show(
        {
          title: `${hub.heading} · ${SITE_NAME}`,
          description: hub.lede,
          canonical: url,

          // A hub with no recipes is its copy and nothing else: a page worth answering and not worth indexing,
          // which the server decides and says (PC-215).
          noindex: !hub.indexable,
          openGraph: hub.indexable
            ? { type: 'website', title: `${hub.heading} · ${SITE_NAME}`, description: hub.lede, url }
            : null,
          structuredData: hub.indexable
            ? collectionPageStructuredData({
                url,
                origin: this.origin,
                name: hub.heading,
                description: hub.lede,
                breadcrumb: [
                  { name: BROWSE_TITLE, url: canonicalUrl('/browse', this.origin) },
                  { name: hub.heading, url },
                ],

                // Only the recipes this page shows, in its order: the rest are behind the search it stands for.
                items: hub.recipes.map((recipe) => ({
                  name: recipe.title,
                  url: canonicalUrl(`/recipes/${recipe.slug}`, this.origin),
                })),
              })
            : null,
        },
        SITE_NAME,
      );
    });
    inject(DestroyRef).onDestroy(() => this.head.clear());
  }
}
