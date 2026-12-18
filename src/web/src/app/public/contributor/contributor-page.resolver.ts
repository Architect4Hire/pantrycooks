import { isPlatformServer } from '@angular/common';
import { PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey } from '@angular/core';
import { ResolveFn } from '@angular/router';

import { PublicContributor } from '../../models/contributor.models';
import { ContributorsApiService } from '../../services/contributors-api.service';
import { UNAVAILABLE_RETRY_AFTER_SECONDS } from '../recipe/recipe-page.resolver';

/** What a contributor's page shows: the contributor, or why there is none. */
export type ContributorOutcome =
  | { readonly kind: 'ready'; readonly contributor: PublicContributor }
  /**
   * No published page at that address. Editorial answers this for an address nobody has taken and for every page the
   * desk has not published — a draft, one with an editor, one approved and one archived — and says nothing about
   * which, so neither does the page.
   */
  | { readonly kind: 'not-found'; readonly slug: string }
  /** Editorial did not answer, or answered in a way the page cannot read. */
  | { readonly kind: 'unavailable'; readonly slug: string };

const key = (slug: string) => makeStateKey<ContributorOutcome>(`pc-contributor-page:${slug}`);

/**
 * Reads the contributor before the page renders, so the server's HTML holds the name and the sentence under it and
 * the page reads with JavaScript off (`.claude/rules/seo-ssr.md`). The server hands its outcome to the browser
 * through `TransferState`, read once, so hydration never asks Editorial a second time.
 *
 * An address with no published page behind it is a **404**, and an Editorial that did not answer a **503** with
 * `Retry-After`, so a crawler comes back rather than dropping the page.
 */
export const contributorPageResolver: ResolveFn<ContributorOutcome> = async (route) => {
  const slug = route.paramMap.get('slug') ?? '';
  const server = isPlatformServer(inject(PLATFORM_ID));
  const transfer = inject(TransferState);
  const response = inject(RESPONSE_INIT, { optional: true });
  const state = key(slug);

  let outcome = transfer.get(state, null);
  if (outcome) {
    if (!server) transfer.remove(state);
  } else {
    const answer = await inject(ContributorsApiService).getContributor(slug);
    outcome = answer.ok
      ? { kind: 'ready', contributor: answer.value }
      : answer.problem.status === 404 || answer.problem.status === 400
        ? { kind: 'not-found', slug }
        : { kind: 'unavailable', slug };
  }

  if (server) transfer.set(state, outcome);
  if (response) {
    response.status = outcome.kind === 'ready' ? 200 : outcome.kind === 'not-found' ? 404 : 503;
    if (outcome.kind === 'unavailable' && response.headers instanceof Headers) {
      response.headers.set('Retry-After', String(UNAVAILABLE_RETRY_AFTER_SECONDS));
    }
  }
  return outcome;
};
