import { isPlatformServer } from '@angular/common';
import { PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey } from '@angular/core';
import { ResolveFn } from '@angular/router';

import { HomeFeed } from '../../models/home.models';
import { HomeApiService } from '../../services/home-api.service';
import { UNAVAILABLE_RETRY_AFTER_SECONDS } from '../recipe/recipe-page.resolver';

/** What the home page shows: the feed, or why there is none. */
export type HomeOutcome =
  | { readonly kind: 'ready'; readonly feed: HomeFeed }
  /** Search did not answer, or answered in a way the page cannot read. */
  | { readonly kind: 'unavailable' };

const STATE = makeStateKey<HomeOutcome>('pc-home-feed');

/**
 * Reads the home feed before the page renders, so the server's HTML holds the rows and the page reads with
 * JavaScript off (`.claude/rules/seo-ssr.md`). The server hands its outcome to the browser through
 * `TransferState`, read once, so hydration never asks Search a second time.
 *
 * The read asks for no visitor's own row: nothing personal is in the server's HTML, and the home page is identical
 * for every visitor, which is what lets a shared cache hold it. A signed-in visitor's first row is swapped in by
 * the page itself after render (RP.1.17, PC-204).
 *
 * A Search that did not answer is a **503** with `Retry-After` and still a page: the home page is the front door,
 * so it says what happened rather than showing nothing. The page itself is indexable either way; a 503 is not.
 */
export const homePageResolver: ResolveFn<HomeOutcome> = async () => {
  const server = isPlatformServer(inject(PLATFORM_ID));
  const transfer = inject(TransferState);
  const response = inject(RESPONSE_INIT, { optional: true });

  let outcome = transfer.get(STATE, null);
  if (outcome) {
    if (!server) transfer.remove(STATE);
  } else {
    const answer = await inject(HomeApiService).feed();
    outcome = answer.ok ? { kind: 'ready', feed: answer.value } : { kind: 'unavailable' };
  }

  if (server) transfer.set(STATE, outcome);
  if (response && outcome.kind === 'unavailable') {
    response.status = 503;
    if (response.headers instanceof Headers) {
      response.headers.set('Retry-After', String(UNAVAILABLE_RETRY_AFTER_SECONDS));
    }
  }
  return outcome;
};
