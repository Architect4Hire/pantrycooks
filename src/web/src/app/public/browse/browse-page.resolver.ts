import { isPlatformServer } from '@angular/common';
import { PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey } from '@angular/core';
import { ResolveFn } from '@angular/router';

import { HubDirectory } from '../../models/hub.models';
import { HubApiService } from '../../services/hub-api.service';
import { UNAVAILABLE_RETRY_AFTER_SECONDS } from '../recipe/recipe-page.resolver';

/** What the browse page shows: every hub, or why there are none. */
export type BrowseOutcome =
  { readonly kind: 'ready'; readonly directory: HubDirectory } | { readonly kind: 'unavailable' };

const STATE = makeStateKey<BrowseOutcome>('pc-browse-page');

/**
 * Reads every hub before the page renders, so the server's HTML holds the links a crawler follows to each of them
 * (RP.1.18). The server hands its outcome to the browser through `TransferState`, read once.
 *
 * A Search that did not answer is a **503** with `Retry-After` and still a page that says what happened, as the home
 * page is.
 */
export const browsePageResolver: ResolveFn<BrowseOutcome> = async () => {
  const server = isPlatformServer(inject(PLATFORM_ID));
  const transfer = inject(TransferState);
  const response = inject(RESPONSE_INIT, { optional: true });

  let outcome = transfer.get(STATE, null);
  if (outcome) {
    if (!server) transfer.remove(STATE);
  } else {
    const answer = await inject(HubApiService).directory();
    outcome = answer.ok ? { kind: 'ready', directory: answer.value } : { kind: 'unavailable' };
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
