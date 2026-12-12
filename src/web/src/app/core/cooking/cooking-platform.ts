import { isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject, signal } from '@angular/core';

/** What the browser can do for a cook, read once in the browser; the server knows none of it. */
export interface CookingCapabilities {
  readonly notifications: 'granted' | 'default' | 'denied' | 'unsupported';
  readonly wakeLock: boolean;
  readonly apple: boolean;
  readonly android: boolean;
}

/**
 * What this browser can and cannot do for a timer and for cook mode (RP.2.3, RP.2.4), and the words that say so
 * where it cannot (the prompts' restriction: "say so where the platform can't").
 *
 * Read by feature detection after the page has loaded — `Notification`, `navigator.wakeLock` and the platform's own
 * name for itself — so the server's page carries none of it and every visitor gets the same HTML. The words follow the
 * owner-approved table (`rp-2-3-cook-mode.md`, PC-241): an iPhone or iPad's Safari cannot notify from a website and
 * pauses a locked page; an Android phone may hold the alarm until the screen is back on; anywhere notifications are
 * refused or missing, the alarm is the page's own.
 */
@Injectable({ providedIn: 'root' })
export class CookingPlatform {
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly read = signal<CookingCapabilities | null>(null);

  /** Null until {@link detect} has run in the browser. */
  readonly capabilities = this.read.asReadonly();

  /** Reads the browser's capabilities. Call after render; on the server it does nothing. */
  detect(): void {
    if (!this.browser) return;
    const agent = navigator.userAgent;
    const apple = /iPhone|iPad|iPod/.test(agent) || (/Macintosh/.test(agent) && navigator.maxTouchPoints > 1);
    this.read.set({
      notifications: 'Notification' in window ? Notification.permission : 'unsupported',
      wakeLock: !!(navigator as Navigator & { wakeLock?: unknown }).wakeLock,
      apple,
      android: /Android/.test(agent),
    });
  }

  /** The sentences a timer tray says about this browser; empty where it can do everything. */
  timerWords(): string[] {
    const capabilities = this.read();
    if (!capabilities) return [];
    if (capabilities.apple) {
      return [
        'Safari can’t notify you from a website, and it pauses this page while your screen is locked: the alarm sounds when you come back.',
      ];
    }
    const words: string[] = [];
    if (capabilities.android) words.push('When your screen is off, the alarm may sound only when you come back.');
    if (capabilities.notifications === 'denied' || capabilities.notifications === 'unsupported') {
      words.push('Notifications are off, so keep this page open to hear the alarm.');
    }
    return words;
  }
}
