import { DOCUMENT } from '@angular/common';
import { Component, PLATFORM_ID, inject } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { DefaultUrlSerializer, Event as RouterEvent, NavigationEnd, Router } from '@angular/router';
import { Subject } from 'rxjs';

import { CheckOff } from './check-off';
import { CookingPlatform } from './cooking-platform';
import { ScreenWakeLock } from './screen-wake-lock';
import { StepTimers, TimerTarget, clockWords, recipeSlugOf } from './step-timers';

const target = (stepId: string, seconds: number, stepNumber = 1): TimerTarget => ({
  recipeId: 'r1',
  recipeTitle: 'Weeknight Chicken Traybake',
  recipeSlug: 'weeknight-chicken-traybake',
  stepId,
  stepNumber,
  seconds,
});

/** A stand-in for the browser's Notification: what was shown, and what permission was asked. */
class FakeNotification {
  static permission: NotificationPermission = 'default';
  static asked = 0;
  static shown: { title: string; body?: string }[] = [];
  static requestPermission(): Promise<NotificationPermission> {
    FakeNotification.asked++;
    return Promise.resolve(FakeNotification.permission);
  }
  constructor(title: string, options?: NotificationOptions) {
    FakeNotification.shown.push({ title, body: options?.body });
  }
}

/** A stand-in for the router: where the tab is, and a navigation's end, without a route table. */
class RouterStub {
  readonly events = new Subject<RouterEvent>();
  url = '/recipes/weeknight-chicken-traybake';
  private readonly serializer = new DefaultUrlSerializer();
  parseUrl(url: string) {
    return this.serializer.parse(url);
  }
  go(url: string): void {
    this.url = url;
    this.events.next(new NavigationEnd(1, url, url));
  }
}

describe('StepTimers (RP.2.4)', () => {
  const realNotification = (window as unknown as { Notification?: unknown }).Notification;
  let router: RouterStub;
  const configure = () => TestBed.configureTestingModule({ providers: [{ provide: Router, useValue: router }] });

  beforeEach(() => {
    sessionStorage.clear();
    FakeNotification.permission = 'default';
    FakeNotification.asked = 0;
    FakeNotification.shown = [];
    (window as unknown as { Notification: unknown }).Notification = FakeNotification;
    jasmine.clock().install();
    jasmine.clock().mockDate(new Date('2026-12-12T18:00:00Z'));
    router = new RouterStub();
    configure();
  });

  afterEach(() => {
    jasmine.clock().uninstall();
    (window as unknown as { Notification: unknown }).Notification = realNotification;
    sessionStorage.clear();
  });

  it('runs two timers at once, each by its own end time, and ends the shorter first', () => {
    const timers = TestBed.inject(StepTimers);
    timers.start(target('s1', 60, 1));
    timers.start(target('s2', 120, 2));

    jasmine.clock().tick(30_000);
    expect(timers.view('r1', 's1')).toEqual({ state: 'running', remaining: '0:30' });
    expect(timers.view('r1', 's2')).toEqual({ state: 'running', remaining: '1:30' });

    jasmine.clock().tick(31_000);
    expect(timers.view('r1', 's1').state).toBe('done');
    expect(timers.view('r1', 's2')).toEqual({ state: 'running', remaining: '0:59' });
    expect(timers.toasts().map((toast) => toast.message)).toEqual(['Time’s up: step 1 of Weeknight Chicken Traybake.']);
    expect(timers.toasts()[0].severity).toBe('warning');
  });

  it('keeps time while the page is not running, and catches up the moment it is shown again', () => {
    const timers = TestBed.inject(StepTimers);
    timers.start(target('s1', 300));

    // A frozen tab: the clock moves, but no tick runs. The end time is what counts.
    jasmine.clock().mockDate(new Date('2026-12-12T18:10:00Z'));
    TestBed.inject(DOCUMENT).dispatchEvent(new Event('visibilitychange'));

    expect(timers.view('r1', 's1').state).toBe('done');
    expect(timers.toasts().length).toBe(1);
  });

  it('pauses and resumes without losing a second, and a reset takes the timer and its alarm away', () => {
    const timers = TestBed.inject(StepTimers);
    timers.start(target('s1', 90));
    jasmine.clock().tick(20_000);
    timers.act(target('s1', 90), 'pause');
    jasmine.clock().tick(600_000);
    expect(timers.view('r1', 's1')).toEqual({ state: 'paused', remaining: '1:10' });

    timers.act(target('s1', 90), 'resume');
    jasmine.clock().tick(70_000);
    expect(timers.view('r1', 's1').state).toBe('done');

    timers.act(target('s1', 90), 'reset');
    expect(timers.view('r1', 's1')).toEqual({ state: 'idle', remaining: '' });
    expect(timers.timers()).toEqual([]);
    expect(timers.toasts()).toEqual([]);
  });

  it('comes back after a reload in the same tab, ended timers ending as it does', () => {
    TestBed.inject(StepTimers).start(target('s1', 60));
    TestBed.inject(StepTimers).start(target('s2', 600, 2));

    TestBed.resetTestingModule();
    jasmine.clock().mockDate(new Date('2026-12-12T18:02:00Z'));
    FakeNotification.permission = 'granted';
    configure();
    const reloaded = TestBed.inject(StepTimers);

    // Nothing until the page asks, after its first render: the server drew no timers.
    expect(reloaded.timers()).toEqual([]);
    reloaded.restore();

    expect(reloaded.view('r1', 's1').state).toBe('done');
    expect(reloaded.view('r1', 's2')).toEqual({ state: 'running', remaining: '8:00' });
    // Ended while the tab was away: its toast, but no notification on load.
    expect(reloaded.toasts().length).toBe(1);
    expect(FakeNotification.shown).toEqual([]);
  });

  it('treats a press just after the end, before the next tick, as a press on an ended timer', () => {
    const timers = TestBed.inject(StepTimers);
    timers.start(target('s1', 60));
    jasmine.clock().mockDate(new Date('2026-12-12T18:01:00.500Z')); // the clock moves, no tick has run

    timers.act(target('s1', 60), 'pause');

    expect(timers.view('r1', 's1').state).toBe('done');
  });

  it('asks to notify on the first start only, notifies when allowed, and reads the answer again', async () => {
    const platform = TestBed.inject(CookingPlatform);
    const detect = spyOn(platform, 'detect').and.callThrough();
    const timers = TestBed.inject(StepTimers);
    timers.start(target('s1', 60));
    timers.start(target('s2', 60, 2));
    expect(FakeNotification.asked).toBe(1);
    await Promise.resolve();
    await Promise.resolve();
    expect(detect).toHaveBeenCalled();

    FakeNotification.permission = 'granted';
    jasmine.clock().tick(61_000);
    expect(FakeNotification.shown.map((shown) => shown.body)).toEqual([
      'Time’s up: step 1 of Weeknight Chicken Traybake.',
      'Time’s up: step 2 of Weeknight Chicken Traybake.',
    ]);
  });

  it('keeps a recipe’s timers between its page and its cook mode, and discards them, toasts too, on leaving it', () => {
    const timers = TestBed.inject(StepTimers);
    timers.start(target('s1', 60, 1));
    timers.start(target('s2', 600, 2));
    jasmine.clock().tick(61_000);
    expect(timers.toasts().length).toBe(1);

    router.go('/recipes/weeknight-chicken-traybake/cook?step=2&units=metric');
    router.go('/recipes/weeknight-chicken-traybake?servings=6');
    expect(timers.timers().length).toBe(2);

    router.go('/recipes/chickpea-stew');
    expect(timers.timers()).toEqual([]);
    expect(timers.toasts()).toEqual([]);
    expect(JSON.parse(sessionStorage.getItem('pc-step-timers')!)).toEqual([]);
  });

  it('discards them for any page that is not the recipe’s', () => {
    for (const away of ['/', '/search?q=weeknight-chicken-traybake', '/recipes/weeknight-chicken-traybake/print']) {
      router.url = '/recipes/weeknight-chicken-traybake';
      const timers = TestBed.inject(StepTimers);
      timers.start(target('s1', 60));
      router.go(away);
      expect(timers.timers()).withContext(away).toEqual([]);
    }
  });

  it('brings back after a reload only the timers of the recipe the tab is on', () => {
    TestBed.inject(StepTimers).start(target('s1', 600));

    TestBed.resetTestingModule();
    router = new RouterStub();
    router.url = '/recipes/chickpea-stew';
    configure();
    const elsewhere = TestBed.inject(StepTimers);
    elsewhere.restore();

    expect(elsewhere.timers()).toEqual([]);
  });

  it('reads which recipe an address is about, whatever its query', () => {
    const real = new RouterStub();
    expect(recipeSlugOf(real as unknown as Router, '/recipes/lemony-traybake')).toBe('lemony-traybake');
    expect(recipeSlugOf(real as unknown as Router, '/recipes/lemony-traybake/cook?step=3#x')).toBe('lemony-traybake');
    expect(recipeSlugOf(real as unknown as Router, '/recipes/lemony-traybake/print')).toBeNull();
    expect(recipeSlugOf(real as unknown as Router, '/recipes')).toBeNull();
    expect(recipeSlugOf(real as unknown as Router, '/search?q=lemony')).toBeNull();
  });

  it('writes the time left as a timer shows it', () => {
    expect(clockWords(65_000)).toBe('1:05');
    expect(clockWords(3_723_000)).toBe('1:02:03');
    expect(clockWords(400)).toBe('0:01');
    expect(clockWords(-5)).toBe('0:00');
  });

  it('keeps nothing and runs nothing on the server', () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [
        { provide: PLATFORM_ID, useValue: 'server' },
        { provide: Router, useValue: router },
      ],
    });
    const timers = TestBed.inject(StepTimers);
    timers.start(target('s1', 60));
    expect(timers.timers()).toEqual([]);
    expect(sessionStorage.length).toBe(0);
  });
});

describe('CheckOff (RP.2.5)', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({});
  });

  afterEach(() => sessionStorage.clear());

  it('keeps a recipe’s checks for the tab, apart from another recipe’s, and clears them', () => {
    const checks = TestBed.inject(CheckOff);
    checks.load('r1');
    checks.set('r1', 'l1', true);
    checks.set('r1', 'l2', true);
    checks.set('r2', 'l1', true);
    checks.set('r1', 'l2', false);

    expect(checks.isChecked('r1', 'l1')).toBeTrue();
    expect(checks.isChecked('r1', 'l2')).toBeFalse();
    expect(checks.count('r1')).toBe(1);
    expect(JSON.parse(sessionStorage.getItem('pc-checked:r1')!)).toEqual(['l1']);

    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    const reloaded = TestBed.inject(CheckOff);
    expect(reloaded.isChecked('r1', 'l1')).toBeFalse(); // nothing until the page asks, after render
    reloaded.load('r1');
    expect(reloaded.isChecked('r1', 'l1')).toBeTrue();

    reloaded.clear('r1');
    expect(reloaded.count('r1')).toBe(0);
    expect(sessionStorage.getItem('pc-checked:r1')).toBeNull();
  });

  it('never writes over checks the page has not read', () => {
    sessionStorage.setItem('pc-checked:r9', JSON.stringify(['l1']));
    const checks = TestBed.inject(CheckOff);

    checks.set('r9', 'l2', true); // no load first: an in-app link the page has not caught up with

    expect(JSON.parse(sessionStorage.getItem('pc-checked:r9')!)).toEqual(['l1', 'l2']);
  });

  it('reads nothing and stores nothing on the server', () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ providers: [{ provide: PLATFORM_ID, useValue: 'server' }] });
    const checks = TestBed.inject(CheckOff);
    checks.load('r1');
    checks.set('r1', 'l1', true);
    expect(sessionStorage.length).toBe(0);
  });
});

/** A stand-in for the Screen Wake Lock API: how many locks were taken, and the one held. */
class FakeWakeLock {
  requests = 0;
  refuse = false;
  held: { released: boolean; listeners: (() => void)[]; release: () => Promise<void> } | null = null;
  request(): Promise<unknown> {
    this.requests++;
    if (this.refuse) return Promise.reject(new Error('NotAllowedError'));
    const sentinel = {
      released: false,
      listeners: [] as (() => void)[],
      release: () => {
        sentinel.released = true;
        sentinel.listeners.forEach((listener) => listener());
        return Promise.resolve();
      },
      addEventListener: (_type: string, listener: () => void) => sentinel.listeners.push(listener),
    };
    this.held = sentinel;
    return Promise.resolve(sentinel);
  }
}

@Component({ selector: 'pc-wake-host', template: '', providers: [ScreenWakeLock] })
class WakeHostComponent {
  readonly lock = inject(ScreenWakeLock);
}

describe('ScreenWakeLock (RP.2.3)', () => {
  let fake: FakeWakeLock;

  beforeEach(() => {
    fake = new FakeWakeLock();
    Object.defineProperty(navigator, 'wakeLock', { configurable: true, value: fake });
  });

  // The stand-in is the navigator's own property, over the browser's: removing it puts the browser's back.
  afterEach(() => delete (navigator as unknown as { wakeLock?: unknown }).wakeLock);

  it('keeps the screen on, lets the cook turn it off, and takes it back when the page is shown again', async () => {
    const fixture = TestBed.createComponent(WakeHostComponent);
    const lock = fixture.componentInstance.lock;

    // Read after render, so the server's page and the browser's first render agree.
    expect(lock.supported()).toBeFalse();
    lock.check();
    expect(lock.supported()).toBeTrue();
    await lock.acquire();
    expect(lock.active()).toBeTrue();

    // The browser drops the lock when the page is hidden; coming back takes it again.
    fake.held!.release();
    expect(lock.active()).toBeFalse();
    document.dispatchEvent(new Event('visibilitychange'));
    await Promise.resolve();
    await Promise.resolve();
    expect(fake.requests).toBe(2);
    expect(lock.active()).toBeTrue();

    await lock.set(false);
    expect(lock.active()).toBeFalse();
    expect(fake.held!.released).toBeTrue();

    // Leaving cook mode lets go.
    await lock.set(true);
    fixture.destroy();
    expect(fake.held!.released).toBeTrue();
  });

  it('says the screen is not kept on when the browser refuses, and that it cannot when there is no wake lock', async () => {
    fake.refuse = true;
    const refused = TestBed.createComponent(WakeHostComponent).componentInstance.lock;
    await refused.acquire();
    expect(refused.active()).toBeFalse();

    TestBed.resetTestingModule();
    Object.defineProperty(navigator, 'wakeLock', { configurable: true, value: undefined });
    const missing = TestBed.createComponent(WakeHostComponent).componentInstance.lock;
    missing.check();
    expect(missing.supported()).toBeFalse();
    await missing.acquire();
    expect(missing.active()).toBeFalse();
  });

  it('lets go of a lock the browser grants after cook mode has closed or the cook switched it off', async () => {
    let grant!: (sentinel: unknown) => void;
    let granted!: { released: boolean };
    fake.request = () => {
      fake.requests++;
      return new Promise((resolve) => {
        grant = () => {
          granted = {
            released: false,
            release: () => {
              granted.released = true;
              return Promise.resolve();
            },
            addEventListener: () => undefined,
          } as unknown as { released: boolean };
          resolve(granted);
        };
      });
    };
    const fixture = TestBed.createComponent(WakeHostComponent);
    const pending = fixture.componentInstance.lock.acquire();
    fixture.destroy(); // Escape, a moment after opening
    grant(undefined);
    await pending;

    expect(granted.released).toBeTrue();
    expect(fixture.componentInstance.lock.active()).toBeFalse();
  });
});

describe('CookingPlatform (RP.2.4)', () => {
  const realNotification = (window as unknown as { Notification?: unknown }).Notification;

  function detectAs(agent: string, permission: NotificationPermission | null, touchPoints = 0): string[] {
    spyOnProperty(navigator, 'userAgent', 'get').and.returnValue(agent);
    spyOnProperty(navigator, 'maxTouchPoints', 'get').and.returnValue(touchPoints);
    if (permission === null) delete (window as unknown as { Notification?: unknown }).Notification;
    else (window as unknown as { Notification: unknown }).Notification = { permission };
    TestBed.configureTestingModule({});
    const platform = TestBed.inject(CookingPlatform);
    expect(platform.timerWords()).toEqual([]); // nothing is said before the browser has been asked
    platform.detect();
    return platform.timerWords();
  }

  afterEach(() => {
    (window as unknown as { Notification?: unknown }).Notification = realNotification;
  });

  it('says what an iPhone’s Safari cannot do for a timer', () => {
    expect(detectAs('Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) Safari', null)).toEqual([
      'Safari can’t notify you from a website, and it pauses this page while your screen is locked: the alarm sounds when you come back.',
    ]);
  });

  it('counts an iPad that calls itself a Mac as an iPad', () => {
    expect(detectAs('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) Safari', 'default', 5).length).toBe(1);
  });

  it('says an Android phone may hold the alarm, and that refused notifications leave the page’s own', () => {
    expect(detectAs('Mozilla/5.0 (Linux; Android 15) Chrome', 'denied')).toEqual([
      'When your screen is off, the alarm may sound only when you come back.',
      'Notifications are off, so keep this page open to hear the alarm.',
    ]);
  });

  it('says nothing for a desktop browser that may notify', () => {
    expect(detectAs('Mozilla/5.0 (Windows NT 10.0) Chrome', 'granted')).toEqual([]);
  });
});
