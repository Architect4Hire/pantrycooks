import { isPlatformServer } from '@angular/common';
import { PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey } from '@angular/core';
import { ResolveFn } from '@angular/router';

import { PublicProfile } from '../../models/profile.models';
import { ProfilesApiService } from '../../services/profiles-api.service';
import { UNAVAILABLE_RETRY_AFTER_SECONDS } from '../recipe/recipe-page.resolver';

/** What a profile page shows: the cook, or why there is none. */
export type ProfileOutcome =
  | { readonly kind: 'ready'; readonly profile: PublicProfile }
  /**
   * No such public profile. Community answers this for a handle nobody has taken, one whose profile is waiting for a
   * moderator, one a moderator refused and one whose account has been deleted, and says nothing about which — so
   * neither does the page.
   */
  | { readonly kind: 'not-found'; readonly handle: string }
  /** Community did not answer, or answered in a way the page cannot read. */
  | { readonly kind: 'unavailable'; readonly handle: string };

const key = (handle: string) => makeStateKey<ProfileOutcome>(`pc-profile-page:${handle}`);

/**
 * Reads the profile before the page renders, so the server's HTML holds the name, the sentence and the three
 * sections, and the page reads with JavaScript off (`.claude/rules/seo-ssr.md`). The server hands its outcome to the
 * browser through `TransferState`, read once, so hydration never asks Community a second time.
 *
 * A handle with no public profile behind it is a **404**, and a Community that did not answer a **503** with
 * `Retry-After`, so a crawler comes back rather than dropping the page.
 */
export const profilePageResolver: ResolveFn<ProfileOutcome> = async (route) => {
  const handle = route.paramMap.get('handle') ?? '';
  const server = isPlatformServer(inject(PLATFORM_ID));
  const transfer = inject(TransferState);
  const response = inject(RESPONSE_INIT, { optional: true });
  const state = key(handle);

  let outcome = transfer.get(state, null);
  if (outcome) {
    if (!server) transfer.remove(state);
  } else {
    const answer = await inject(ProfilesApiService).getProfile(handle);
    outcome = answer.ok
      ? { kind: 'ready', profile: answer.value }
      : answer.problem.status === 404 || answer.problem.status === 400
        ? { kind: 'not-found', handle }
        : { kind: 'unavailable', handle };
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
