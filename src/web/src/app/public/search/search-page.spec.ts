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
  ...overrides,
});

const page = (overrides: Record<string, unknown> = {}): SearchPage => {
  const decoded = decodeSearchPage(wire(overrides));
  if (!decoded) throw new Error('The fixture no longer decodes.');
  return decoded;
};

const request: SearchRequest = { q: 'chicken', sort: 'relevance', include: [], exclude: [], cursor: null };

describe('decodeSearchPage', () => {
  it('decodes the answer as its contract writes it, a card picture in the recipe page shape', () => {
    const decoded = page();
    expect(decoded.results.length).toBe(2);
    expect(decoded.results[0].picture?.sources[1].renditions[0].url).toBe('/api/v1/media/renditions/hero-jpeg-400');
    expect(decoded.results[0].picture?.attribution).toBeNull();
    expect(decoded.results[1].totalMinutes).toBeNull();
  });

  it('refuses an answer it cannot trust, rather than drawing part of it', () => {
    expect(decodeSearchPage(wire({ sort: 'cheapest' }))).toBeNull();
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

    expect(asked).toEqual([{ q: 'chicken', sort: 'quickest', include: [], exclude: [], cursor: 'bzE6MjQ' }]);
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
});
