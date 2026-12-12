import { isPlatformServer } from '@angular/common';
import { PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey } from '@angular/core';
import { ActivatedRouteSnapshot, ResolveFn } from '@angular/router';

import { SearchPage, SearchSort, decodeSearchSort } from '../../models/search.models';
import {
  SEARCH_FACETS,
  SearchApiService,
  SearchFacetSelection,
  SearchRequest,
} from '../../services/search-api.service';
import { UNAVAILABLE_RETRY_AFTER_SECONDS } from '../recipe/recipe-page.resolver';

/** What the search page shows: the first page of an answer, or why there is none. */
export type SearchOutcome =
  | { readonly kind: 'ready'; readonly request: SearchRequest; readonly page: SearchPage }
  /** Search refused the request as it stands — a cursor from somewhere else, words too long. */
  | { readonly kind: 'invalid'; readonly request: SearchRequest }
  /** Search did not answer, or answered in a way the page cannot read. */
  | { readonly kind: 'unavailable'; readonly request: SearchRequest };

/**
 * The request the address asks for. An order the page does not offer reads as best match, as the server would refuse
 * it. The ingredients are every `include` and `exclude`, plus one the filters form added with JavaScript off:
 * `ingredient` with `add=include` or `add=exclude`, the field and the button pressed (RP.1.15), which moves one
 * already on the other side as the page does with script. The facets are read the same way, each from its own
 * parameter (RP.1.16). The words are the cook's, trimmed; what they mean is the server's.
 */
export function searchRequestOf(route: ActivatedRouteSnapshot): SearchRequest {
  const params = route.queryParamMap;
  const listed = (name: string) =>
    params
      .getAll(name)
      .map((word) => word.trim())
      .filter((word) => word !== '');
  let include = listed('include');
  let exclude = listed('exclude');
  const added = (params.get('ingredient') ?? '').trim();
  const add = params.get('add');
  if (added && (add === 'include' || add === 'exclude')) {
    // As the page does with script: one already on the other side moves, one already on this side stays once.
    const other = (word: string) => word.toLocaleLowerCase() !== added.toLocaleLowerCase();
    include = include.filter(other);
    exclude = exclude.filter(other);
    (add === 'include' ? include : exclude).push(added);
  }

  // Each facet's values as the address gives them (RP.1.16), blanks dropped — a form's empty select submits one — and
  // each value once. What a facet offers is the server's: a value it does not is refused, not quietly dropped here.
  const facets: Record<string, readonly string[]> = {};
  for (const facet of SEARCH_FACETS) {
    const values = listed(facet).filter((value, at, all) => all.indexOf(value) === at);
    if (values.length > 0) facets[facet] = values;
  }

  return {
    q: (params.get('q') ?? '').trim(),
    sort: decodeSearchSort(params.get('sort')) ?? ('relevance' satisfies SearchSort),
    include,
    exclude,
    cursor: params.get('cursor') || null,
    facets,
  };
}

/** The facets in force as a key, so two searches that differ only by a facet are not one transferred answer. */
function facetKey(facets: SearchFacetSelection): string {
  return SEARCH_FACETS.map((facet) => (facets[facet] ?? []).join('+')).join('|');
}

const key = (request: SearchRequest) =>
  makeStateKey<SearchOutcome>(
    `pc-search-page:${request.sort}:${request.cursor ?? ''}:${facetKey(request.facets)}:${JSON.stringify([request.q, request.include, request.exclude])}`,
  );

/**
 * Reads the search before the page renders, on the server and in the browser alike, so the page is never drawn
 * half-loaded and a new search replaces the old one in one step (RP.1.13). The server hands its outcome to the
 * browser through `TransferState`, read once, so hydration never asks Search a second time.
 *
 * A refused request is a **400** and a Search that did not answer a **503** with `Retry-After`. Neither is indexed,
 * and neither is any answer: a page of internal search results is `noindex` whatever it holds.
 */
export const searchPageResolver: ResolveFn<SearchOutcome> = async (route) => {
  const request = searchRequestOf(route);
  const server = isPlatformServer(inject(PLATFORM_ID));
  const transfer = inject(TransferState);
  const response = inject(RESPONSE_INIT, { optional: true });
  const state = key(request);

  let outcome = transfer.get(state, null);
  if (outcome) {
    if (!server) transfer.remove(state);
  } else {
    const answer = await inject(SearchApiService).search(request);
    outcome = answer.ok
      ? { kind: 'ready', request, page: answer.value }
      : answer.problem.status === 400
        ? { kind: 'invalid', request }
        : { kind: 'unavailable', request };
  }

  if (server) transfer.set(state, outcome);
  if (response) {
    response.status = outcome.kind === 'ready' ? 200 : outcome.kind === 'invalid' ? 400 : 503;
    if (outcome.kind === 'unavailable' && response.headers instanceof Headers) {
      response.headers.set('Retry-After', String(UNAVAILABLE_RETRY_AFTER_SECONDS));
    }
  }
  return outcome;
};
