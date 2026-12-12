import { isPlatformBrowser } from '@angular/common';
import { DOCUMENT, DestroyRef, Injectable, PLATFORM_ID, inject, signal } from '@angular/core';

/** The part of the Screen Wake Lock API this uses: a lock that can be released, and says when it has been. */
interface WakeLockSentinelLike {
  readonly released: boolean;
  release(): Promise<void>;
  addEventListener(type: 'release', listener: () => void): void;
}

interface WakeLockLike {
  request(type: 'screen'): Promise<WakeLockSentinelLike>;
}

/**
 * Keeps the screen on while cook mode is open (RP.2.3, CK-03): the Screen Wake Lock API, asked for when cook mode
 * opens, asked for again when the cook comes back to the tab — a browser releases the lock whenever the page is
 * hidden — and released when cook mode closes or the cook turns it off.
 *
 * Provided by the cook mode page, so it lives exactly as long as the page. Whether the browser has one is read by
 * {@link check} after the page's first render, so the server's page and the browser's first render agree. Where the browser has no wake lock, or
 * refuses one (low battery, no permission), {@link supported} or {@link active} says so and the page tells the cook.
 */
@Injectable()
export class ScreenWakeLock {
  private readonly document = inject(DOCUMENT);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private sentinel: WakeLockSentinelLike | null = null;
  private destroyed = false;

  /** Whether the browser has a wake lock at all; false on the server until the browser says. */
  readonly supported = signal(false);
  /** Whether the screen is being kept on now. */
  readonly active = signal(false);
  /** Whether the cook wants it kept on: the switch's state. */
  readonly wanted = signal(true);

  private readonly onVisible = () => {
    if (this.document.visibilityState === 'visible' && this.wanted()) void this.acquire();
  };

  constructor() {
    if (!this.browser) return;
    this.document.addEventListener('visibilitychange', this.onVisible);
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.document.removeEventListener('visibilitychange', this.onVisible);
      void this.drop();
    });
  }

  /** Reads whether the browser has a wake lock. After render; on the server it does nothing. */
  check(): void {
    // Whether the lock is there, not whether the name is: a browser can define it and leave it empty.
    if (this.browser) this.supported.set(!!(navigator as Navigator & { wakeLock?: unknown }).wakeLock);
  }

  /** Turns keeping the screen on, on or off: the switch. */
  async set(wanted: boolean): Promise<void> {
    this.wanted.set(wanted);
    await (wanted ? this.acquire() : this.drop());
  }

  /** Asks for the lock, if the browser has one and the cook wants it. */
  async acquire(): Promise<void> {
    if (!this.browser) return;
    this.check();
    if (!this.supported() || !this.wanted() || this.destroyed || (this.sentinel && !this.sentinel.released)) return;
    try {
      const lock = await (navigator as Navigator & { wakeLock: WakeLockLike }).wakeLock.request('screen');
      // Granted after cook mode closed or the cook switched it off: let it go, or the screen stays on.
      if (this.destroyed || !this.wanted()) {
        await lock.release().catch(() => undefined);
        return;
      }
      this.sentinel = lock;
      this.active.set(true);
      lock.addEventListener('release', () => {
        if (this.sentinel === lock) this.active.set(false);
      });
    } catch {
      // Refused: low battery, a hidden page, or a policy. The page says the screen is not being kept on.
      this.active.set(false);
    }
  }

  private async drop(): Promise<void> {
    const lock = this.sentinel;
    this.sentinel = null;
    this.active.set(false);
    if (lock && !lock.released) await lock.release().catch(() => undefined);
  }
}
