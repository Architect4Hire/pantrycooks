import { DOCUMENT } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, Injector, PLATFORM_ID, REQUEST_CONTEXT, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { NO_ANSWER } from '../../models/account.models';
import { AdSlot, decodeAdSlots } from '../../models/ad.models';
import { AD_READ_TIMEOUT_MS, AdsApiService } from '../../services/ads-api.service';
import { AD_MARGIN_PX, AD_TURN_MS, AdLoader } from './ad-loader';
import { AdSlotComponent } from './ad-slot.component';

/** An observer a test tells what is in view. */
class FakeObserver {
  static readonly all: FakeObserver[] = [];
  target: Element | null = null;
  constructor(
    private readonly seen: IntersectionObserverCallback,
    readonly options: IntersectionObserverInit,
  ) {
    FakeObserver.all.push(this);
  }
  observe(target: Element): void {
    this.target = target;
  }
  disconnect(): void {
    this.target = null;
  }
  /** Says the slot is, or is not, within the margin. */
  show(isIntersecting = true): void {
    if (this.target)
      this.seen([{ isIntersecting } as IntersectionObserverEntry], this as unknown as IntersectionObserver);
  }
}

const real = window.IntersectionObserver;
beforeEach(() => {
  FakeObserver.all.length = 0;
  window.IntersectionObserver = FakeObserver as unknown as typeof IntersectionObserver;
});
afterEach(() => (window.IntersectionObserver = real));

describe('AdLoader (MN-01, RP.4.7)', () => {
  const watch = (loader: AdLoader, name: string, started: string[]) =>
    loader.watch(document.createElement('div'), () => started.push(name));

  it('fetches nothing until its slot is nearly in view', () => {
    const started: string[] = [];
    watch(TestBed.inject(AdLoader), 'a', started);

    expect(FakeObserver.all[0].options.rootMargin).toBe(`${AD_MARGIN_PX}px 0px`);
    FakeObserver.all[0].show(false);
    expect(started).toEqual([]);
    FakeObserver.all[0].show();
    expect(started).toEqual(['a']);
  });

  it('waits for the page itself to load first', () => {
    const waiting: (() => void)[] = [];
    const page = {
      readyState: 'interactive',
      defaultView: { addEventListener: (_name: string, then: () => void) => waiting.push(then) },
    };
    const loader = Injector.create({
      providers: [
        { provide: DOCUMENT, useValue: page },
        { provide: AdLoader, useClass: AdLoader },
      ],
    }).get(AdLoader);
    const started: string[] = [];
    watch(loader, 'a', started);
    const gone = watch(loader, 'gone', started);
    expect(FakeObserver.all.length).toBe(0);

    // A slot that left before the page had loaded is not watched for when it has.
    gone.stop();
    for (const then of waiting) then();
    expect(FakeObserver.all.length).toBe(1);
  });

  it('fetches one at a time, the next when the one before has come, or has had its turn', () => {
    jasmine.clock().install();
    try {
      const loader = TestBed.inject(AdLoader);
      const started: string[] = [];
      const a = watch(loader, 'a', started);
      watch(loader, 'b', started);
      watch(loader, 'c', started);
      for (const observer of FakeObserver.all) observer.show();
      expect(started).toEqual(['a']);

      a.done();
      expect(started).toEqual(['a', 'b']);

      // An ad that never comes keeps nobody waiting for ever.
      jasmine.clock().tick(AD_TURN_MS);
      expect(started).toEqual(['a', 'b', 'c']);

      // A late word from one whose turn is over ends nobody else's.
      a.done();
      expect(started).toEqual(['a', 'b', 'c']);
    } finally {
      jasmine.clock().uninstall();
    }
  });

  it('forgets a slot that has gone from the page, waiting or fetching', () => {
    const loader = TestBed.inject(AdLoader);
    const started: string[] = [];
    const a = watch(loader, 'a', started);
    const b = watch(loader, 'b', started);
    watch(loader, 'c', started);
    for (const observer of FakeObserver.all) observer.show();

    b.stop();
    a.stop();
    expect(started).toEqual(['a', 'c']);
  });
});

@Component({
  imports: [AdSlotComponent],
  template: `<div [style.width.px]="width()"><pc-ad-slot [slot]="slot" /></div>`,
})
class HostComponent {
  readonly width = signal(360);
  readonly slot: AdSlot = { key: 'recipe-middle', frameUrl: 'http://127.0.0.1:9/frame?slot=recipe-middle' };
}

describe('AdSlotComponent (MN-01, RP.4.7)', () => {
  let fixture: ComponentFixture<HostComponent>;

  async function draw(width: number): Promise<HTMLElement> {
    fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.width.set(width);
    // Attached, because a container's size is only worked out in a document.
    document.body.appendChild(fixture.nativeElement);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  afterEach(() => {
    fixture.nativeElement.remove();
    fixture.destroy();
  });

  const box = (el: HTMLElement) => {
    const { width, height } = el.querySelector('.box')!.getBoundingClientRect();
    return `${width}x${height}`;
  };

  it('holds its space from the first paint, in the size there is room for, and keeps it when the ad comes', async () => {
    for (const [width, size] of [
      [360, '300x250'],
      [608, '300x250'],
      [904, '728x90'],
    ] as const) {
      const el = await draw(width);
      const slot = el.querySelector('pc-ad-slot')!;
      const before = slot.getBoundingClientRect().height;
      expect(box(el)).toBe(size);
      expect(el.querySelector('iframe')).withContext('nothing fetched yet').toBeNull();

      FakeObserver.all.at(-1)!.show();
      fixture.detectChanges();
      const frame = el.querySelector('iframe')!;
      expect(frame.src).toBe(`http://127.0.0.1:9/frame?slot=recipe-middle&size=${size}`);
      expect(box(el)).toBe(size);
      expect(slot.getBoundingClientRect().height).toBe(before);
      // Gone from the page, so the next one's turn comes.
      fixture.nativeElement.remove();
      fixture.destroy();
    }
  });

  it('is not drawn at all, and takes no room, where the smallest ad does not fit', async () => {
    const el = await draw(288);
    expect(el.querySelector('pc-ad-slot')!.getBoundingClientRect().height).toBe(0);
  });

  it('gives the ad no storage, no way to move the reader, no cookie and no word of the page', async () => {
    const el = await draw(360);
    FakeObserver.all.at(-1)!.show();
    fixture.detectChanges();
    const frame = el.querySelector('iframe')!;

    expect([...frame.sandbox].sort()).toEqual(['allow-popups', 'allow-popups-to-escape-sandbox', 'allow-scripts']);
    expect(frame.hasAttribute('credentialless')).toBeTrue();
    expect(frame.getAttribute('referrerpolicy')).toBe('no-referrer');
    expect(frame.getAttribute('allow')).toBe('');
    expect(frame.getAttribute('name')).toBeNull();
    expect([...new URL(frame.src).searchParams.keys()]).toEqual(['slot', 'size']);
  });

  it('says what it is, to a reader and to a screen reader', async () => {
    const el = await draw(360);
    expect(el.querySelector('.label')!.textContent).toBe('Advertisement');
    expect(el.querySelector('aside')!.getAttribute('aria-label')).toBe('Advertisement');
    FakeObserver.all.at(-1)!.show();
    fixture.detectChanges();
    expect(el.querySelector('iframe')!.title).toBe('Advertisement');
  });

  it('is on neither paper nor a page without JavaScript', async () => {
    const el = await draw(360);
    const slot = el.querySelector('pc-ad-slot')!;
    // A test can switch to neither, so what is held under each is applied to the screen in turn, and put back.
    for (const media of ['print', '(scripting: none)']) {
      const rules = [...document.styleSheets]
        .flatMap((sheet) => [...sheet.cssRules])
        .filter((rule): rule is CSSMediaRule => rule instanceof CSSMediaRule && rule.media.mediaText === media);
      expect(slot.checkVisibility()).withContext('on screen').toBeTrue();
      try {
        for (const rule of rules) rule.media.mediaText = 'all';
        expect(slot.checkVisibility()).withContext(media).toBeFalse();
      } finally {
        for (const rule of rules) rule.media.mediaText = media;
      }
    }
  });
});

describe('the ads contract', () => {
  it('reads the slots, and refuses an address a public page may not frame', () => {
    const slot = { key: 'recipe-end', frameUrl: 'https://ads.example.com/f?slot=recipe-end' };
    expect(decodeAdSlots({ slots: [slot] })).toEqual([slot]);
    expect(decodeAdSlots({ slots: [] })).toEqual([]);
    for (const frameUrl of [
      'http://ads.example.com/f',
      'http://localhost.evil.example/f',
      'javascript:alert(1)',
      '/f',
      4,
    ]) {
      expect(decodeAdSlots({ slots: [{ ...slot, frameUrl }] }))
        .withContext(String(frameUrl))
        .toBeNull();
    }
    expect(decodeAdSlots({})).toBeNull();
    expect(decodeAdSlots({ slots: [null] })).toBeNull();
  });

  function setUp(platform: 'browser' | 'server', origin: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: PLATFORM_ID, useValue: platform },
        { provide: REQUEST_CONTEXT, useValue: { cspNonce: 'n', commerceApiOrigin: origin } },
      ],
    });
    return { api: TestBed.inject(AdsApiService), http: TestBed.inject(HttpTestingController) };
  }

  it('is asked which kind of page this is and nothing else, from the server and from the browser', async () => {
    const browser = setUp('browser', null);
    void browser.api.slots('recipe');
    const sent = browser.http.expectOne('/api/v1/ads/slots?page=recipe').request;
    expect(sent.headers.keys()).toEqual([]);

    TestBed.resetTestingModule();
    const server = setUp('server', 'http://commerce-api:5391');
    void server.api.slots('article');
    server.http.expectOne('http://commerce-api:5391/api/v1/ads/slots?page=article');

    TestBed.resetTestingModule();
    expect(await setUp('server', null).api.slots('recipe')).toEqual({ ok: false, problem: NO_ANSWER });
  });

  it('keeps a page waiting no longer than its own short time', async () => {
    jasmine.clock().install();
    try {
      const { api, http } = setUp('server', 'http://commerce-api:5391');
      const answer = api.slots('recipe');
      http.expectOne('http://commerce-api:5391/api/v1/ads/slots?page=recipe');
      jasmine.clock().tick(AD_READ_TIMEOUT_MS + 1);
      expect((await answer).ok).toBeFalse();
    } finally {
      jasmine.clock().uninstall();
    }
  });
});
