import { isPlatformServer } from '@angular/common';
import { PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey } from '@angular/core';
import { RedirectCommand, ResolveFn, Router } from '@angular/router';

import { AdSlot } from '../../models/ad.models';
import { AffiliateLink } from '../../models/affiliate.models';
import { RecipeMadeIts } from '../../models/made-it.models';
import { MeasuringSystem, Recipe } from '../../models/recipe.models';
import { RecipeReviews } from '../../models/review.models';
import { AdsApiService } from '../../services/ads-api.service';
import { AffiliatesApiService } from '../../services/affiliates-api.service';
import { MadeItsApiService } from '../../services/made-its-api.service';
import { RecipesApiService, servingsParam, unitsParam } from '../../services/recipes-api.service';
import { ReviewsApiService } from '../../services/reviews-api.service';

/** What the recipe page shows: the recipe, or why there is none. */
export type RecipePage =
  | {
      readonly kind: 'ready';
      readonly recipe: Recipe;
      /**
       * When Recipes answered, as an ISO instant. The diet and allergen labels are worked out on every read, so this
       * is the moment they are true as of, which a printed copy says (RP.1.11, PC-167). Taken once, where the read
       * is, and handed to the browser with the recipe, so the server's page and the hydrated one agree.
       */
      readonly readAt: string;
      /**
       * The recipe's ratings and the first page of its published reviews (CM-03, RP.3.7), or null when Community did
       * not answer — the page then says the reviews could not be loaded and still renders the recipe, because the
       * recipe is the page's one required read (`.claude/rules/seo-ssr.md`, "Rendering").
       */
      readonly reviews: RecipeReviews | null;
      /**
       * The recipe's made-it figures and the first page of its gallery (CM-04, RP.3.8), or null when Community did
       * not answer — the page then says so where the gallery is and still renders the recipe.
       */
      readonly madeIts: RecipeMadeIts | null;
      /**
       * The affiliate links for what the recipe uses (GR-09, RP.4.6). Empty when there are none, when Commerce did not
       * answer, and always in cook mode, which shows nothing to buy.
       */
      readonly affiliates: readonly AffiliateLink[];
      /** The ad slots this page draws (MN-01, RP.4.7), read with it so their space is reserved. Always empty in cook mode. */
      readonly ads: readonly AdSlot[];
    }
  /** Not public — never published, a draft, hidden, retired, or no such slug. Recipes answers them all alike. */
  | { readonly kind: 'not-found' }
  /** Recipes did not answer, or answered in a way the page cannot read. */
  | { readonly kind: 'unavailable' };

/** Cook mode's route (RP.2.3), which reads its recipe through this resolver. */
export const COOK_PATH = 'recipes/:slug/cook';

/** How long a crawler is asked to wait before it tries an unavailable page again, in seconds. */
export const UNAVAILABLE_RETRY_AFTER_SECONDS = 120;

export const REDIRECT_STATUSES = new Set([301, 302, 303, 307, 308]);

/**
 * The key the server hands a page's outcome to the browser under, so hydration never reads Recipes a second time. A
 * scaled page (`?servings=6`, RP.2.1) is a different answer, so it is a different key.
 */
export const recipePageKey = (slug: string, servings: number | null = null, units: MeasuringSystem | null = null) =>
  makeStateKey<RecipePage>(
    `pc-recipe-page:${slug}${servings === null ? '' : `:${servings}`}${units === null ? '' : `:${units}`}`,
  );

/**
 * Reads the recipe before the page renders, on the server and in the browser alike, so the page is never drawn
 * half-loaded and hydration finds exactly the markup the server wrote (RP.1.10).
 *
 * - A retired slug is a **301** to the canonical one (RC-01, PC-99): Recipes answers it with `redirectedFromSlug`,
 *   and the server's response takes the status before the router redirects (`@angular/ssr` reads it from
 *   `RESPONSE_INIT`).
 * - A recipe that is not public is a **404**, and Recipes says nothing about why, so neither does the page.
 * - A Recipes that did not answer is a **503** with `Retry-After`, so a crawler comes back rather than dropping the
 *   page; the browser shows that it could not load.
 *
 * The server hands its outcome to the browser through `TransferState`, which the browser reads once and removes: a
 * later navigation to the same recipe reads it afresh.
 *
 * A page opened as `?servings=6` is read scaled (RP.2.1), on the server too, so a shared link and a page with
 * JavaScript off both show the amounts for six; a count the server would refuse is ignored and the recipe read as
 * written. A press of the servings stepper reads again from the page itself, not through here: a failed scaling must
 * not turn the whole page into an error.
 */
export const recipePageResolver: ResolveFn<RecipePage> = async (route) => {
  const slug = route.paramMap.get('slug') ?? '';
  const servings = servingsParam(route.queryParamMap.get('servings'));
  const units = unitsParam(route.queryParamMap.get('units'));
  const server = isPlatformServer(inject(PLATFORM_ID));
  const transfer = inject(TransferState);
  const response = inject(RESPONSE_INIT, { optional: true });
  const router = inject(Router);
  const api = inject(RecipesApiService);
  const reviewsApi = inject(ReviewsApiService);
  const madeItsApi = inject(MadeItsApiService);
  const affiliatesApi = inject(AffiliatesApiService);
  const adsApi = inject(AdsApiService);
  const cook = route.routeConfig?.path === COOK_PATH;
  const key = recipePageKey(slug, servings, units);

  let page: RecipePage;
  const handed = transfer.get(key, null);
  if (handed) {
    // In the browser a handed outcome is read once. On the server it is the one this resolver left for itself
    // on a redirect, and it is kept to be handed on to the browser.
    if (!server) transfer.remove(key);
    page = handed;
  } else {
    const answer = await api.getRecipe(slug, servings, units);

    // Community keys a recipe's reviews and its check-ins on the recipe's id, which only Recipes' answer carries, so
    // these reads wait for it rather than running beside it (RP.3.7). They run beside *each other*: both are
    // Community's, both are sections of this page, and one waiting for the other would add its whole latency to the
    // render for nothing. Their own timeouts, and their own failures: a Community that did not answer renders a
    // placeholder where each section is, never a page that failed. Commerce's links (RP.4.6) run beside them by the
    // same rule: what a recipe uses is in Recipes' answer. So does which ad slots a recipe has (RP.4.7), so a recipe that
    // is not there costs no read. Cook mode reads through here too, is sold nothing and shows no ads.
    const [reviews, madeIts, affiliates, ads] = answer.ok
      ? await Promise.all([
          reviewsApi.getReviews(answer.value.id),
          madeItsApi.getMadeIts(answer.value.id),
          cook ? null : affiliatesApi.forRecipe(answer.value),
          cook ? null : adsApi.slots('recipe'),
        ])
      : [null, null, null, null];

    page = answer.ok
      ? {
          kind: 'ready',
          recipe: answer.value,
          readAt: new Date().toISOString(),
          reviews: reviews?.ok ? reviews.value : null,
          madeIts: madeIts?.ok ? madeIts.value : null,
          affiliates: affiliates?.ok ? affiliates.value : [],
          ads: ads?.ok ? ads.value : [],
        }
      : answer.problem.status === 404 || answer.problem.status === 400
        ? { kind: 'not-found' }
        : { kind: 'unavailable' };
  }

  if (page.kind === 'ready' && page.recipe.redirectedFromSlug !== null) {
    // The router navigates to the canonical slug next and this resolver runs again for it: leave it the recipe in
    // hand, so Recipes is read once, and leave the status alone there, so the response stays a 301.
    transfer.set(recipePageKey(page.recipe.slug, servings, units), {
      kind: 'ready',
      recipe: { ...page.recipe, redirectedFromSlug: null },
      readAt: page.readAt,
      reviews: page.reviews,
      madeIts: page.madeIts,
      affiliates: page.affiliates,
      ads: page.ads,
    });
    if (response) response.status = 301;
    // Cook mode (RP.2.3) reads through here too, and its 301 keeps it in cook mode, on the same step.
    const step = route.queryParamMap.get('step');
    const queryParams = {
      ...(servings === null ? {} : { servings }),
      ...(units === null ? {} : { units }),
      ...(cook && step !== null ? { step } : {}),
    };
    const path = cook ? ['/recipes', page.recipe.slug, 'cook'] : ['/recipes', page.recipe.slug];
    return new RedirectCommand(router.createUrlTree(path, { queryParams }), { replaceUrl: true });
  }

  if (server) transfer.set(key, page);
  if (response && !REDIRECT_STATUSES.has(response.status ?? 200)) {
    response.status = page.kind === 'ready' ? 200 : page.kind === 'not-found' ? 404 : 503;
    if (page.kind === 'unavailable' && response.headers instanceof Headers) {
      response.headers.set('Retry-After', String(UNAVAILABLE_RETRY_AFTER_SECONDS));
    }
  }
  return page;
};
