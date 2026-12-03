import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  PreferenceChoices,
  Preferences,
  PreferencesSave,
  decodePreferenceChoices,
  decodePreferences,
} from '../models/preferences.models';
import { call } from './gateway-call';

const BASE = '/api/v1/me/preferences';

/**
 * Identity's preferences routes, through the gateway (RP.0.7). The record travels in the body of a `PUT`, never in a
 * URL, because diets and allergens are sensitive.
 */
@Injectable({ providedIn: 'root' })
export class PreferencesApiService {
  private readonly http = inject(HttpClient);

  getPreferences(): Promise<Outcome<Preferences>> {
    return call(this.http.get<unknown>(BASE), decodePreferences);
  }

  /** Replaces the whole record. A save from an old version is refused as stale, and nothing is written. */
  savePreferences(preferences: PreferencesSave): Promise<Outcome<Preferences>> {
    return call(this.http.put<unknown>(BASE, preferences), decodePreferences);
  }

  getChoices(): Promise<Outcome<PreferenceChoices>> {
    return call(this.http.get<unknown>(`${BASE}/choices`), decodePreferenceChoices);
  }
}
