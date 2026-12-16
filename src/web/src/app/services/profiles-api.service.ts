import { isPlatformServer } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, PLATFORM_ID, REQUEST_CONTEXT, inject } from '@angular/core';
import { timeout } from 'rxjs';

import { PageRequestContext } from '../core/csp-nonce';
import { NO_ANSWER, Outcome } from '../models/account.models';
import {
  MyProfile,
  ProfileMadeIts,
  ProfileRecipes,
  ProfileReviews,
  PublicProfile,
  decodeMyProfile,
  decodeProfileMadeIts,
  decodeProfileRecipes,
  decodeProfileReviews,
  decodePublicProfile,
} from '../models/profile.models';
import { call } from './gateway-call';
import { BROWSER_REVIEWS_TIMEOUT_MS, SERVER_REVIEWS_TIMEOUT_MS } from './reviews-api.service';

/** How many rows one "Load more" of a profile's recipes or its gallery asks for. */
export const PROFILE_PAGE_SIZE = 12;

/** How many rows one "Load more" of a profile's reviews asks for: longer rows, read down rather than across. */
export const PROFILE_REVIEWS_PAGE_SIZE = 10;

/**
 * Community's public profiles (CM-08, RP.3.9).
 *
 * The public read runs on the server when the profile page renders — directly at the origin `server.ts` found by
 * service discovery, with no token, because the route is anonymous and the SSR host never acts as anyone
 * (`.claude/rules/auth.md`) — and in the browser through the gateway, like every other read. It shares the reviews'
 * timeouts, because a profile is read the same way a recipe's reviews are.
 *
 * The account's own profile is **only ever** read and written in the browser, through the gateway: the SSR host has
 * no session and nothing personal is rendered on the server (`.claude/rules/seo-ssr.md`).
 */
@Injectable({ providedIn: 'root' })
export class ProfilesApiService {
  private readonly http = inject(HttpClient);
  private readonly server = isPlatformServer(inject(PLATFORM_ID));
  private readonly context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;

  /** One cook's profile and the first page of each of its sections. */
  getProfile(handle: string): Promise<Outcome<PublicProfile>> {
    return this.read(`/api/v1/profiles/${encodeURIComponent(handle)}`, decodePublicProfile);
  }

  /** One page of a profile's recipes. The browser only: "Load more" is never part of the server's render. */
  getRecipes(handle: string, cursor: string): Promise<Outcome<ProfileRecipes>> {
    return this.page(handle, 'recipes', cursor, PROFILE_PAGE_SIZE, decodeProfileRecipes);
  }

  /** One page of a profile's published reviews. */
  getReviews(handle: string, cursor: string): Promise<Outcome<ProfileReviews>> {
    return this.page(handle, 'reviews', cursor, PROFILE_REVIEWS_PAGE_SIZE, decodeProfileReviews);
  }

  /** One page of a profile's published check-ins. */
  getMadeIts(handle: string, cursor: string): Promise<Outcome<ProfileMadeIts>> {
    return this.page(handle, 'made-its', cursor, PROFILE_PAGE_SIZE, decodeProfileMadeIts);
  }

  /** This account's own profile, in whatever state it is in. */
  getMyProfile(): Promise<Outcome<MyProfile>> {
    return call(
      this.http.get<unknown>('/api/v1/me/profile', { transferCache: false }).pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
      decodeMyProfile,
    );
  }

  /**
   * Replaces this account's profile. `handle` is read on the first write only and is fixed afterwards, so a later
   * write leaves it out.
   */
  writeMyProfile(input: {
    handle: string | null;
    displayName: string;
    bio: string | null;
    pictureAssetId: string | null;
  }): Promise<Outcome<MyProfile>> {
    return call(
      this.http.put<unknown>('/api/v1/me/profile', input).pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
      decodeMyProfile,
    );
  }

  private page<T>(
    handle: string,
    section: string,
    cursor: string,
    limit: number,
    decode: (value: unknown) => T | null,
  ): Promise<Outcome<T>> {
    const query = `?cursor=${encodeURIComponent(cursor)}&limit=${limit}`;
    return this.read(`/api/v1/profiles/${encodeURIComponent(handle)}/${section}${query}`, decode);
  }

  private read<T>(path: string, decode: (value: unknown) => T | null): Promise<Outcome<T>> {
    if (!this.server) {
      return call(
        this.http.get<unknown>(path, { transferCache: false }).pipe(timeout(BROWSER_REVIEWS_TIMEOUT_MS)),
        decode,
      );
    }

    const origin = this.context?.communityApiOrigin;
    if (!origin) return Promise.resolve({ ok: false, problem: NO_ANSWER });

    return call(
      this.http.get<unknown>(`${origin}${path}`, { transferCache: false }).pipe(timeout(SERVER_REVIEWS_TIMEOUT_MS)),
      decode,
    );
  }
}
