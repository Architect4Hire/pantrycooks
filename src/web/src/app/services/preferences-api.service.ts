import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import { Preferences, PreferencesEdit, decodePreferences } from '../models/preferences.models';
import { call } from './gateway-call';

const ROUTE = '/api/v1/me/preferences';

/**
 * The signed-in account's own preferences, through the gateway (RP.0.7). Both calls are to one path with no query
 * string: a diet or an allergen never travels in a URL (NF-09).
 */
@Injectable({ providedIn: 'root' })
export class PreferencesApiService {
  private readonly http = inject(HttpClient);

  getPreferences(): Promise<Outcome<Preferences>> {
    return call(this.http.get<unknown>(ROUTE), decodePreferences);
  }

  /** Replaces the whole record. The `version` read must still be the stored one, or the save is refused. */
  savePreferences(edit: PreferencesEdit): Promise<Outcome<Preferences>> {
    return call(this.http.put<unknown>(ROUTE, edit), decodePreferences);
  }
}
