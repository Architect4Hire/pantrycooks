import { DOCUMENT } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { PLATFORM_ID, REQUEST_CONTEXT, RESPONSE_INIT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  Router,
  RouterStateSnapshot,
  UrlTree,
  convertToParamMap,
  provideRouter,
} from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER, Outcome } from '../../models/account.models';
import { SearchPage, decodeSearchPage } from '../../models/search.models';
import { CatalogApiService } from '../../services/catalog-api.service';
import { SearchApiService, SearchRequest } from '../../services/search-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { SearchOutcome, searchPageResolver } from './search-page.resolver';
import { SearchPageComponent } from './search-page.component';
import { activeWords, shownWords, totalWords } from './search-words';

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

/** A facet as the wire carries it (RP.1.16): every value it offers, each with its count. */
const facet = (
  name: string,
  label: string,
  multiple: boolean,
  values: readonly (readonly [string, string, number, boolean])[],
) => ({
  facet: name,
  label,
  multiple,
  values: values.map(([value, text, count, selected]) => ({ value, label: text, count, selected })),
});

/** The seven facets, as a first page carries them. */
const facets = (overrides: Record<string, unknown>[] = []) =>
  [
    facet('time', 'Total time', false, [
      ['15', 'Under 15 min', 4, false],
      ['30', 'Under 30 min', 12, false],
    ]),
    facet('diet', 'Diet', true, [
      ['vegetarian', 'Vegetarian', 9, false],
      ['vegan', 'Vegan', 0, false],
    ]),
    facet('without', 'Leave out allergens', true, [
      ['milk', 'Milk', 1204, false],
      ['peanuts', 'Peanuts', 3, false],
    ]),
    facet('cuisine', 'Cuisine', false, [
      ['italian', 'Italian', 7, false],
      ['indian', 'Indian', 2, false],
    ]),
    facet('course', 'Course', false, [['dessert', 'Dessert', 1, false]]),
    facet('equipment', 'Equipment', false, [['wok', 'Wok', 1, false]]),
    facet('difficulty', 'Difficulty', false, [['easy', 'Easy', 8, false]]),
  ].map((one, at) => ({ ...one, ...(overrides[at] ?? {}) }));

/** Search's answer as the wire carries it (`openapi-v1.json`). */
const wire = (overrides: Record<string, unknown> = {}) => ({
  query: 'chicken',
  sort: 'relevance',
  include: [],
  exclude: [],
  total: 3,
  totalIsEstimate: false,
  results: [result(1), result(2)],
  nextCursor: 'bzE6Mg',
  facets: facets(),
  ...overrides,
});

const page = (overrides: Record<string, unknown> = {}): SearchPage => {
  const decoded = decodeSearchPage(wire(overrides));
  if (!decoded) throw new Error('The fixture no longer decodes.');
  return decoded;
};

const request: SearchRequest = { q: 'chicken', sort: 'relevance', include: [], exclude: [], cursor: null, facets: {} };

describe('decodeSearchPage', () => {
  it('decodes the answer as its contract writes it, a card picture in the recipe page shape', () => {
    const decoded = page();
    expect(decoded.results.length).toBe(2);
    expect(decoded.results[0].picture?.sources[1].renditions[0].url).toBe('/api/v1/media/renditions/hero-jpeg-400');
    expect(decoded.results[0].picture?.attribution).toBeNull();
    expect(decoded.results[1].totalMinutes).toBeNull();
  });

  it('reads a card’s rating as the server worked it out, and none from a server that sends none (RP.3.7)', () => {
    const rated = decodeSearchPage(wire({ results: [result(1, { rating: 4.5, ratingCount: 12 })] }));
    expect(rated!.results[0].rating).toBe(4.5);
    expect(rated!.results[0].ratingCount).toBe(12);

    // A recipe nobody has rated: null, never 0, so the card draws no stars rather than five empty ones.
    expect(page().results[0].rating).toBeNull();
    expect(page().results[0].ratingCount).toBe(0);
  });

  it('refuses an answer it cannot trust, rather than drawing part of it', () => {
    expect(decodeSearchPage(wire({ sort: 'cheapest' }))).toBeNull();
    expect(decodeSearchPage(wire({ results: [result(1, { rating: 9 })] }))).toBeNull();
    expect(decodeSearchPage(wire({ results: [result(1, { ratingCount: -1 })] }))).toBeNull();
    expect(decodeSearchPage(wire({ results: [result(1, { difficulty: 'extreme' })] }))).toBeNull();
    expect(decodeSearchPage(wire({ results: [result(1, { picture: { assetId: 'x' } })] }))).toBeNull();
    expect(decodeSearchPage(wire({ total: '3' }))).toBeNull();
    expect(decodeSearchPage(wire({ include: ['chicken', 3] }))).toBeNull();
    expect(decodeSearchPage(wire({ exclude: 'mushrooms' }))).toBeNull();
  });

  it('reads the ingredients as the server read them, and none from a server that sends none (RP.1.15)', () => {
    const decoded = page({ include: ['chicken'], exclude: ['mushrooms'] });
    expect(decoded.include).toEqual(['chicken']);
    expect(decoded.exclude).toEqual(['mushrooms']);

    const older = wire();
    delete (older as Record<string, unknown>)['include'];
    delete (older as Record<string, unknown>)['exclude'];
    expect(decodeSearchPage(older)?.include).toEqual([]);
  });
});

describe('search words', () => {
  it('says the server’s count, and "about" when it is an estimate', () => {
    expect(totalWords(page())).toBe('3 recipes');
    expect(totalWords(page({ total: 1 }))).toBe('1 recipe');
    expect(totalWords(page({ total: 0, results: [], nextCursor: null }))).toBe('No recipes');
    expect(totalWords(page({ total: 25000, totalIsEstimate: true }))).toBe('About 25,000 recipes');
    expect(shownWords(24, page({ total: 25000, totalIsEstimate: true }))).toBe('Showing 24 of about 25,000');
  });

  it('says how many ingredients are on, or nothing', () => {
    expect(activeWords(0)).toBe('');
    expect(activeWords(2)).toBe('2 on');
  });
});

describe('SearchApiService', () => {
  function setUp(platform: 'browser' | 'server', origin: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: PLATFORM_ID, useValue: platform },
        { provide: REQUEST_CONTEXT, useValue: { cspNonce: 'n', searchApiOrigin: origin } },
      ],
    });
    return { api: TestBed.inject(SearchApiService), http: TestBed.inject(HttpTestingController) };
  }

  it('searches through the gateway in the browser, sending only what differs from the defaults', async () => {
    const { api, http } = setUp('browser', null);
    const answer = api.search({
      q: 'chicken & rice',
      sort: 'newest',
      include: ['chicken', 'rice'],
      exclude: ['mushrooms'],
      cursor: 'bzE6MjQ',
      facets: { diet: ['vegan'], without: ['milk', 'wheat'], cuisine: ['italian'] },
    });

    const sent = http.expectOne((candidate) => candidate.url === '/api/v1/search/recipes');
    expect(sent.request.params.get('q')).toBe('chicken & rice');
    expect(sent.request.params.get('sort')).toBe('newest');
    expect(sent.request.params.get('cursor')).toBe('bzE6MjQ');
    expect(sent.request.params.getAll('include')).toEqual(['chicken', 'rice']);
    expect(sent.request.params.getAll('exclude')).toEqual(['mushrooms']);
    expect(sent.request.headers.has('Authorization')).toBeFalse();
    sent.flush(wire());
    expect((await answer).ok).toBeTrue();
    http.verify();
  });

  it('reads Search directly on the server with no token, and calls nowhere without an origin', async () => {
    const direct = setUp('server', 'http://search-api:5351');
    const answer = direct.api.search(request);
    const sent = direct.http.expectOne('http://search-api:5351/api/v1/search/recipes?q=chicken');
    expect(sent.request.headers.has('Authorization')).toBeFalse();
    sent.flush(wire());
    expect((await answer).ok).toBeTrue();

    TestBed.resetTestingModule();
    const none = setUp('server', null);
    expect(await none.api.search(request)).toEqual({ ok: false, problem: NO_ANSWER });
    none.http.verify();
  });
});

describe('searchPageResolver', () => {
  let answer: Outcome<SearchPage>;
  let response: ResponseInit;
  let asked: SearchRequest[];

  function resolve(query: Record<string, string | string[]>) {
    asked = [];
    response = { status: 200, headers: new Headers() };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: PLATFORM_ID, useValue: 'server' },
        { provide: RESPONSE_INIT, useValue: response },
        {
          provide: SearchApiService,
          useValue: {
            search: (sent: SearchRequest) => {
              asked.push(sent);
              return Promise.resolve(answer);
            },
          },
        },
      ],
    });
    return TestBed.runInInjectionContext(() =>
      searchPageResolver(
        { queryParamMap: convertToParamMap(query) } as unknown as ActivatedRouteSnapshot,
        {} as RouterStateSnapshot,
      ),
    ) as Promise<SearchOutcome>;
  }

  it('reads the words, the order and the cursor from the address, and answers 200', async () => {
    answer = { ok: true, value: page() };
    const outcome = await resolve({ q: '  chicken  ', sort: 'quickest', cursor: 'bzE6MjQ' });

    expect(asked).toEqual([
      { q: 'chicken', sort: 'quickest', include: [], exclude: [], cursor: 'bzE6MjQ', facets: {} },
    ]);
    expect(outcome.kind).toBe('ready');
    expect(response.status).toBe(200);
  });

  it('reads every ingredient in and out, and one the filters form added with JavaScript off', async () => {
    answer = { ok: true, value: page() };
    await resolve({ include: ['chicken', ' ', 'rice '], exclude: 'mushrooms', ingredient: ' peas ', add: 'exclude' });
    expect(asked[0].include).toEqual(['chicken', 'rice']);
    expect(asked[0].exclude).toEqual(['mushrooms', 'peas']);

    TestBed.resetTestingModule();
    await resolve({ ingredient: 'chicken', add: 'include', include: 'chicken' });
    expect(asked[0].include).toEqual(['chicken']);

    // One already left out moves, as it does with script, rather than ask Search for it both ways.
    TestBed.resetTestingModule();
    await resolve({ ingredient: 'Mushrooms', add: 'include', include: 'chicken', exclude: ['mushrooms', 'peas'] });
    expect(asked[0].include).toEqual(['chicken', 'Mushrooms']);
    expect(asked[0].exclude).toEqual(['peas']);

    TestBed.resetTestingModule();
    await resolve({ ingredient: 'chicken', add: 'sideways' });
    expect(asked[0].include).toEqual([]);
    expect(asked[0].exclude).toEqual([]);
  });

  it('reads an order it does not offer as best match', async () => {
    answer = { ok: true, value: page() };
    await resolve({ q: 'chicken', sort: 'cheapest' });
    expect(asked[0].sort).toBe('relevance');
  });

  it('answers a refused search with 400 and a Search that did not answer with 503 and Retry-After', async () => {
    answer = { ok: false, problem: { ...NO_ANSWER, status: 400 } };
    expect((await resolve({ cursor: 'forged' })).kind).toBe('invalid');
    expect(response.status).toBe(400);

    TestBed.resetTestingModule();
    answer = { ok: false, problem: NO_ANSWER };
    expect((await resolve({ q: 'chicken' })).kind).toBe('unavailable');
    expect(response.status).toBe(503);
    expect((response.headers as Headers).get('Retry-After')).toBe('120');
  });
});

describe('SearchPageComponent', () => {
  /** Nobody is signed in, so the cards draw no save toggle: that is RP.1.19's, with its own specs. */
  const signedOut: SessionState = { status: 'signed-out' };

  let outcome: SearchOutcome;
  let harness: RouterTestingHarness;
  let api: jasmine.SpyObj<SearchApiService>;

  let catalog: jasmine.SpyObj<CatalogApiService>;

  async function open(at = '/search?q=chicken'): Promise<HTMLElement> {
    api = jasmine.createSpyObj<SearchApiService>('SearchApiService', ['search']);
    catalog = jasmine.createSpyObj<CatalogApiService>('CatalogApiService', ['suggest']);
    catalog.suggest.and.resolveTo({ ok: true, value: { query: '', items: [] } });
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          {
            path: 'search',
            component: SearchPageComponent,
            resolve: { search: () => outcome },
            runGuardsAndResolvers: 'paramsOrQueryParamsChange',
          },
          { path: 'recipes/:slug', children: [] },
        ]),
        { provide: SearchApiService, useValue: api },
        { provide: CatalogApiService, useValue: catalog },

        // Signed out, and the check already made: the cards' save toggles are RP.1.19's, with their own specs.
        { provide: SessionService, useValue: { session: () => signedOut, ensureChecked: () => Promise.resolve() } },
      ],
    });
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(at);
    harness.fixture.detectChanges();
    return harness.routeNativeElement!;
  }

  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

  afterEach(() => harness?.fixture.destroy());

  it('draws one card a result, linking each to its recipe, with the server’s count and a noindex head', async () => {
    outcome = { kind: 'ready', request, page: page() };
    const el = await open();

    expect(text(el.querySelector('h1'))).toBe('Recipes for “chicken”');
    const cards = el.querySelectorAll('ul[pcCardGrid] > li pc-recipe-card');
    expect(cards.length).toBe(2);
    expect(el.querySelector('a[pcRecipeCardTitle]')?.getAttribute('href')).toBe('/recipes/chicken-1');
    expect(text(cards[0])).toContain('45 min');
    expect(text(cards[0])).toContain('Easy');
    expect([text(cards[0].querySelector('dt')), text(cards[0].querySelector('dd'))]).toEqual([
      'From',
      'PantryCooks editors',
    ]);
    expect(text(cards[0])).toContain('Tested');
    expect(cards[0].querySelector('img')?.getAttribute('alt')).toBe('A tray of chicken and peppers');
    // Nobody has rated these, so no card draws stars (RP.3.7).
    expect(cards[0].querySelector('pc-rating')).toBeNull();
    expect(text(el.querySelector('pc-list-shell h2'))).toBe('3 recipes');
    expect(text(el.querySelector('.shown'))).toBe('Showing 2 of 3');

    const doc = TestBed.inject(DOCUMENT);
    expect(doc.querySelector('meta[name="robots"]')?.getAttribute('content')).toContain('noindex');
  });

  it('keeps the search in force as a token whose removal searches for everything', async () => {
    outcome = { kind: 'ready', request, page: page() };
    const el = await open();

    const router = TestBed.inject(Router);
    const navigate = spyOn(router, 'navigateByUrl').and.resolveTo(true);

    const token = el.querySelector('pc-token-chip button') as HTMLButtonElement;
    expect(token.getAttribute('aria-label')).toBe('Remove search: chicken');
    token.click();

    expect(router.serializeUrl(navigate.calls.mostRecent().args[0] as UrlTree)).toBe('/search');
  });

  it('works with JavaScript off: a GET form and a link to the next page', async () => {
    outcome = { kind: 'ready', request, page: page() };
    const el = await open();

    const form = el.querySelector('form[role="search"]')!;
    expect(form.getAttribute('action')).toBe('/search');
    expect(form.getAttribute('method')).toBe('get');
    expect(form.querySelector('input[type="search"]')?.getAttribute('name')).toBe('q');
    expect(form.querySelector('select')?.getAttribute('name')).toBe('sort');
    expect(el.querySelector('a[pcButton]')?.getAttribute('href')).toBe('/search?q=chicken&cursor=bzE6Mg');
  });

  it('draws a rated recipe’s stars and count, and offers Top rated as an order (RP.3.7)', async () => {
    outcome = {
      kind: 'ready',
      request,
      page: { ...page(), results: [{ ...page().results[0], rating: 4.5, ratingCount: 1240 }] },
    };

    const el = await open();
    const card = el.querySelector('ul[pcCardGrid] > li pc-recipe-card')!;

    // The stars are the library's part, and the figures are the server's, formatted and not worked out.
    expect(card.querySelector('pc-rating')).not.toBeNull();
    expect(text(card)).toContain('4.5');
    expect(text(card)).toContain('(1,240)');

    const orders = Array.from(el.querySelectorAll('form[role="search"] select option')).map((option) => text(option));
    expect(orders).toContain('Top rated');
  });

  it('appends the next page on "Load more" and moves focus to its first card', async () => {
    outcome = { kind: 'ready', request, page: page() };
    const el = await open();
    api.search.and.resolveTo({
      ok: true,
      value: page({ results: [result(3)], nextCursor: null }),
    });

    (el.querySelector('a[pcButton]') as HTMLAnchorElement).click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();
    await harness.fixture.whenStable();

    expect(api.search).toHaveBeenCalledWith({
      q: 'chicken',
      sort: 'relevance',
      include: [],
      exclude: [],
      cursor: 'bzE6Mg',
      facets: {},
    });
    expect(el.querySelectorAll('ul[pcCardGrid] > li').length).toBe(3);
    expect(TestBed.inject(DOCUMENT).activeElement?.textContent?.trim()).toBe('Chicken 3');
    expect(el.querySelector('a[pcButton]')).toBeNull();
    expect(text(el.querySelector('.shown'))).toBe('Showing 3 of 3');
  });

  it('keeps every card and says so when the next page fails', async () => {
    outcome = { kind: 'ready', request, page: page() };
    const el = await open();
    api.search.and.resolveTo({ ok: false, problem: NO_ANSWER });

    (el.querySelector('a[pcButton]') as HTMLAnchorElement).click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect(el.querySelectorAll('ul[pcCardGrid] > li').length).toBe(2);
    expect(text(el.querySelector('pc-notice'))).toContain('couldn’t be loaded');
  });

  it('says plainly when nothing matches, and when Search did not answer', async () => {
    outcome = { kind: 'ready', request, page: page({ total: 0, results: [], nextCursor: null }) };
    let el = await open();
    expect(text(el.querySelector('pc-empty-state'))).toContain('No recipes match that search');
    harness.fixture.destroy();

    TestBed.resetTestingModule();
    outcome = { kind: 'unavailable', request };
    el = await open();
    expect(text(el.querySelector('[role="alert"]'))).toContain('Search isn’t answering just now');
    expect(el.querySelector('ul[pcCardGrid] > li')).toBeNull();
  });

  it('drops a "Load more" answer that arrives after a new search', async () => {
    outcome = { kind: 'ready', request, page: page() };
    const el = await open();
    let answer!: (value: Outcome<SearchPage>) => void;
    api.search.and.returnValue(new Promise((resolve) => (answer = resolve)));

    (el.querySelector('a[pcButton]') as HTMLAnchorElement).click();
    outcome = {
      kind: 'ready',
      request: { ...request, q: 'rice' },
      page: page({ query: 'rice', results: [result(9)] }),
    };
    await harness.navigateByUrl('/search?q=rice');
    answer({ ok: true, value: page({ results: [result(3)], nextCursor: null }) });
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect([...el.querySelectorAll('a[pcRecipeCardTitle]')].map((a) => a.textContent?.trim())).toEqual(['Chicken 9']);
  });

  it('leaves a modified click on "Load more" to the browser, which opens the next page itself', async () => {
    outcome = { kind: 'ready', request, page: page() };
    const el = await open();

    const link = el.querySelector('a[pcButton]') as HTMLAnchorElement;
    const click = new MouseEvent('click', { bubbles: true, cancelable: true, ctrlKey: true });
    link.addEventListener('click', (event) => event.preventDefault()); // keep the test page where it is
    link.dispatchEvent(click);

    expect(api.search).not.toHaveBeenCalled();
  });

  it('says there are no recipes yet, not that the search found none, when nothing was searched for', async () => {
    outcome = {
      kind: 'ready',
      request: { ...request, q: '' },
      page: page({ query: '', total: 0, results: [], nextCursor: null }),
    };
    const el = await open('/search');
    expect(text(el.querySelector('pc-empty-state'))).toContain('No recipes yet');
  });

  it('offers to try again when Search did not answer', async () => {
    outcome = { kind: 'unavailable', request };
    const el = await open();
    expect(el.querySelector('a[pcButton]')?.getAttribute('href')).toBe('/search?q=chicken');
  });

  it('calls a search with no words every recipe, with no token', async () => {
    outcome = { kind: 'ready', request: { ...request, q: '' }, page: page({ query: '' }) };
    const el = await open('/search');
    expect(text(el.querySelector('h1'))).toBe('All recipes');
    expect(el.querySelector('pc-token-chip')).toBeNull();
  });

  describe('ingredients (RP.1.15)', () => {
    const withIngredients: SearchRequest = { ...request, include: ['chicken'], exclude: ['mushrooms'] };

    it('draws each ingredient in force as a token in the filters panel, said as included or left out', async () => {
      outcome = {
        kind: 'ready',
        request: withIngredients,
        page: page({ include: ['chicken'], exclude: ['mushrooms'] }),
      };
      const el = await open('/search?q=chicken&include=chicken&exclude=mushrooms');

      const panel = el.querySelector('pc-filter-panel')!;
      expect(text(panel.querySelector('legend'))).toBe('Ingredients');
      const tokens = [...panel.querySelectorAll('pc-token-chip')];
      expect(tokens.map((token) => token.getAttribute('data-kind'))).toEqual(['include', 'exclude']);
      expect(tokens.map((token) => text(token.querySelector('.text')))).toEqual([
        'Including + chicken',
        'Excluding − mushrooms',
      ]);
      expect(tokens.map((token) => token.querySelector('button')?.getAttribute('aria-label'))).toEqual([
        'Stop including chicken',
        'Stop leaving out mushrooms',
      ]);
      expect(text(panel.querySelector('.summary-active'))).toBe(', 2 on');
    });

    it('takes one ingredient off and keeps the rest of the search', async () => {
      outcome = { kind: 'ready', request: withIngredients, page: page() };
      const el = await open('/search?q=chicken&include=chicken&exclude=mushrooms');
      const router = TestBed.inject(Router);
      const navigate = spyOn(router, 'navigateByUrl').and.resolveTo(true);

      (el.querySelector('pc-filter-panel pc-token-chip button') as HTMLButtonElement).click();

      expect(router.serializeUrl(navigate.calls.mostRecent().args[0] as UrlTree)).toBe(
        '/search?q=chicken&exclude=mushrooms',
      );
    });

    it('includes or leaves out what is in the field by the button pressed, moving one already on the other side', async () => {
      outcome = { kind: 'ready', request: withIngredients, page: page() };
      const el = await open('/search?q=chicken&include=chicken&exclude=mushrooms');
      const router = TestBed.inject(Router);
      const navigate = spyOn(router, 'navigateByUrl').and.resolveTo(true);
      const field = el.querySelector('#search-ingredient') as HTMLInputElement;
      const press = (side: 'include' | 'exclude') =>
        (el.querySelector(`pc-filter-panel button[name="add"][value="${side}"]`) as HTMLButtonElement).click();

      field.value = ' Peas ';
      field.dispatchEvent(new Event('input'));
      harness.fixture.detectChanges();
      press('exclude');
      expect(router.serializeUrl(navigate.calls.mostRecent().args[0] as UrlTree)).toBe(
        '/search?q=chicken&include=chicken&exclude=mushrooms&exclude=Peas',
      );
      harness.fixture.detectChanges();
      expect(field.value).toBe('');

      field.value = 'Mushrooms';
      field.dispatchEvent(new Event('input'));
      harness.fixture.detectChanges();
      press('include');
      expect(router.serializeUrl(navigate.calls.mostRecent().args[0] as UrlTree)).toBe(
        '/search?q=chicken&include=chicken&include=Mushrooms',
      );

      navigate.calls.reset();
      press('include');
      expect(navigate).not.toHaveBeenCalled();
    });

    it('works with JavaScript off: each form carries the rest of the search, and the field and buttons are named', async () => {
      outcome = { kind: 'ready', request: { ...withIngredients, sort: 'newest' }, page: page() };
      const el = await open('/search?q=chicken&sort=newest&include=chicken&exclude=mushrooms');
      const hidden = (form: Element) =>
        [...form.querySelectorAll('input[type="hidden"]')].map((input) => [
          input.getAttribute('name'),
          (input as HTMLInputElement).value,
        ]);

      expect(hidden(el.querySelector('form[role="search"]')!)).toEqual([
        ['include', 'chicken'],
        ['exclude', 'mushrooms'],
      ]);
      const filters = el.querySelector('pc-filter-panel form')!;
      expect(filters.getAttribute('action')).toBe('/search');
      expect(filters.getAttribute('method')).toBe('get');
      expect(hidden(filters)).toEqual([
        ['q', 'chicken'],
        ['sort', 'newest'],
        ['include', 'chicken'],
        ['exclude', 'mushrooms'],
      ]);
      expect(filters.querySelector('#search-ingredient')?.getAttribute('name')).toBe('ingredient');
      expect(el.querySelector('a[pcFilterPanelActions]')?.getAttribute('href')).toBe('/search?q=chicken&sort=newest');
    });

    it('takes no more than the server reads, and says why', async () => {
      const ten = Array.from({ length: 10 }, (_, index) => `item ${index}`);
      outcome = { kind: 'ready', request: { ...request, include: ten }, page: page() };
      const el = await open('/search?q=chicken');

      expect((el.querySelector('pc-filter-panel button[value="include"]') as HTMLButtonElement).disabled).toBeTrue();
      expect(text(el.querySelector('pc-filter-panel pc-field'))).toContain('up to 10 ingredients');
    });

    it('offers no Clear all and no tokens when no ingredient is on', async () => {
      outcome = { kind: 'ready', request, page: page() };
      const el = await open();
      expect(el.querySelector('[pcFilterPanelActions]')).toBeNull();
      expect(el.querySelector('pc-filter-panel pc-token-chip')).toBeNull();
      expect(text(el.querySelector('pc-filter-panel .summary-active'))).toBe('');
    });
  });

  describe('facets (RP.1.16)', () => {
    it('draws a group a facet, in the server’s order and words, every value with its count', async () => {
      outcome = { kind: 'ready', request, page: page() };
      const el = await open();

      const groups = [...el.querySelectorAll('pc-filter-panel pc-filter-group')];
      expect(groups.map((group) => text(group.querySelector('legend')))).toEqual([
        'Ingredients',
        'Total time',
        'Diet',
        'Leave out allergens',
        'Cuisine',
        'Course',
        'Equipment',
        'Difficulty',
      ]);

      // A facet whose values stack is a set of boxes; one that answers a question is a select.
      const diet = groups[2];
      // The digits for the eye and the words for a screen reader, which is why each reads twice here.
      expect([...diet.querySelectorAll('pc-checkbox')].map((box) => text(box))).toEqual([
        'Vegetarian9 9 recipes',
        'Vegan0 0 recipes',
      ]);

      // 0 is an answer, not a gap: the value is still offered and its figure shown.
      expect(diet.querySelectorAll('pc-checkbox input[name="diet"][value="vegan"]').length).toBe(1);

      // The server's figure, grouped for reading, and never worked out here.
      expect(text(groups[3].querySelector('pc-checkbox'))).toBe('Milk1,204 1,204 recipes');

      const cuisine = groups[4];
      expect([...cuisine.querySelectorAll('option')].map((option) => text(option))).toEqual([
        'Any cuisine',
        'Italian (7)',
        'Indian (2)',
      ]);
      expect(cuisine.querySelector('select')?.getAttribute('name')).toBe('cuisine');
    });

    it('says what a facet in force is, shows it as a removable token and marks its control on', async () => {
      const narrowed = facets([{}, {}, { values: [{ value: 'milk', label: 'Milk', count: 1204, selected: true }] }]);
      outcome = {
        kind: 'ready',
        request: { ...request, facets: { without: ['milk'] } },
        page: page({ facets: narrowed }),
      };
      const el = await open('/search?q=chicken&without=milk');

      expect((el.querySelector('pc-checkbox input[name="without"]') as HTMLInputElement).checked).toBeTrue();
      const tokens = [...el.querySelectorAll('.active pc-token-chip')];
      expect(text(tokens[1])).toContain('Leave out allergens: Milk');
      expect(tokens[1].querySelector('button')?.getAttribute('aria-label')).toBe(
        'Remove filter: Leave out allergens: Milk',
      );
      expect(text(el.querySelector('pc-filter-panel .summary-active'))).toContain('1 on');
    });

    it('narrows the search when a box is ticked, and keeps the rest of the search', async () => {
      outcome = { kind: 'ready', request: { ...request, include: ['rice'] }, page: page() };
      const el = await open('/search?q=chicken&include=rice');
      const router = TestBed.inject(Router);
      const went: string[] = [];
      spyOn(router, 'navigateByUrl').and.callFake((url: string | UrlTree) => {
        went.push(router.serializeUrl(url as UrlTree));
        return Promise.resolve(true);
      });

      const box = el.querySelector('pc-checkbox input[name="diet"][value="vegan"]') as HTMLInputElement;
      box.click();
      harness.fixture.detectChanges();

      expect(went.length).toBe(1);
      expect(went[0]).toContain('diet=vegan');
      expect(went[0]).toContain('q=chicken');
      expect(went[0]).toContain('include=rice');
    });

    it('a select keeps one value, and its Any option clears it', async () => {
      const narrowed = facets([
        {},
        {},
        {},
        {
          values: [
            { value: 'italian', label: 'Italian', count: 7, selected: true },
            { value: 'indian', label: 'Indian', count: 2, selected: false },
          ],
        },
      ]);
      outcome = {
        kind: 'ready',
        request: { ...request, facets: { cuisine: ['italian'] } },
        page: page({ facets: narrowed }),
      };
      const el = await open('/search?q=chicken&cuisine=italian');
      const router = TestBed.inject(Router);
      const went: string[] = [];
      spyOn(router, 'navigateByUrl').and.callFake((url: string | UrlTree) => {
        went.push(router.serializeUrl(url as UrlTree));
        return Promise.resolve(true);
      });

      const select = el.querySelectorAll('pc-filter-group select')[1] as HTMLSelectElement;
      select.value = 'indian';
      select.dispatchEvent(new Event('change'));
      expect(went[0]).toContain('cuisine=indian');
      expect(went[0]).not.toContain('italian');

      select.value = '';
      select.dispatchEvent(new Event('change'));
      expect(went[1]).not.toContain('cuisine');
    });

    it('is a plain GET with JavaScript off, carrying the rest of the search as hidden fields', async () => {
      outcome = {
        kind: 'ready',
        request: { ...request, sort: 'newest', include: ['rice'], exclude: ['peas'] },
        page: page(),
      };
      const el = await open('/search?q=chicken&sort=newest&include=rice&exclude=peas');

      // One form for the whole panel: its action is the page, its method GET, and every control carries its own name.
      const panel = el.querySelector('pc-filter-panel form[action="/search"]')!;
      expect(panel.getAttribute('method')).toBe('get');
      const hidden = [...panel.querySelectorAll('input[type="hidden"]')].map((input) => [
        input.getAttribute('name'),
        input.getAttribute('value'),
      ]);
      expect(hidden).toEqual([
        ['q', 'chicken'],
        ['sort', 'newest'],
        ['include', 'rice'],
        ['exclude', 'peas'],
      ]);

      // Enter in the ingredient field presses the form's first submit button, which must still be Include.
      const buttons = [...panel.querySelectorAll('button[type="submit"]')].map((button) => text(button));
      expect(buttons).toEqual(['Include', 'Leave out', 'Apply filters']);
    });

    it('the toolbar’s own form carries the facets in force, so a new search keeps them', async () => {
      outcome = { kind: 'ready', request: { ...request, facets: { diet: ['vegan'] } }, page: page() };
      const el = await open('/search?q=chicken&diet=vegan');

      const toolbar = el.querySelector('form[role="search"]')!;
      expect(
        [...toolbar.querySelectorAll('input[type="hidden"]')].map((input) => [
          input.getAttribute('name'),
          input.getAttribute('value'),
        ]),
      ).toEqual([['diet', 'vegan']]);
    });

    it('Clear all takes every filter off, the facets with the ingredients', async () => {
      outcome = {
        kind: 'ready',
        request: { ...request, include: ['rice'], facets: { diet: ['vegan'], cuisine: ['italian'] } },
        page: page(),
      };
      const el = await open('/search?q=chicken&include=rice&diet=vegan&cuisine=italian');

      expect(text(el.querySelector('pc-filter-panel .summary-active'))).toContain('3 on');
      const clear = el.querySelector('[pcFilterPanelActions]') as HTMLAnchorElement;
      expect(clear.getAttribute('href')).toBe('/search?q=chicken');
    });

    it('says what leaving out an allergen really does, and claims nothing', async () => {
      outcome = { kind: 'ready', request, page: page() };
      const el = await open();

      const group = [...el.querySelectorAll('pc-filter-group')].find(
        (candidate) => text(candidate.querySelector('legend')) === 'Leave out allergens',
      )!;
      const said = text(group.querySelector('.note'));

      // Not confirmed is left out too (the prompt's restriction, RP.1.9's rule), and nothing here reads as a promise.
      expect(said).toContain('not confirmed');
      expect(said).toContain('not a guarantee');
      expect(said).toContain('cross-contact is not assessed');
      expect(said).not.toContain('free of');
      expect(said).not.toContain('safe');
    });

    it('presses Include from the one panel form, so a submit is read by the button pressed', async () => {
      outcome = { kind: 'ready', request, page: page() };
      const el = await open();
      const router = TestBed.inject(Router);
      const went: string[] = [];
      spyOn(router, 'navigateByUrl').and.callFake((url: string | UrlTree) => {
        went.push(router.serializeUrl(url as UrlTree));
        return Promise.resolve(true);
      });

      const field = el.querySelector('pc-combobox input') as HTMLInputElement;
      field.value = 'rice';
      field.dispatchEvent(new Event('input'));
      harness.fixture.detectChanges();

      const include = [...el.querySelectorAll('pc-filter-panel button[type="submit"]')].find(
        (button) => text(button) === 'Include',
      ) as HTMLButtonElement;
      include.click();

      expect(went.length).toBe(1);
      expect(went[0]).toContain('include=rice');
    });

    it('puts focus back on the control the cook used, so the narrowed page does not lose them', async () => {
      outcome = { kind: 'ready', request, page: page() };
      const el = await open();

      outcome = {
        kind: 'ready',
        request: { ...request, facets: { diet: ['vegan'] } },
        page: page({
          facets: facets([{}, { values: [{ value: 'vegan', label: 'Vegan', count: 3, selected: true }] }]),
        }),
      };

      const box = el.querySelector('pc-checkbox input[name="diet"][value="vegan"]') as HTMLInputElement;
      box.click();
      await harness.fixture.whenStable();
      harness.fixture.detectChanges();
      await harness.fixture.whenStable();
      harness.fixture.detectChanges();

      const focused = TestBed.inject(DOCUMENT).activeElement as HTMLInputElement | null;
      expect(focused?.getAttribute('name')).toBe('diet');
      expect(focused?.getAttribute('value')).toBe('vegan');
    });

    it('carries no facets on a later page, because the panel is already drawn', async () => {
      outcome = { kind: 'ready', request: { ...request, cursor: 'bzE6Mg' }, page: page({ facets: [] }) };
      const el = await open('/search?q=chicken&cursor=bzE6Mg');

      expect(el.querySelectorAll('pc-filter-panel pc-filter-group').length).toBe(1);
      expect(el.querySelector('pc-filter-panel button[name="add"]')).not.toBeNull();
      expect([...el.querySelectorAll('pc-filter-panel button[type="submit"]')].map((b) => text(b))).not.toContain(
        'Apply filters',
      );
    });
  });
});
