import { isPlatformServer } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { MeasuringSystem, Recipe, decodeRecipe } from '../models/recipe.models';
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

/** The serving counts Recipes scales a recipe to (RP.2.1, `ScalingLimits`): outside them the read is a 400. */
export const MIN_SERVINGS = 1;
export const MAX_SERVINGS = 100;

/**
 * The measuring system a page's `?units=` asks for (RP.2.2), or null when it asks for none the server would take, so a
 * mangled link reads the recipe as written rather than failing.
 */
export function unitsParam(value: string | null): MeasuringSystem | null {
  return value === 'us' || value === 'metric' ? value : null;
}

/**
 * The serving count a page's `?servings=` asks for, or null when it asks for none the server would take — absent,
 * not a whole number, or out of bounds — so a mangled link reads the recipe as written rather than failing.
 */
export function servingsParam(value: string | null): number | null {
  if (value === null || !/^\d{1,3}$/.test(value)) return null;
  const count = Number(value);
  return count >= MIN_SERVINGS && count <= MAX_SERVINGS ? count : null;
}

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

  /**
   * One published recipe by its slug, or the problem: 404 for one that is not public, whatever the reason. Given a
   * serving count, its ingredient lines come back scaled to it by the server (RP.2.1); the count is the caller's to
   * keep within {@link MIN_SERVINGS}–{@link MAX_SERVINGS}, outside which the read is a 400. Given a measuring system,
   * they come back in it (RP.2.2).
   */
  getRecipe(
    slug: string,
    servings: number | null = null,
    units: MeasuringSystem | null = null,
  ): Promise<Outcome<Recipe>> {
    const parts = [servings === null ? null : `servings=${servings}`, units === null ? null : `units=${units}`].filter(
      (part): part is string => part !== null,
    );
    const query = parts.length > 0 ? `?${parts.join('&')}` : '';
    const path = `/api/v1/recipes/${encodeURIComponent(slug)}${query}`;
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
