import { isPlatformServer } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import { SearchPage, SearchResult, SearchSort, decodeSearchCards, decodeSearchPage } from '../models/search.models';
import { BROWSER_READ_TIMEOUT_MS, SERVER_READ_TIMEOUT_MS } from './recipes-api.service';
import { call } from './gateway-call';

/**
 * What a search asks for: the words, the order, the ingredients in and out (RP.1.15), the facet values in force
 * (RP.1.16) and, after the first page, the cursor the server handed back.
 */
export interface SearchRequest {
  readonly q: string;
  readonly sort: SearchSort;
  /** Ingredients every recipe has, as the cook named them; the server reads them. */
  readonly include: readonly string[];
  /** Ingredients no recipe has. */
  readonly exclude: readonly string[];
  readonly cursor: string | null;
  /**
   * The facet values in force (RP.1.16), by the facet's request parameter: `{ diet: ['vegan'], cuisine: ['italian'] }`.
   * A facet with none is absent. What a facet offers is the server's; the page sends back what it was given.
   */
  readonly facets: SearchFacetSelection;
}

/** The facet values in force, by facet parameter. */
export type SearchFacetSelection = Readonly<Record<string, readonly string[]>>;

/**
 * The facets a search page sends, in the order the panel shows them. The server answers which facets exist and what
 * each offers; this is the list the page reads out of the address and sends back, and the panel is drawn from the
 * answer. Main ingredient and occasion arrived with the hubs (RP.1.18), which link into the search by them.
 */
export const SEARCH_FACETS: readonly string[] = [
  'time',
  'diet',
  'without',
  'cuisine',
  'course',
  'mainIngredient',
  'occasion',
  'equipment',
  'difficulty',
];

/**
 * Search's public read (RP.1.13), for the search page. On the server it calls Search directly, at the origin
 * `server.ts` found by service discovery, with no token: the route is `[AllowAnonymous]` and the SSR host never acts as
 * anyone (`.claude/rules/auth.md`). In the browser — "Load more", a new search — it calls the gateway. Neither answer
 * goes into Angular's HTTP transfer cache: the page hands its decoded outcome to the browser itself, as the recipe
 * page does (PC-157).
 */
@Injectable({ providedIn: 'root' })
export class SearchApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  search(request: SearchRequest): Promise<Outcome<SearchPage>> {
    let params = new HttpParams();
    if (request.q) params = params.set('q', request.q);
    if (request.sort !== 'relevance') params = params.set('sort', request.sort);
    if (request.cursor) params = params.set('cursor', request.cursor);
    for (const word of request.include) params = params.append('include', word);
    for (const word of request.exclude) params = params.append('exclude', word);
    for (const facet of SEARCH_FACETS) {
      for (const value of request.facets[facet] ?? []) params = params.append(facet, value);
    }
    const path = '/api/v1/search/recipes';

    if (!this.server) {
      return call(
        this.http.get<unknown>(path, { params, transferCache: false }).pipe(timeout(BROWSER_READ_TIMEOUT_MS)),
        decodeSearchPage,
      );
    }

    const origin = this.context?.searchApiOrigin;
    if (!origin) return Promise.resolve({ ok: false, problem: NO_ANSWER });
    return call(
      this.http
        .get<unknown>(`${origin}${path}`, { params, transferCache: false })
        .pipe(timeout(SERVER_READ_TIMEOUT_MS)),
      decodeSearchPage,
    );
  }

  /**
   * The cards for the recipes an article embeds (ED-02, RP.4.4), in the order they were asked for.
   *
   * **One read for a whole article**, made when the page renders — on the server while it is server-rendered, and in
   * the browser for a navigation within the app — so the title, the rating and the picture a reader sees are what
   * they are at that moment. An article stores only each recipe's id, so there is no copy of any of this to go
   * stale. A recipe Search's copy does not hold is not in the answer, so the page draws no card for a recipe that
   * has left the public.
   */
  cards(recipeIds: readonly string[]): Promise<Outcome<readonly SearchResult[]>> {
    if (recipeIds.length === 0) return Promise.resolve({ ok: true, value: [] });

    const params = new HttpParams().set('ids', recipeIds.join(','));
    const path = '/api/v1/search/recipes/cards';

    if (!this.server) {
      return call(
        this.http.get<unknown>(path, { params, transferCache: false }).pipe(timeout(BROWSER_READ_TIMEOUT_MS)),
        decodeSearchCards,
      );
    }

    const origin = this.context?.searchApiOrigin;
    if (!origin) return Promise.resolve({ ok: false, problem: NO_ANSWER });

    return call(
      this.http
        .get<unknown>(`${origin}${path}`, { params, transferCache: false })
        .pipe(timeout(SERVER_READ_TIMEOUT_MS)),
      decodeSearchCards,
    );
  }
}
