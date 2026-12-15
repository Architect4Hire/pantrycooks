import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  PLATFORM_ID,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import {
  PcButtonComponent,
  PcCardGridComponent,
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcListShellComponent,
  PcPageHeadComponent,
  PcRecipeCardComponent,
  PcSearchFieldComponent,
  PcToolbarComponent,
} from '@pantry-cooks/ui';

import { injectPublicOrigin } from '../../core/public-origin';
import { canonicalUrl } from '../../core/seo/canonical';
import { RecipeBoxStore } from '../../core/recipe-box/recipe-box.store';
import { PageHead } from '../../core/seo/page-head';
import { SITE_NAME } from '../../core/seo/structured-data';
import { HomeFeedRow } from '../../models/home.models';
import { HomeApiService } from '../../services/home-api.service';
import { SessionService } from '../../services/session.service';
import { RecipePictureComponent } from '../recipe/recipe-picture.component';
import { DIFFICULTY_WORDS, minutesWords, ratingCountWords } from '../recipe/recipe-words';
import { HomeOutcome } from './home-page.resolver';
import { HOME_LEDE, HOME_TITLE, moreWords } from './home-words';

/**
 * The public home page (RP.1.17, BR-01): a **library** of rows — the week's most popular, the season's, and the
 * test kitchen's — each a grid of recipe cards out of Search's own copy, with the search box above them. A row of
 * cards is a grid and not masonry: a cook scanning a shelf of pictures reads along the rows
 * (DESIGN-SYSTEM.md, "A grid of cards").
 *
 * The feed is read by {@link homePageResolver} before the page renders, so the server's HTML holds the rows and the
 * page reads with JavaScript off; the search box is a plain GET to `/search` and "See all" links are plain links.
 *
 * **Nothing personal is in the server's HTML** (`.claude/rules/seo-ssr.md`). The page the server writes is identical
 * for every visitor. Once the browser knows the visitor is signed in, the page asks Search for that visitor's own
 * first row and swaps it in, in place of the row that row says it stands in for; today Search has no personal signal
 * it may hold, so the row it answers is the popular one and says so in its own words (PC-204). A failed swap, or one
 * that does not say what it is standing in for, leaves the page exactly as it was.
 *
 * Every row's heading, order and recipes are the server's. The page draws the rows it is given, in the order it is
 * given them, and works nothing out.
 */
@Component({
  selector: 'pc-home',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcButtonComponent,
    PcCardGridComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcListShellComponent,
    PcPageHeadComponent,
    PcRecipeCardComponent,
    PcSearchFieldComponent,
    PcToolbarComponent,
    RecipePictureComponent,
  ],
  providers: [PageHead],
  templateUrl: './home.component.html',
  styleUrl: './home.component.scss',
})
export class HomeComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly api = inject(HomeApiService);
  private readonly sessions = inject(SessionService);
  private readonly head = inject(PageHead);
  private readonly origin = injectPublicOrigin();
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));

  protected readonly title = HOME_TITLE;
  protected readonly lede = HOME_LEDE;
  protected readonly difficultyWords = DIFFICULTY_WORDS;
  protected readonly minutesWords = minutesWords;

  /** The count beside a card's stars, as the server counted it (CM-03, RP.3.7). */
  protected readonly ratingCountWords = ratingCountWords;
  protected readonly moreWords = moreWords;

  private readonly outcome = toSignal(this.route.data.pipe(map((data) => data['home'] as HomeOutcome)), {
    requireSync: true,
  });

  /** The visitor's own first row, once the browser has asked for it. Null until then, and after a failed ask. */
  private readonly personal = signal<HomeFeedRow | null>(null);

  /** Asked once a session: a second answer would replace the row with the same one. */
  private asked = false;

  protected readonly rows = computed<readonly HomeFeedRow[]>(() => {
    const outcome = this.outcome();
    if (outcome.kind !== 'ready') return [];
    const own = this.personal();
    if (own === null) return outcome.feed.rows;

    // The visitor's own row replaces the row it says it stands in for, rather than joining it, so the same recipes
    // are never shown twice under two headings (PC-204). Which row that is comes from the answer's `fallbackOf`,
    // not from its position: the server decides the order, and the page does not assume what is first.
    const replaces = outcome.feed.rows.findIndex((row) => row.key === own.fallbackOf);
    return replaces < 0
      ? [own, ...outcome.feed.rows]
      : outcome.feed.rows.map((row, at) => (at === replaces ? own : row));
  });

  protected readonly unavailable = computed(() => this.outcome().kind !== 'ready');

  /** Whether each card's recipe is in the account's recipe box (RP.1.19); `null` hides its toggle. */
  protected readonly box = inject(RecipeBoxStore);

  constructor() {
    // One read for the recipes on screen. Nothing on the server, and nothing for a visitor who is not signed in.
    effect(() => void this.box.watch(this.rows().flatMap((row) => row.recipes.map((recipe) => recipe.id))));

    // Written as the data arrives rather than from an effect, so the server has the head in hand before it
    // serializes the page.
    this.route.data.pipe(takeUntilDestroyed()).subscribe(() => {
      const unavailable = this.unavailable();
      this.head.show(
        {
          title: `${HOME_TITLE} · ${SITE_NAME}`,
          description: HOME_LEDE,
          canonical: canonicalUrl('/', this.origin),

          // A page that could not load is not what a crawler should keep: the 503 says so, and so does this.
          noindex: unavailable,
          openGraph: unavailable
            ? null
            : {
                type: 'website',
                title: `${HOME_TITLE} · ${SITE_NAME}`,
                description: HOME_LEDE,
                url: canonicalUrl('/', this.origin),
              },
        },
        SITE_NAME,
      );
    });
    inject(DestroyRef).onDestroy(() => this.head.clear());

    // The session is checked by the site header after render; this reacts to its answer. The browser only: the SSR
    // host never receives the session (`.claude/rules/auth.md`), and the check here says so rather than trusting it.
    effect(() => {
      if (!this.browser || this.sessions.session().status !== 'signed-in' || this.asked) return;
      this.asked = true;
      void this.askForTheirOwnRow();
    });
  }

  private async askForTheirOwnRow(): Promise<void> {
    const answer = await this.api.feed(true);
    if (!answer.ok || answer.value.rows.length === 0) return;

    // Only a row the server marked as the visitor's own is swapped in, and only when it says in words what it is:
    // a popularity list under the heading "For you" with nothing to explain it would be a page that misleads. The
    // words are the server's lede; `fallbackOf` is the same fact for the page to act on (PC-204).
    const own = answer.value.rows.find((row) => row.key === 'for-you');
    if (!own || !own.lede) return;
    this.personal.set(own);
  }
}
