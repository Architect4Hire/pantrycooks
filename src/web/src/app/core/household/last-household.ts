import { isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject } from '@angular/core';

const KEY = 'pc-list-household';

/**
 * Which list a recipe last went to on this browser, so the next recipe starts there: `slug/listId` since named lists
 * (RP.5.5), a household's slug alone before (RP.5.2), which the reader takes as that household's first list. Random ids
 * only, which open nothing without a session in that household, and never sent anywhere. In the browser only: on the
 * server it remembers nothing.
 */
@Injectable({ providedIn: 'root' })
export class LastHousehold {
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));

  get(): string | null {
    if (!this.browser) return null;
    try {
      return localStorage.getItem(KEY);
    } catch {
      return null;
    }
  }

  set(slug: string): void {
    if (!this.browser) return;
    try {
      localStorage.setItem(KEY, slug);
    } catch {
      // A browser that keeps nothing starts on the first household every time, which is all this costs.
    }
  }
}
