import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import {
  PcAvatarComponent,
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCardGridComponent,
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcLightboxComponent,
  PcListShellComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcRatingComponent,
  PcRecipeCardComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { injectPublicOrigin } from '../../core/public-origin';
import { RecipeBoxStore } from '../../core/recipe-box/recipe-box.store';
import { canonicalUrl } from '../../core/seo/canonical';
import { PageHead } from '../../core/seo/page-head';
import { SITE_NAME, profilePageStructuredData } from '../../core/seo/structured-data';
import { MadeItPicture } from '../../models/made-it.models';
import { ProfileMadeIt, ProfileRecipe, ProfileReview } from '../../models/profile.models';
import { ProfilesApiService } from '../../services/profiles-api.service';
import { RecipePictureComponent } from '../recipe/recipe-picture.component';
import { madeOnWords, ratingCountWords } from '../recipe/recipe-words';
import { ProfileOutcome } from './profile-page.resolver';
import {
  madeItCountWords,
  onWords,
  profilePath,
  recipeCountWords,
  reviewCountWords,
  sectionHeading,
  sinceWords,
  starsWords,
} from './profile-words';

/**
 * A cook's public profile (CM-08, RP.3.9): a **detail page** about one person — their name, the sentence they wrote,
 * their picture, and what they have made public: their recipes, their reviews, the check-ins in the galleries, and
 * the areas their collections and badges will fill.
 *
 * **Only what the account chose to make public.** Everything on this page is the reading a moderator passed and
 * content that is already public elsewhere; the page asks for nothing else and there is nothing else in the answer
 * (`.claude/rules/community.md`, "A private profile shows nothing beyond the display name" arrives with RP.3.10).
 *
 * **In the server HTML.** The profile and the first page of each section are read when the page renders, so it reads
 * with JavaScript off (`.claude/rules/seo-ssr.md`); each "Show more" reads the next page in the browser. Nothing
 * personal to the visitor is on it at all, so there is nothing here to hydrate.
 */
@Component({
  selector: 'pc-profile',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcAvatarComponent,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCardGridComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcLightboxComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcRatingComponent,
    PcRecipeCardComponent,
    PcTopicCardComponent,
    RecipePictureComponent,
  ],
  providers: [PageHead],
  templateUrl: './profile-page.component.html',
  styleUrl: './profile-page.component.scss',
})
export class ProfilePageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly head = inject(PageHead);
  private readonly origin = injectPublicOrigin();
  private readonly api = inject(ProfilesApiService);

  /** Where "Try again" goes: this page's own address, so a full load retries the read the server made. */
  protected readonly here = inject(Router).url;

  protected readonly sinceWords = sinceWords;
  protected readonly sectionHeading = sectionHeading;
  protected readonly starsWords = starsWords;
  protected readonly onWords = onWords;
  protected readonly madeOnWords = madeOnWords;
  protected readonly ratingCountWords = ratingCountWords;
  protected readonly recipeCountWords = recipeCountWords;
  protected readonly reviewCountWords = reviewCountWords;
  protected readonly madeItCountWords = madeItCountWords;

  protected readonly outcome = toSignal(this.route.data.pipe(map((data) => data['profile'] as ProfileOutcome)), {
    requireSync: true,
  });

  protected readonly profile = computed(() => {
    const outcome = this.outcome();
    return outcome.kind === 'ready' ? outcome.profile : null;
  });

  /** The picture shown large, or null. One at a time: `pc-lightbox` knows one picture. */
  protected readonly enlarged = signal<{ readonly picture: MadeItPicture; readonly madeOn: string } | null>(null);

  /** The rows read in the browser since, per section; the first page of each is always the server's. */
  private readonly moreRecipes = signal<readonly ProfileRecipe[]>([]);
  private readonly moreReviews = signal<readonly ProfileReview[]>([]);
  private readonly moreMadeIts = signal<readonly ProfileMadeIt[]>([]);
  private readonly recipeCursor = signal<string | null>(null);
  private readonly reviewCursor = signal<string | null>(null);
  private readonly madeItCursor = signal<string | null>(null);
  private readonly recipesRead = signal(false);
  private readonly reviewsRead = signal(false);
  private readonly madeItsRead = signal(false);

  /** Which section is in flight, so one button at a time says it is busy and the others stay pressable. */
  protected readonly loading = signal<'recipes' | 'reviews' | 'made-its' | null>(null);
  protected readonly failed = signal<'recipes' | 'reviews' | 'made-its' | null>(null);

  protected readonly recipes = computed(() => [...(this.profile()?.recipes.recipes ?? []), ...this.moreRecipes()]);
  protected readonly reviews = computed(() => [...(this.profile()?.reviews.reviews ?? []), ...this.moreReviews()]);
  protected readonly madeIts = computed(() => [...(this.profile()?.madeIts.madeIts ?? []), ...this.moreMadeIts()]);

  protected readonly nextRecipes = computed(() =>
    this.recipesRead() ? this.recipeCursor() : (this.profile()?.recipes.nextCursor ?? null),
  );

  protected readonly nextReviews = computed(() =>
    this.reviewsRead() ? this.reviewCursor() : (this.profile()?.reviews.nextCursor ?? null),
  );

  protected readonly nextMadeIts = computed(() =>
    this.madeItsRead() ? this.madeItCursor() : (this.profile()?.madeIts.nextCursor ?? null),
  );

  /** The heading of a page that has no profile to show: one head serves every state (DESIGN-SYSTEM.md). */
  protected readonly heading = computed(() => {
    const outcome = this.outcome();
    switch (outcome.kind) {
      case 'ready':
        return outcome.profile.displayName;
      case 'not-found':
        return 'There is no such cook here';
      default:
        return 'This profile could not be loaded';
    }
  });

  /** Whether each card's recipe is in the account's recipe box (RP.1.19); `null` hides its toggle. */
  protected readonly box = inject(RecipeBoxStore);

  protected show(madeIt: ProfileMadeIt, picture: MadeItPicture): void {
    this.enlarged.set({ picture, madeOn: madeIt.madeOn });
  }

  protected async showMoreRecipes(): Promise<void> {
    const handle = this.profile()?.handle;
    const from = this.nextRecipes();
    if (!handle || from === null || this.loading() !== null) return;

    this.loading.set('recipes');
    this.failed.set(null);

    const answer = await this.api.getRecipes(handle, from);

    this.loading.set(null);
    if (!answer.ok) {
      this.failed.set('recipes');
      return;
    }

    this.recipesRead.set(true);
    this.moreRecipes.update((held) => [...held, ...answer.value.recipes]);
    this.recipeCursor.set(answer.value.nextCursor);
  }

  protected async showMoreReviews(): Promise<void> {
    const handle = this.profile()?.handle;
    const from = this.nextReviews();
    if (!handle || from === null || this.loading() !== null) return;

    this.loading.set('reviews');
    this.failed.set(null);

    const answer = await this.api.getReviews(handle, from);

    this.loading.set(null);
    if (!answer.ok) {
      this.failed.set('reviews');
      return;
    }

    this.reviewsRead.set(true);
    this.moreReviews.update((held) => [...held, ...answer.value.reviews]);
    this.reviewCursor.set(answer.value.nextCursor);
  }

  protected async showMoreMadeIts(): Promise<void> {
    const handle = this.profile()?.handle;
    const from = this.nextMadeIts();
    if (!handle || from === null || this.loading() !== null) return;

    this.loading.set('made-its');
    this.failed.set(null);

    const answer = await this.api.getMadeIts(handle, from);

    this.loading.set(null);
    if (!answer.ok) {
      this.failed.set('made-its');
      return;
    }

    this.madeItsRead.set(true);
    this.moreMadeIts.update((held) => [...held, ...answer.value.madeIts]);
    this.madeItCursor.set(answer.value.nextCursor);
  }

  constructor() {
    // One read for the recipes on screen. Nothing on the server, and nothing for a visitor who is not signed in.
    effect(() => void this.box.watch(this.recipes().map((recipe) => recipe.recipeId)));

    // Written as the data arrives rather than from an effect, so the server has the head in hand before it
    // serializes the page.
    this.route.data.pipe(takeUntilDestroyed()).subscribe(() => {
      const profile = this.profile();
      if (!profile) {
        this.head.show({ title: `${this.heading()} · ${SITE_NAME}`, noindex: true }, SITE_NAME);
        return;
      }

      const url = canonicalUrl(profilePath(profile.handle), this.origin);

      // The picture's own renditions, widest first, and nothing worked out here: a crawler is shown the pictures the
      // page shows.
      const renditions = [...(profile.picture?.sources ?? [])]
        .flatMap((source) => source.renditions)
        .sort((first, second) => second.width - first.width);

      const images = renditions.map((rendition) => canonicalUrl(rendition.url, this.origin));
      const picture = profile.picture;
      const widest = renditions[0];

      this.head.show(
        {
          title: `${profile.displayName} · ${SITE_NAME}`,
          description: profile.bio ?? sinceWords(profile.publishedAt),
          canonical: url,
          openGraph: {
            type: 'profile',
            title: `${profile.displayName} · ${SITE_NAME}`,
            description: profile.bio ?? sinceWords(profile.publishedAt),
            url,
            image:
              picture && widest
                ? {
                    url: images[0],
                    width: widest.width,
                    height: widest.height,

                    // The uploader's own words, or nothing: never made up from a name (`.claude/rules/media.md`).
                    alt: picture.altText,
                  }
                : null,
          },
          structuredData: profilePageStructuredData({
            url,
            origin: this.origin,
            name: profile.displayName,
            description: profile.bio,
            images,
            dateCreated: profile.publishedAt,
          }),
        },
        SITE_NAME,
      );
    });

    inject(DestroyRef).onDestroy(() => this.head.clear());
  }
}
