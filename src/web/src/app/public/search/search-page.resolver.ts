import { isPlatformServer } from '@angular/common';
import { PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey } from '@angular/core';
import { ActivatedRouteSnapshot, ResolveFn } from '@angular/router';

import { SearchPage, SearchSort, decodeSearchSort } from '../../models/search.models';
import { SearchRequest, SearchApiService } from '../../services/search-api.service';
import { UNAVAILABLE_RETRY_AFTER_SECONDS } from '../recipe/recipe-page.resolver';

/** What the search page shows: the first page of an answer, or why there is none. */
export type SearchOutcome =
  | { readonly kind: 'ready'; readonly request: SearchRequest; readonly page: SearchPage }
  /** Search refused the request as it stands — a cursor from somewhere else, words too long. */
  | { readonly kind: 'invalid'; readonly request: SearchRequest }
  /** Search did not answer, or answered in a way the page cannot read. */
  | { readonly kind: 'unavailable'; readonly request: SearchRequest };

/** The request the address asks for. An order the page does not offer reads as best match, as the server would refuse it. */
export function searchRequestOf(route: ActivatedRouteSnapshot): SearchRequest {
  const params = route.queryParamMap;
  return {
    q: (params.get('q') ?? '').trim(),
    sort: decodeSearchSort(params.get('sort')) ?? ('relevance' satisfies SearchSort),
    cursor: params.get('cursor') || null,
  };
}

const key = (request: SearchRequest) =>
  makeStateKey<SearchOutcome>(`pc-search-page:${request.sort}:${request.cursor ?? ''}:${request.q}`);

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
