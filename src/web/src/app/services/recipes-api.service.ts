import { isPlatformServer } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { Recipe, decodeRecipe } from '../models/recipe.models';
import { call } from './gateway-call';

/**
 * How long the server waits for Recipes before it renders the page as unavailable. A public page reads each service
 * with a timeout of its own (`.claude/rules/seo-ssr.md`, "Rendering"); the recipe is the page's one required read, so
 * this is the page's whole budget for it.
 */
export const SERVER_READ_TIMEOUT_MS = 3000;

/**
 * How long the browser waits before it shows the page as unavailable. The read blocks the navigation, so a Recipes that
 * never answers would otherwise leave the previous page on screen with nothing said. Longer than the server's: a
 * phone on a slow network is not a failure.
 */
export const BROWSER_READ_TIMEOUT_MS = 10000;

/**
 * Recipes' public read (RP.1.2), for the recipe page (RP.1.10).
 *
 * On the server it calls Recipes directly, at the origin `server.ts` found by service discovery, with no token: the
 * route is `[AllowAnonymous]`, and the SSR host never acts as anyone (`.claude/rules/auth.md`). In the browser it
 * calls the gateway, like every other read. Neither answer goes into Angular's HTTP transfer cache: the page hands
 * the decoded outcome to the browser itself, keyed by slug, because the server's absolute URL and the browser's
 * relative one would never meet under one key, and a cache of successes cannot carry a not-found.
 */
@Injectable({ providedIn: 'root' })
export class RecipesApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  /** One published recipe by its slug, or the problem: 404 for one that is not public, whatever the reason. */
  getRecipe(slug: string): Promise<Outcome<Recipe>> {
    const path = `/api/v1/recipes/${encodeURIComponent(slug)}`;
    if (!this.server) {
      return call(
        this.http.get<unknown>(path, { transferCache: false }).pipe(timeout(BROWSER_READ_TIMEOUT_MS)),
        decodeRecipe,
      );
    }

    const origin = this.context?.recipesApiOrigin;
    if (!origin) return Promise.resolve({ ok: false, problem: NO_ANSWER });
    return call(
      this.http.get<unknown>(`${origin}${path}`, { transferCache: false }).pipe(timeout(SERVER_READ_TIMEOUT_MS)),
      decodeRecipe,
    );
  }
}
