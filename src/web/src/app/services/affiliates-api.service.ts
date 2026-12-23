import { isPlatformServer } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { AffiliateLink, decodeAffiliateLinks } from '../models/affiliate.models';
import { Recipe } from '../models/recipe.models';
import { call } from './gateway-call';
import { BROWSER_READ_TIMEOUT_MS, SERVER_READ_TIMEOUT_MS } from './recipes-api.service';

/** The most of each kind Commerce answers for in one read. */
const MOST_ASKED = 100;

/**
 * Commerce's public reads of the affiliate links a page shows (GR-09, RP.4.6). On the server it calls Commerce directly
 * by service discovery, with no token, as every public read does; in the browser it calls the gateway. It is told what
 * the page is about and nothing about who is reading it.
 *
 * A Commerce that did not answer costs the links and never the page.
 */
@Injectable({ providedIn: 'root' })
export class AffiliatesApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  /** The links for what a recipe uses. A recipe that names nothing Commerce could know asks nothing. */
  forRecipe(recipe: Recipe): Promise<Outcome<readonly AffiliateLink[]>> {
    const equipment = recipe.taxonomy.equipment.map((term) => term.key);
    const ingredients = [
      ...new Set(
        recipe.ingredientGroups
          .flatMap((group) => group.lines)
          .map((line) => line.ingredientKey)
          .filter((key): key is string => key !== null),
      ),
    ].slice(0, MOST_ASKED);
    if (equipment.length === 0 && ingredients.length === 0) return Promise.resolve({ ok: true, value: [] });

    let params = new HttpParams();
    if (equipment.length > 0) params = params.set('equipment', equipment.join(','));
    if (ingredients.length > 0) params = params.set('ingredients', ingredients.join(','));
    return this.read('/api/v1/affiliates/for-recipe', params);
  }

  /** The active links among these, in the order asked for: what an article's products are drawn from. */
  byIds(ids: readonly string[]): Promise<Outcome<readonly AffiliateLink[]>> {
    if (ids.length === 0) return Promise.resolve({ ok: true, value: [] });
    return this.read('/api/v1/affiliates/links', new HttpParams().set('ids', ids.join(',')));
  }

  private read(path: string, params: HttpParams): Promise<Outcome<readonly AffiliateLink[]>> {
    const origin = this.server ? this.context?.commerceApiOrigin : '';
    if (origin === null || origin === undefined) return Promise.resolve({ ok: false, problem: NO_ANSWER });
    return call(
      this.http
        .get<unknown>(`${origin}${path}`, { params, transferCache: false })
        .pipe(timeout(this.server ? SERVER_READ_TIMEOUT_MS : BROWSER_READ_TIMEOUT_MS)),
      decodeAffiliateLinks,
    );
  }
}
