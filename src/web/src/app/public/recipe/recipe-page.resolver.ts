import { isPlatformServer } from '@angular/common';
import { PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey } from '@angular/core';
import { RedirectCommand, ResolveFn, Router } from '@angular/router';

import { Recipe } from '../../models/recipe.models';
import { RecipesApiService } from '../../services/recipes-api.service';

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
    }
  /** Not public — never published, a draft, hidden, retired, or no such slug. Recipes answers them all alike. */
  | { readonly kind: 'not-found' }
  /** Recipes did not answer, or answered in a way the page cannot read. */
  | { readonly kind: 'unavailable' };

/** How long a crawler is asked to wait before it tries an unavailable page again, in seconds. */
export const UNAVAILABLE_RETRY_AFTER_SECONDS = 120;

const REDIRECT_STATUSES = new Set([301, 302, 303, 307, 308]);

/** The key the server hands a page's outcome to the browser under, so hydration never reads Recipes a second time. */
export const recipePageKey = (slug: string) => makeStateKey<RecipePage>(`pc-recipe-page:${slug}`);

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
 */
export const recipePageResolver: ResolveFn<RecipePage> = async (route) => {
  const slug = route.paramMap.get('slug') ?? '';
  const server = isPlatformServer(inject(PLATFORM_ID));
  const transfer = inject(TransferState);
  const response = inject(RESPONSE_INIT, { optional: true });
  const router = inject(Router);
  const api = inject(RecipesApiService);
  const key = recipePageKey(slug);

  let page: RecipePage;
  const handed = transfer.get(key, null);
  if (handed) {
    // In the browser a handed outcome is read once. On the server it is the one this resolver left for itself
    // on a redirect, and it is kept to be handed on to the browser.
    if (!server) transfer.remove(key);
    page = handed;
  } else {
    const answer = await api.getRecipe(slug);
    page = answer.ok
      ? { kind: 'ready', recipe: answer.value, readAt: new Date().toISOString() }
      : answer.problem.status === 404 || answer.problem.status === 400
        ? { kind: 'not-found' }
        : { kind: 'unavailable' };
  }

  if (page.kind === 'ready' && page.recipe.redirectedFromSlug !== null) {
    // The router navigates to the canonical slug next and this resolver runs again for it: leave it the recipe in
    // hand, so Recipes is read once, and leave the status alone there, so the response stays a 301.
    transfer.set(recipePageKey(page.recipe.slug), {
      kind: 'ready',
      recipe: { ...page.recipe, redirectedFromSlug: null },
      readAt: page.readAt,
    });
    if (response) response.status = 301;
    return new RedirectCommand(router.createUrlTree(['/recipes', page.recipe.slug]), { replaceUrl: true });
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
