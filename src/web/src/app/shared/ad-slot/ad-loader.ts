import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';

/** How far below the window a slot may still be when its ad is fetched: about a flick of a thumb. */
export const AD_MARGIN_PX = 200;

/** How long one ad may keep the next from starting. */
export const AD_TURN_MS = 5000;

/** One slot's place in the line. */
export interface AdTurn {
  /** The ad has arrived: the next may start. */
  done(): void;
  /** The slot has gone from the page. */
  stop(): void;
}

/**
 * When an ad may be fetched (MN-01, RP.4.7): after the page itself has loaded, once its slot is nearly in view, and one at
 * a time, so ads compete neither with the recipe nor with each other. A slot nobody scrolls to fetches nothing.
 *
 * Browser only: a slot asks after it has been drawn there.
 */
@Injectable({ providedIn: 'root' })
export class AdLoader {
  private readonly document = inject(DOCUMENT);
  private readonly line: { readonly start: () => void }[] = [];
  private current: { readonly start: () => void } | null = null;
  private timer: ReturnType<typeof setTimeout> | undefined;

  /** Calls `start` once, when it is this slot's turn. */
  watch(slot: Element, start: () => void): AdTurn {
    const turn = { start };
    let stopped = false;
    let observer: IntersectionObserver | null = null;

    this.whenLoaded(() => {
      if (stopped) return;
      observer = new IntersectionObserver(
        (entries) => {
          if (!entries.some((entry) => entry.isIntersecting)) return;
          observer?.disconnect();
          this.line.push(turn);
          this.next();
        },
        { rootMargin: `${AD_MARGIN_PX}px 0px` },
      );
      observer.observe(slot);
    });

    return {
      done: () => this.release(turn),
      stop: () => {
        stopped = true;
        observer?.disconnect();
        const at = this.line.indexOf(turn);
        if (at >= 0) this.line.splice(at, 1);
        this.release(turn);
      },
    };
  }

  private next(): void {
    if (this.current) return;
    const turn = this.line.shift();
    if (!turn) return;
    this.current = turn;
    this.timer = setTimeout(() => this.release(turn), AD_TURN_MS);
    turn.start();
  }

  private release(turn: { readonly start: () => void }): void {
    if (this.current !== turn) return;
    clearTimeout(this.timer);
    this.current = null;
    this.next();
  }

  private whenLoaded(then: () => void): void {
    if (this.document.readyState === 'complete') then();
    else this.document.defaultView?.addEventListener('load', then, { once: true });
  }
}
