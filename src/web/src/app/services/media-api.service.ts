import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import { MediaAsset, PROFILE_PHOTO, RECIPE_PHOTO, REVIEW_PHOTO, decodeMediaAsset } from '../models/media.models';
import { call } from './gateway-call';

const BASE = '/api/v1/media';

/**
 * Uploading a picture and asking whether it is finished, through the gateway (RP.1.1, `.claude/rules/media.md`).
 *
 * The upload is a multipart form, and the browser sets its own boundary: nothing here writes a `Content-Type`.
 * The answer is `202` with the asset in `scanned` — the renditions are the worker's, written afterwards — so a page
 * that needs a picture to be usable reads the asset again until it is `ready` (or `rejected`, which is final).
 *
 * The bytes are the person's own and go nowhere else. Alt text is the uploader's words; nothing here, and nothing
 * on the server, writes it from a recipe's title (`.claude/rules/media.md`).
 *
 * The purpose says what the picture is for, and it is what each service's projection decides from: a recipe shows a
 * `recipe-photo`, a check-in's gallery shows a `review-photo` (RP.3.8), and a public profile shows a
 * `profile-photo` (RP.3.9).
 */
@Injectable({ providedIn: 'root' })
export class MediaApiService {
  private readonly http = inject(HttpClient);

  /**
   * Uploads one picture as a recipe photograph. `altText` is what the person says is visible in it.
   */
  uploadRecipePhoto(file: File, altText: string | null): Promise<Outcome<MediaAsset>> {
    const form = new FormData();
    form.append('file', file, file.name);
    form.append('purpose', RECIPE_PHOTO);
    if (altText) form.append('altText', altText);

    return call(this.http.post<unknown>(`${BASE}/uploads`, form), decodeMediaAsset);
  }

  /**
   * Uploads one picture as a review's photograph — what a cook shows on an "I made it" check-in (CM-04, RP.3.8).
   * `altText` is what the person says is visible in it, and nothing else writes it.
   */
  uploadReviewPhoto(file: File, altText: string | null): Promise<Outcome<MediaAsset>> {
    const form = new FormData();
    form.append('file', file, file.name);
    form.append('purpose', REVIEW_PHOTO);
    if (altText) form.append('altText', altText);

    return call(this.http.post<unknown>(`${BASE}/uploads`, form), decodeMediaAsset);
  }

  /**
   * Uploads one picture as the one on a cook's public profile (CM-08, RP.3.9). `altText` is what the person says is
   * visible in it, and nothing else writes it.
   */
  uploadProfilePhoto(file: File, altText: string | null): Promise<Outcome<MediaAsset>> {
    const form = new FormData();
    form.append('file', file, file.name);
    form.append('purpose', PROFILE_PHOTO);
    if (altText) form.append('altText', altText);

    return call(this.http.post<unknown>(`${BASE}/uploads`, form), decodeMediaAsset);
  }

  /** One asset as its owner reads it, in any state: what a page asks again while the worker renders it. */
  get(assetId: string): Promise<Outcome<MediaAsset>> {
    return call(this.http.get<unknown>(`${BASE}/assets/${encodeURIComponent(assetId)}`), decodeMediaAsset);
  }
}
