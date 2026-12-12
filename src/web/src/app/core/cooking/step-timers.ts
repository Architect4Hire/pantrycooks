import { isPlatformBrowser } from '@angular/common';
import { DOCUMENT, Injectable, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { PcTimerAction, PcTimerState, PcToast } from '@pantry-cooks/ui';
import { filter } from 'rxjs';

import { CookingPlatform } from './cooking-platform';

/** What a step's timer is for: the step, the recipe it is in, and how long it runs. */
export interface TimerTarget {
  readonly recipeId: string;
  readonly recipeTitle: string;
  readonly recipeSlug: string;
  readonly stepId: string;
  readonly stepNumber: number;
  /** The step's timer, in whole seconds: the server's figure. */
  readonly seconds: number;
}

/** One step's timer, as the service keeps it. */
export interface StepTimer extends TimerTarget {
  readonly key: string;
  readonly state: 'running' | 'paused' | 'done';
  /** When a running timer ends, in epoch milliseconds; null otherwise. */
  readonly endsAt: number | null;
  /** What is left of a paused timer, in milliseconds. */
  readonly leftMs: number;
}

/** A timer as a page draws it: the button's state and the time left in the words a cook reads. */
export interface TimerView {
  readonly state: PcTimerState;
  readonly remaining: string;
}

const STORAGE_KEY = 'pc-step-timers';
const ASKED_KEY = 'pc-step-timers-notifications-asked';
const IDLE: TimerView = { state: 'idle', remaining: '' };

/** "4:05", "1:02:03": the time left as a timer shows it. Formatting a count of seconds, not domain arithmetic. */
export function clockWords(ms: number): string {
  const total = Math.max(0, Math.ceil(ms / 1000));
  const hours = Math.floor(total / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  const seconds = String(total % 60).padStart(2, '0');
  return hours > 0 ? `${hours}:${String(minutes).padStart(2, '0')}:${seconds}` : `${minutes}:${seconds}`;
}

export const timerKey = (recipeId: string, stepId: string) => `${recipeId}:${stepId}`;

/**
 * The recipe an address is about — `/recipes/{slug}` or its cook mode, `/recipes/{slug}/cook` — or null for any other
 * page. Query and fragment are not part of it, so a step, a count or a system never changes which recipe it is.
 */
export function recipeSlugOf(router: Router, url: string): string | null {
  const segments = router.parseUrl(url).root.children['primary']?.segments.map((segment) => segment.path) ?? [];
  const [section, slug, rest, ...more] = segments;
  return section === 'recipes' && slug && (rest === undefined || rest === 'cook') && more.length === 0 ? slug : null;
}

/**
 * Every step timer in the tab (RP.2.4, CK-04): several at once, on the recipe page and in cook mode alike, so a timer
 * started on one is still running on the other.
 *
 * **A timer keeps an end time, never a count.** A background tab is throttled and a locked phone is frozen, so a
 * counter would lose time; an end time cannot — whenever the page runs again, what it shows is right. The tick that
 * redraws the time is once a second and only while a timer runs, and the page catches up the moment it is shown again.
 *
 * **Kept for the tab.** Timers are written to session storage on every change, so a reload restores them, ended
 * ones included.
 *
 * **A timer belongs to its recipe** (the owner's rule, PC-245). Moving between a recipe's page and its cook mode keeps
 * its timers — that is how a recipe is cooked — but leaving for anywhere else, another recipe included, discards them
 * and their toasts, so a timer never shows on a page it is not about. The same rule prunes what a reload restores.
 *
 * **When one ends**, the cook is told the next time this page runs — at once in a visible tab, within a minute or so in
 * a throttled background one, on return to a frozen or locked one: a toast that stays until dismissed (the one
 * announcement — the timer buttons leave theirs to it), a short tone, a vibration where there is one, and a system
 * notification if the cook allowed them, asked for the first time a timer is started, never before. Where the platform
 * cannot do one of those, {@link CookingPlatform} says so. A timer that ended while the tab was closed comes back as
 * ended, with its toast and no tone.
 *
 * **Restored after render.** The server draws no timers, so a page calls {@link restore} after its first render; the
 * browser's first render then matches the server's, and the timers arrive a moment later.
 *
 * Nothing runs on the server: there is no clock to keep there, and nothing is stored.
 */
@Injectable({ providedIn: 'root' })
export class StepTimers {
  private readonly document = inject(DOCUMENT);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly now = signal(Date.now());
  private readonly all = signal<readonly StepTimer[]>([]);
  private readonly alarms = signal<PcToast[]>([]);
  private readonly platform = inject(CookingPlatform);
  private readonly router = inject(Router);
  private restored = false;
  private tick: ReturnType<typeof setInterval> | null = null;
  private audio: AudioContext | null = null;

  /** Every timer, oldest first. */
  readonly timers = this.all.asReadonly();
  /** The toasts for timers that have ended, until each is dismissed. */
  readonly toasts = this.alarms.asReadonly();
  /** How many timers are running or have ended unseen: what a "Timers" count shows. */
  readonly count = computed(() => this.all().length);

  constructor() {
    if (!this.browser) return;
    this.document.addEventListener('visibilitychange', () => {
      if (this.document.visibilityState === 'visible') this.advance();
    });
    // Leaving a recipe — for another one, or any other page — takes its timers with it.
    this.router.events
      .pipe(filter((event): event is NavigationEnd => event instanceof NavigationEnd))
      .subscribe((event) => this.keepOnly(recipeSlugOf(this.router, event.urlAfterRedirects)));
  }

  /**
   * Brings back the tab's timers, once: after a page's first render, never before (see the class remarks). A timer that
   * ended meanwhile ends now, quietly — its toast, no tone.
   */
  restore(): void {
    if (!this.browser || this.restored) return;
    this.restored = true;
    let saved: unknown;
    try {
      saved = JSON.parse(sessionStorage.getItem(STORAGE_KEY) ?? '[]');
    } catch {
      saved = [];
    }
    const kept = Array.isArray(saved) ? saved.filter(isStepTimer) : [];
    const known = new Set(this.all().map((timer) => timer.key));
    this.all.set([...this.all(), ...kept.filter((timer) => !known.has(timer.key))]);
    // A tab reloaded on another page brings back only the timers of the recipe it is on.
    this.keepOnly(recipeSlugOf(this.router, this.router.url));
    this.advance({ quiet: true });
  }

  /** Discards every timer, and its toast, that is not for the recipe `slug` — all of them for a page about none. */
  private keepOnly(slug: string | null): void {
    const leaving = this.all().filter((timer) => timer.recipeSlug !== slug);
    if (leaving.length === 0) return;
    const keys = new Set(leaving.map((timer) => timer.key));
    this.write(this.all().filter((timer) => !keys.has(timer.key)));
    this.alarms.update((toasts) => toasts.filter((toast) => !keys.has(toast.id)));
  }

  /** The timer for one step as its button draws it: idle when it has none. */
  view(recipeId: string, stepId: string): TimerView {
    const timer = this.all().find((candidate) => candidate.key === timerKey(recipeId, stepId));
    return timer ? this.viewOf(timer) : IDLE;
  }

  /** A timer as its button draws it. */
  viewOf(timer: StepTimer): TimerView {
    const now = this.now();
    switch (timer.state) {
      case 'running':
        return { state: 'running', remaining: clockWords((timer.endsAt ?? now) - now) };
      case 'paused':
        return { state: 'paused', remaining: clockWords(timer.leftMs) };
      default:
        return { state: 'done', remaining: '' };
    }
  }

  /** Does what a press of a step's timer button asks. */
  act(target: TimerTarget, action: PcTimerAction): void {
    // A press just after the end, before the next tick, is a press on a timer that has ended.
    if (this.browser) this.advance();
    const key = timerKey(target.recipeId, target.stepId);
    switch (action) {
      case 'start':
        this.start(target);
        return;
      case 'pause':
        this.pause(key);
        return;
      case 'resume':
        this.resume(key);
        return;
      case 'reset':
        this.reset(key);
        return;
    }
  }

  start(target: TimerTarget): void {
    if (!this.browser) return;
    const now = Date.now();
    const key = timerKey(target.recipeId, target.stepId);
    const timer: StepTimer = { ...target, key, state: 'running', endsAt: now + target.seconds * 1000, leftMs: 0 };
    this.write([...this.all().filter((candidate) => candidate.key !== key), timer]);
    this.prepareAlarm();
    this.askToNotify();
  }

  pause(key: string): void {
    const now = Date.now();
    this.update(key, (timer) =>
      timer.state === 'running'
        ? { ...timer, state: 'paused', endsAt: null, leftMs: Math.max(0, (timer.endsAt ?? now) - now) }
        : timer,
    );
  }

  resume(key: string): void {
    const now = Date.now();
    this.update(key, (timer) =>
      timer.state === 'paused' ? { ...timer, state: 'running', endsAt: now + timer.leftMs, leftMs: 0 } : timer,
    );
  }

  /** Takes a timer away — a finished one's toast with it. */
  reset(key: string): void {
    this.write(this.all().filter((timer) => timer.key !== key));
    this.alarms.update((toasts) => toasts.filter((toast) => toast.id !== key));
  }

  dismiss(toastId: string): void {
    this.alarms.update((toasts) => toasts.filter((toast) => toast.id !== toastId));
  }

  /** Moves time on: ends every running timer whose end has passed, and keeps the tick running only while one runs. */
  private advance(options: { quiet?: boolean } = {}): void {
    const now = Date.now();
    this.now.set(now);
    const ended = this.all().filter((timer) => timer.state === 'running' && (timer.endsAt ?? now) <= now);
    if (ended.length > 0) {
      const keys = new Set(ended.map((timer) => timer.key));
      this.write(
        this.all().map((timer) => (keys.has(timer.key) ? { ...timer, state: 'done', endsAt: null, leftMs: 0 } : timer)),
      );
      for (const timer of ended) this.alarm(timer, options.quiet ?? false);
    }
    this.schedule();
  }

  private schedule(): void {
    const running = this.all().some((timer) => timer.state === 'running');
    if (running && this.tick === null) {
      this.tick = setInterval(() => this.advance(), 1000);
    } else if (!running && this.tick !== null) {
      clearInterval(this.tick);
      this.tick = null;
    }
  }

  private update(key: string, change: (timer: StepTimer) => StepTimer): void {
    this.write(this.all().map((timer) => (timer.key === key ? change(timer) : timer)));
  }

  private write(timers: readonly StepTimer[]): void {
    this.all.set(timers);
    this.now.set(Date.now());
    if (this.browser) {
      try {
        sessionStorage.setItem(STORAGE_KEY, JSON.stringify(timers));
      } catch {
        // Storage refused (private mode, full): the timers still run for this page.
      }
      this.schedule();
    }
  }

  private alarm(timer: StepTimer, quiet: boolean): void {
    const message = `Time’s up: step ${timer.stepNumber} of ${timer.recipeTitle}.`;
    this.alarms.update((toasts) => [
      ...toasts.filter((toast) => toast.id !== timer.key),
      { id: timer.key, message, severity: 'warning' },
    ]);
    if (quiet) return;
    this.sound();
    navigator.vibrate?.([300, 150, 300]);
    if ('Notification' in window && Notification.permission === 'granted') {
      try {
        new Notification('Time’s up', { body: message, tag: timer.key });
      } catch {
        // Some platforms only notify from a service worker: the toast and the tone have already said it.
      }
    }
  }

  /** Readies the tone while a press is in hand: a browser plays sound only for a page the cook has touched. */
  private prepareAlarm(): void {
    if (this.audio || typeof AudioContext === 'undefined') return;
    try {
      this.audio = new AudioContext();
    } catch {
      this.audio = null;
    }
  }

  /** Three short beeps. */
  private sound(): void {
    const audio = this.audio;
    if (!audio) return;
    void audio.resume?.();
    for (let beep = 0; beep < 3; beep++) {
      const start = audio.currentTime + beep * 0.35;
      const tone = audio.createOscillator();
      const gain = audio.createGain();
      tone.frequency.value = 880;
      gain.gain.setValueAtTime(0.25, start);
      gain.gain.exponentialRampToValueAtTime(0.001, start + 0.25);
      tone.connect(gain).connect(audio.destination);
      tone.start(start);
      tone.stop(start + 0.25);
    }
  }

  /** Asks once per tab, on the first start — a press, which is when a browser lets a page ask. */
  private askToNotify(): void {
    if (!('Notification' in window) || Notification.permission !== 'default') return;
    try {
      if (sessionStorage.getItem(ASKED_KEY)) return;
      sessionStorage.setItem(ASKED_KEY, '1');
    } catch {
      // Without storage it may ask again next tab; that is all.
    }
    // The answer changes what the tray says ("Notifications are off"), so the platform is read again once it is given.
    void Notification.requestPermission()
      .catch(() => undefined)
      .then(() => this.platform.detect());
  }
}

function isStepTimer(value: unknown): value is StepTimer {
  if (typeof value !== 'object' || value === null) return false;
  const timer = value as Record<string, unknown>;
  return (
    typeof timer['key'] === 'string' &&
    typeof timer['recipeId'] === 'string' &&
    typeof timer['recipeTitle'] === 'string' &&
    typeof timer['recipeSlug'] === 'string' &&
    typeof timer['stepId'] === 'string' &&
    typeof timer['stepNumber'] === 'number' &&
    typeof timer['seconds'] === 'number' &&
    (timer['state'] === 'running' || timer['state'] === 'paused' || timer['state'] === 'done') &&
    (timer['endsAt'] === null || typeof timer['endsAt'] === 'number') &&
    typeof timer['leftMs'] === 'number'
  );
}
