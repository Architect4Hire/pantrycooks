import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { PLATFORM_ID, REQUEST_CONTEXT, RESPONSE_INIT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER, Outcome } from '../../models/account.models';
import { HomeFeed, decodeHomeFeed } from '../../models/home.models';
import { HomeApiService } from '../../services/home-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { HomeComponent } from './home.component';
import { HomeOutcome, homePageResolver } from './home-page.resolver';
import { moreWords } from './home-words';

/** A card's picture as Search answers it: the recipe page's shape without a credit. */
const picture = (id: string) => ({
  assetId: id,
  width: 1600,
  height: 1200,
  altText: 'A tray of chicken and peppers',
  sources: ['avif', 'jpeg'].map((format) => ({
    format,
    mediaType: `image/${format}`,
    srcset: `/api/v1/media/renditions/${id}-${format}-400 400w`,
    renditions: [{ url: `/api/v1/media/renditions/${id}-${format}-400`, width: 400, height: 300 }],
  })),
});

const result = (n: number, overrides: Record<string, unknown> = {}) => ({
  id: `0193a6c0-0000-7000-8000-${String(n).padStart(12, '0')}`,
  slug: `chicken-${n}`,
  title: `Chicken ${n}`,
  summary: null,
  byline: 'PantryCooks editors',
  tested: n === 1,
  totalMinutes: n === 2 ? null : 45,
  difficulty: 'easy',
  picture: n === 1 ? picture('hero') : null,
  ...overrides,
});

const row = (key: string, heading: string, overrides: Record<string, unknown> = {}) => ({
  key,
  heading,
  lede: null,
  moreQuery: null,
  fallbackOf: null,
  asOf: null,
  recipes: [result(1), result(2)],
  ...overrides,
});

const wire = (overrides: Record<string, unknown> = {}) => ({
  computedAt: '2026-12-12T09:00:00+00:00',
  rows: [
    row('trending', 'Popular this week', { lede: 'What everyone has been cooking.', moreQuery: 'sort=newest' }),
    row('seasonal', 'In season this winter', { moreQuery: 'season=winter' }),
    row('picks', 'From the test kitchen'),
  ],
  ...overrides,
});

const feed = (overrides: Record<string, unknown> = {}): HomeFeed => {
  const decoded = decodeHomeFeed(wire(overrides));
  if (!decoded) throw new Error('The fixture no longer decodes.');
  return decoded;
};

describe('decodeHomeFeed', () => {
  it('decodes the rows as the contract writes them, each card in the search answer’s shape', () => {
    const decoded = feed();
    expect(decoded.rows.map((r) => r.key)).toEqual(['trending', 'seasonal', 'picks']);
    expect(decoded.rows[0].moreQuery).toBe('sort=newest');
    expect(decoded.rows[0].recipes[0].picture?.sources[1].renditions[0].url).toBe(
      '/api/v1/media/renditions/hero-jpeg-400',
    );
    expect(decoded.rows[2].lede).toBeNull();
  });

  it('reads a row key it has not been taught, so a new row needs no new browser', () => {
    const decoded = decodeHomeFeed(wire({ rows: [row('hub', 'Weeknight dinners')] }));
    expect(decoded?.rows[0].key).toBe('hub');
  });

  it('refuses an answer it cannot trust, rather than drawing part of it', () => {
    expect(decodeHomeFeed(wire({ rows: 'trending' }))).toBeNull();
    expect(decodeHomeFeed(wire({ computedAt: 12 }))).toBeNull();
    expect(
      decodeHomeFeed(wire({ rows: [row('trending', 'Popular', { recipes: [result(1, { tested: 'yes' })] })] })),
    ).toBeNull();
    expect(decodeHomeFeed(wire({ rows: [row('trending', 'Popular', { heading: 3 })] }))).toBeNull();
  });
});

describe('home words', () => {
  it('names which list a "See all" link leads to, leaving the server’s heading exactly as it is', () => {
    expect(moreWords('Popular this week')).toBe('See all Popular this week');

    // Never recased: a heading starting with a proper noun comes back wrong from any rule the page could apply.
    expect(moreWords('PantryCooks picks')).toBe('See all PantryCooks picks');
  });
});

describe('HomeApiService', () => {
  function setUp(platform: 'browser' | 'server', origin: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: PLATFORM_ID, useValue: platform },
        { provide: REQUEST_CONTEXT, useValue: { cspNonce: 'n', searchApiOrigin: origin } },
      ],
    });
    return { api: TestBed.inject(HomeApiService), http: TestBed.inject(HttpTestingController) };
  }

  it('reads the feed through the gateway in the browser, asking for nothing personal by default', async () => {
    const { api, http } = setUp('browser', null);
    const answer = api.feed();

    const request = http.expectOne((r) => r.url === '/api/v1/search/home');
    expect(request.request.params.keys()).toEqual([]);
    request.flush(wire());
    expect((await answer).ok).toBeTrue();
    http.verify();
  });

  it('asks for the visitor’s own first row only when told to', async () => {
    const { api, http } = setUp('browser', null);
    const answer = api.feed(true);

    const request = http.expectOne((r) => r.url === '/api/v1/search/home');
    expect(request.request.params.get('forYou')).toBe('true');
    request.flush(wire());
    expect((await answer).ok).toBeTrue();
    http.verify();
  });

  it('calls Search directly on the server, and never asks for anything personal there', async () => {
    const { api, http } = setUp('server', 'http://search');
    const answer = api.feed();

    const request = http.expectOne((r) => r.url === 'http://search/api/v1/search/home');
    expect(request.request.params.keys()).toEqual([]);
    request.flush(wire());
    expect((await answer).ok).toBeTrue();
    http.verify();
  });

  it('answers no answer on the server when service discovery found no Search', async () => {
    const { api, http } = setUp('server', null);
    expect((await api.feed()).ok).toBeFalse();
    http.verify();
  });
});

describe('homePageResolver', () => {
  let answer: Outcome<HomeFeed>;
  let response: ResponseInit;
  let asked: boolean[];

  function resolve() {
    asked = [];
    response = { status: 200, headers: new Headers() };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: PLATFORM_ID, useValue: 'server' },
        { provide: RESPONSE_INIT, useValue: response },
        {
          provide: HomeApiService,
          useValue: {
            feed: (forYou = false) => {
              asked.push(forYou);
              return Promise.resolve(answer);
            },
          },
        },
      ],
    });
    return TestBed.runInInjectionContext(() =>
      homePageResolver({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
    ) as Promise<HomeOutcome>;
  }

  it('reads the feed with nothing personal asked for, and answers 200', async () => {
    answer = { ok: true, value: feed() };
    const outcome = await resolve();

    expect(asked).toEqual([false]);
    expect(outcome.kind).toBe('ready');
    expect(response.status).toBe(200);
  });

  it('answers a Search that did not answer with 503 and Retry-After, and still a page', async () => {
    answer = { ok: false, problem: NO_ANSWER };
    expect((await resolve()).kind).toBe('unavailable');
    expect(response.status).toBe(503);
    expect((response.headers as Headers).get('Retry-After')).toBe('120');
  });
});

describe('HomeComponent', () => {
  let outcome: HomeOutcome;
  let harness: RouterTestingHarness;
  let api: jasmine.SpyObj<HomeApiService>;
  let session: SessionState;

  /** @param own What a browser ask for the visitor's own row answers, when the test expects one. */
  async function open(own?: Outcome<HomeFeed>): Promise<HTMLElement> {
    api = jasmine.createSpyObj<HomeApiService>('HomeApiService', ['feed']);
    api.feed.and.resolveTo(own ?? { ok: false, problem: NO_ANSWER });
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: '', component: HomeComponent, resolve: { home: () => outcome } },
          { path: 'recipes/:slug', children: [] },
        ]),
        { provide: HomeApiService, useValue: api },
        { provide: SessionService, useValue: { session: () => session, ensureChecked: () => Promise.resolve() } },
      ],
    });
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/');
    harness.fixture.detectChanges();
    return harness.routeNativeElement!;
  }

  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

  beforeEach(() => {
    session = { status: 'signed-out' };
  });

  afterEach(() => harness?.fixture.destroy());

  it('draws a row a heading, in the server’s order, with one card a recipe', async () => {
    outcome = { kind: 'ready', feed: feed() };
    const el = await open();

    expect(text(el.querySelector('h1'))).toBe('Find a recipe');
    expect([...el.querySelectorAll('pc-list-shell h2')].map((h) => text(h))).toEqual([
      'Popular this week',
      'In season this winter',
      'From the test kitchen',
    ]);
    expect(el.querySelectorAll('pc-recipe-card').length).toBe(6);
    expect(el.querySelector('a[href="/recipes/chicken-1"]')).toBeTruthy();
  });

  it('links a row to the search it stands for, and draws no link where there is none', async () => {
    outcome = { kind: 'ready', feed: feed() };
    const el = await open();

    const more = [...el.querySelectorAll('a[href^="/search?"]')] as HTMLAnchorElement[];
    expect(more.map((a) => a.getAttribute('href'))).toEqual(['/search?sort=newest', '/search?season=winter']);

    // The visible words are short and the same down the page; the accessible name says which list, and still
    // contains what is shown (WCAG 2.5.3).
    expect(text(more[0])).toBe('See all');
    expect(more[0].getAttribute('aria-label')).toBe('See all Popular this week');
  });

  it('lays a row out as a grid, not masonry: a shelf of pictures is read along its rows', async () => {
    outcome = { kind: 'ready', feed: feed() };
    const el = await open();
    expect(el.querySelector('ul[pcCardGrid]')?.getAttribute('data-flow')).toBeNull();
  });

  it('fetches the first card of the first row at high priority, and no other', async () => {
    outcome = { kind: 'ready', feed: feed() };
    const el = await open();

    // The likely largest paint of a public page (`.claude/rules/seo-ssr.md`).
    const images = [...el.querySelectorAll('img')] as HTMLImageElement[];
    expect(images.length).toBeGreaterThan(1);
    expect(images.filter((img) => img.getAttribute('fetchpriority') === 'high').length).toBe(1);
    expect(images[0].getAttribute('fetchpriority')).toBe('high');
  });

  it('says so when the feed loaded with nothing in it, rather than drawing a blank page', async () => {
    outcome = { kind: 'ready', feed: feed({ rows: [] }) };
    const el = await open();

    expect(text(el.querySelector('pc-empty-state'))).toContain('No recipes yet');
    expect(el.querySelectorAll('pc-list-shell').length).toBe(0);

    // Still the front door, and still indexable: there is nothing wrong with the page.
    expect(document.querySelector('meta[name="robots"]')).toBeNull();
  });

  it('says a row’s own sentence, where the server sent one', async () => {
    outcome = { kind: 'ready', feed: feed() };
    const el = await open();
    expect([...el.querySelectorAll('.row-lede')].map((p) => text(p))).toEqual(['What everyone has been cooking.']);
  });

  it('says what happened when Search did not answer, and asks a crawler not to keep it', async () => {
    outcome = { kind: 'unavailable' };
    const el = await open();

    expect(el.querySelectorAll('pc-recipe-card').length).toBe(0);
    expect(text(el.querySelector('pc-notice'))).toContain('Recipes aren’t loading just now. Try again in a moment.');
    expect(text(el.querySelector('pc-notice'))).not.toContain('your connection');
    expect(document.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex');
  });

  it('writes a canonical head for the front door, and no noindex when it loaded', async () => {
    outcome = { kind: 'ready', feed: feed() };
    await open();

    expect(document.title).toBe('Find a recipe · PantryCooks');
    expect(document.querySelector('meta[name="robots"]')).toBeNull();
    expect(document.querySelector('link[rel="canonical"]')?.getAttribute('href')).toContain('/');
  });

  it('asks Search for nothing while the visitor is signed out, so the page stays the same for everyone', async () => {
    outcome = { kind: 'ready', feed: feed() };
    const el = await open();

    expect(api.feed).not.toHaveBeenCalled();
    expect(text(el.querySelector('pc-list-shell h2'))).toBe('Popular this week');
  });

  it('swaps in the visitor’s own first row once the browser knows they are signed in (PC-204)', async () => {
    outcome = { kind: 'ready', feed: feed() };
    session = { status: 'signed-in', displayName: 'Ada' };

    const el = await open({
      ok: true,
      value: feed({
        rows: [
          row('for-you', 'For you', {
            fallbackOf: 'trending',
            lede: 'Save a few recipes and this row will follow your taste.',
          }),
        ],
      }),
    });

    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect(api.feed).toHaveBeenCalledWith(true);
    const headings = [...el.querySelectorAll('pc-list-shell h2')].map((h) => text(h));
    expect(headings[0]).toBe('For you');

    // It replaces the trending row rather than joining it, so the same recipes are not shown twice.
    expect(headings).not.toContain('Popular this week');
    expect(headings.length).toBe(3);
    expect(text(el.querySelector('.row-lede'))).toContain('Save a few recipes');
  });

  it('replaces the row its answer names, not whichever row happens to be first', async () => {
    // The server decides the order, so the page does not assume trending leads it.
    outcome = {
      kind: 'ready',
      feed: feed({
        rows: [row('seasonal', 'In season this winter'), row('trending', 'Popular this week')],
      }),
    };
    session = { status: 'signed-in', displayName: 'Ada' };

    const el = await open({
      ok: true,
      value: feed({ rows: [row('for-you', 'For you', { fallbackOf: 'trending', lede: 'Save a few recipes.' })] }),
    });
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect([...el.querySelectorAll('pc-list-shell h2')].map((h) => text(h))).toEqual([
      'In season this winter',
      'For you',
    ]);
  });

  it('leaves the page be when the visitor’s row does not say what it is standing in for', async () => {
    outcome = { kind: 'ready', feed: feed() };
    session = { status: 'signed-in', displayName: 'Ada' };

    // A popularity list under the heading "For you" with nothing to explain it would mislead.
    const el = await open({
      ok: true,
      value: feed({ rows: [row('for-you', 'For you', { fallbackOf: 'trending', lede: null })] }),
    });
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect(text(el.querySelector('pc-list-shell h2'))).toBe('Popular this week');
  });

  it('leaves the page exactly as it was when the ask fails or answers something else', async () => {
    outcome = { kind: 'ready', feed: feed() };
    session = { status: 'signed-in', displayName: 'Ada' };

    const el = await open({ ok: false, problem: NO_ANSWER });
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect(api.feed).toHaveBeenCalledWith(true);
    expect(text(el.querySelector('pc-list-shell h2'))).toBe('Popular this week');
  });
});
