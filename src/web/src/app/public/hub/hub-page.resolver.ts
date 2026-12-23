import { isPlatformServer } from '@angular/common';
import { PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey } from '@angular/core';
import { ActivatedRouteSnapshot, RedirectCommand, ResolveFn, Router } from '@angular/router';

import { RecipeHub, hubPath } from '../../models/hub.models';
import { HubApiService } from '../../services/hub-api.service';
import { UNAVAILABLE_RETRY_AFTER_SECONDS } from '../recipe/recipe-page.resolver';

/** What a hub page shows: the hub, or why there is none. */
export type HubOutcome =
  | { readonly kind: 'ready'; readonly hub: RecipeHub }
  /** No such category: a kind that is not one of the three, or a term Catalog does not hold or has retired. */
  | { readonly kind: 'not-found'; readonly kindAsked: string; readonly key: string }
  /** Search did not answer, or answered in a way the page cannot read. */
  | { readonly kind: 'unavailable'; readonly kindAsked: string; readonly key: string };

/** The hub's kind comes from the route's own data, not the address, so only the three routes can ask for one. */
export function hubKindOf(route: ActivatedRouteSnapshot): string {
  const kind = route.data['hubKind'];
  return typeof kind === 'string' ? kind : '';
}

const key = (kind: string, term: string) => makeStateKey<HubOutcome>(`pc-hub-page:${kind}/${term}`);

/** A status the server has already set for a redirect, which this resolver's own answer must not overwrite. */
const REDIRECT_STATUSES = new Set([301, 302, 303, 307, 308]);

/**
 * Reads the hub before the page renders, so the server's HTML holds its copy and its recipes and the page reads with
 * JavaScript off (`.claude/rules/seo-ssr.md`). The server hands its outcome to the browser through `TransferState`,
 * read once, so hydration never asks Search a second time.
 *
 * A category that does not exist is a **404** and a Search that did not answer a **503** with `Retry-After`, so a
 * crawler comes back to a hub rather than dropping it. A hub that has no recipes yet is neither: it is a 200 that
 * asks not to be indexed, which the answer's `indexable` says (PC-215).
 *
 * A key an editor has **merged** into another is a **301** to the survivor's hub (AD-04, RP.4.5): Search answers it
 * with `redirectedFromKey`, and the response takes the status before the router redirects, exactly as a recipe's
 * retired slug does (PC-99). So a link to a category that was tidied away never breaks, and there is still one
 * address per hub. A *retired* term is not a move and stays a 404.
 */
export const hubPageResolver: ResolveFn<HubOutcome> = async (route) => {
  const kindAsked = hubKindOf(route);
  const term = route.paramMap.get('key') ?? '';
  const server = isPlatformServer(inject(PLATFORM_ID));
  const transfer = inject(TransferState);
  const response = inject(RESPONSE_INIT, { optional: true });
  const router = inject(Router);
  const state = key(kindAsked, term);

  let outcome = transfer.get(state, null);
  if (outcome) {
    if (!server) transfer.remove(state);
  } else {
    const answer = await inject(HubApiService).hub(kindAsked, term);
    outcome = answer.ok
      ? { kind: 'ready', hub: answer.value }
      : answer.problem.status === 404 || answer.problem.status === 400
        ? { kind: 'not-found', kindAsked, key: term }
        : { kind: 'unavailable', kindAsked, key: term };
  }

  if (outcome.kind === 'ready' && outcome.hub.redirectedFromKey !== null) {
    // The router navigates to the survivor's address next and this resolver runs again for it: leave it the hub in
    // hand, so Search is read once, and leave the status alone there, so the response stays a 301.
    transfer.set(key(outcome.hub.kind, outcome.hub.key), {
      kind: 'ready',
      hub: { ...outcome.hub, redirectedFromKey: null },
    });
    if (response) response.status = 301;
    return new RedirectCommand(router.parseUrl(hubPath(outcome.hub.kind, outcome.hub.key)), { replaceUrl: true });
  }

  if (server) transfer.set(state, outcome);
  if (response && !REDIRECT_STATUSES.has(response.status ?? 200)) {
    response.status = outcome.kind === 'ready' ? 200 : outcome.kind === 'not-found' ? 404 : 503;
    if (outcome.kind === 'unavailable' && response.headers instanceof Headers) {
      response.headers.set('Retry-After', String(UNAVAILABLE_RETRY_AFTER_SECONDS));
    }
  }
  return outcome;
};
