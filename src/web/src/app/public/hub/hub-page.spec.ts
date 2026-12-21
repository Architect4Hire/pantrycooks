import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { PLATFORM_ID, REQUEST_CONTEXT, RESPONSE_INIT, runInInjectionContext, EnvironmentInjector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RedirectCommand, Router, RouterStateSnapshot, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER, Outcome } from '../../models/account.models';
import { RecipeHub, decodeHubDirectory, decodeRecipeHub, hubPath } from '../../models/hub.models';
import { HubApiService } from '../../services/hub-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { HubPageComponent } from './hub-page.component';
import { HubOutcome, hubPageResolver } from './hub-page.resolver';
import { aboutWords, factRows, gridWords, hubLinkWords, narrowWords, seeAllWords } from './hub-words';

const result = (n: number) => ({
  id: `0193a6c0-0000-7000-8000-${String(n).padStart(12, '0')}`,
  slug: `pasta-${n}`,
  title: `Pasta ${n}`,
  summary: null,
  byline: 'PantryCooks editors',
  tested: n === 1,
  totalMinutes: 25,
  difficulty: 'easy',
  picture: null,
});

const sibling = (key: string, name: string, recipeCount: number) => ({
  kind: 'cuisines',
  key,
  name,
  heading: `${name} recipes`,
  recipeCount,
  lastModified: '2026-12-10T08:00:00+00:00',
});

const wire = (overrides: Record<string, unknown> = {}) => ({
  kind: 'cuisines',
  key: 'italian',
  name: 'Italian',
  heading: 'Italian recipes',
  lede: 'Pasta, risotto, slow ragus, and the few good ingredients they depend on.',
  paragraphs: ['Italian cooking is regional and stubborn about it.'],
  facts: { recipes: 142, tested: 23, quick: 38, quickMinutes: 30 },
  searchQuery: 'cuisine=italian',
  indexable: true,
  recipes: [result(1), result(2)],
  moreInSearch: 140,
  siblings: [sibling('indian', 'Indian', 9), sibling('greek', 'Greek', 4)],
  ...overrides,
});

const hub = (overrides: Record<string, unknown> = {}): RecipeHub => {
  const decoded = decodeRecipeHub(wire(overrides));
  if (!decoded) throw new Error('The fixture no longer decodes.');
  return decoded;
};

describe('decodeRecipeHub', () => {
  it('decodes a hub as the contract writes it, its cards in the search answer’s shape', () => {
    const decoded = hub();
    expect(decoded.heading).toBe('Italian recipes');
    expect(decoded.facts.quickMinutes).toBe(30);
    expect(decoded.recipes[0].slug).toBe('pasta-1');
    expect(decoded.siblings[0].recipeCount).toBe(9);
    expect(decoded.moreInSearch).toBe(140);
    expect(decoded.indexable).toBeTrue();

    // Absent from an answer older than RP.4.5: the hub that was asked for.
    expect(decoded.redirectedFromKey).toBeNull();
  });

  it('refuses an answer it cannot trust, rather than drawing part of it', () => {
    expect(decodeRecipeHub(wire({ facts: { recipes: 1, tested: 0, quick: 0 } }))).toBeNull();
    expect(decodeRecipeHub(wire({ paragraphs: 'Italian cooking is regional.' }))).toBeNull();
    expect(decodeRecipeHub(wire({ indexable: 'yes' }))).toBeNull();
    expect(decodeRecipeHub(wire({ moreInSearch: -1 }))).toBeNull();
    expect(decodeRecipeHub(wire({ redirectedFromKey: 7 }))).toBeNull();
    expect(decodeRecipeHub(wire({ facts: { recipes: 1, tested: 0, quick: 0, quickMinutes: 0 } }))).toBeNull();
    expect(decodeRecipeHub(wire({ siblings: [{ ...sibling('greek', 'Greek', 4), recipeCount: -1 }] }))).toBeNull();
    expect(decodeRecipeHub(wire({ recipes: [{ ...result(1), tested: 'yes' }] }))).toBeNull();
  });

  it('reads a kind it has not been taught, so a fourth kind needs no new browser', () => {
    const decoded = decodeRecipeHub(wire({ kind: 'techniques', key: 'braising' }));
    expect(decoded?.kind).toBe('techniques');
    expect(hubPath('techniques', 'braising')).toBe('/techniques/braising');
  });
});

describe('decodeHubDirectory', () => {
  const groups = (overrides: Record<string, unknown> = {}) => ({
    computedAt: '2026-12-12T09:00:00+00:00',
    groups: [
      {
        kind: 'cuisines',
        heading: 'By cuisine',
        lede: 'Where a dish comes from.',
        hubs: [sibling('italian', 'Italian', 142)],
      },
      { kind: 'ingredients', heading: 'By main ingredient', lede: 'What a dish is mostly made of.', hubs: [] },
      { kind: 'occasions', heading: 'By occasion', lede: 'A reason to cook.', hubs: [] },
    ],
    ...overrides,
  });

  it('decodes the groups in the server’s order, each hub with its own count', () => {
    const decoded = decodeHubDirectory(groups());
    expect(decoded?.groups.map((g) => g.kind)).toEqual(['cuisines', 'ingredients', 'occasions']);
    expect(decoded?.groups[0].hubs[0].recipeCount).toBe(142);
    expect(decoded?.groups[1].hubs).toEqual([]);
  });

  it('refuses an answer it cannot trust', () => {
    expect(decodeHubDirectory(groups({ groups: 'cuisines' }))).toBeNull();
    expect(decodeHubDirectory(groups({ computedAt: 9 }))).toBeNull();
  });
});

describe('hub words', () => {
  it('writes its own words around the server’s heading and never recases it', () => {
    expect(aboutWords('Italian recipes')).toBe('About Italian recipes');
    expect(gridWords('Italian', 142)).toBe('142 Italian recipes');
    expect(gridWords('Italian', 1)).toBe('1 Italian recipe');
    expect(gridWords('Italian', 0)).toBe('No Italian recipes yet');
    expect(seeAllWords(1420, 'Italian')).toBe('See all 1,420 Italian recipes');
    expect(narrowWords('Italian')).toBe('Narrow Italian recipes in search');
  });

  it('reads a count with the noun it counts, so no link is a bare number', () => {
    expect(hubLinkWords('Indian', 9)).toBe('Indian · 9 recipes');
    expect(hubLinkWords('Indian', 1)).toBe('Indian · 1 recipe');
    expect(hubLinkWords('Indian', 0)).toBe('Indian · 0 recipes');
  });

  it('shows every figure the server counted, a 0 included, each with what it counts', () => {
    expect(factRows({ recipes: 142, tested: 0, quick: 38, quickMinutes: 30 })).toEqual([
      { label: 'Recipes', value: '142' },
      { label: 'Tested in our kitchen', value: '0' },
      { label: 'Under 30 min', value: '38' },
    ]);
  });
});

describe('HubApiService', () => {
  function setUp(platform: 'browser' | 'server', origin: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: PLATFORM_ID, useValue: platform },
        { provide: REQUEST_CONTEXT, useValue: { cspNonce: 'n', searchApiOrigin: origin } },
      ],
    });
    return { api: TestBed.inject(HubApiService), http: TestBed.inject(HttpTestingController) };
  }

  it('reads a hub through the gateway in the browser', async () => {
    const { api, http } = setUp('browser', null);
    const answer = api.hub('cuisines', 'italian');
    http.expectOne('/api/v1/search/hubs/cuisines/italian').flush(wire());
    expect((await answer).ok).toBeTrue();
    http.verify();
  });

  it('calls Search directly on the server, with no token of any kind', async () => {
    const { api, http } = setUp('server', 'http://search');
    const answer = api.directory();
    const request = http.expectOne('http://search/api/v1/search/hubs');
    expect(request.request.headers.has('Authorization')).toBeFalse();
    request.flush({ computedAt: '2026-12-12T09:00:00+00:00', groups: [] });
    expect((await answer).ok).toBeTrue();
    http.verify();
  });

  it('answers no answer on the server when service discovery found no Search', async () => {
    const { api, http } = setUp('server', null);
    expect((await api.hub('cuisines', 'italian')).ok).toBeFalse();
    http.verify();
  });
});

describe('hubPageResolver', () => {
  let answer: Outcome<RecipeHub>;
  let response: ResponseInit;
  let asked: string[];

  function resolve(kind = 'cuisines', key = 'italian') {
    asked = [];
    response = { status: 200, headers: new Headers() };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: PLATFORM_ID, useValue: 'server' },
        { provide: RESPONSE_INIT, useValue: response },
        {
          provide: HubApiService,
          useValue: {
            hub: (askedKind: string, askedKey: string) => {
              asked.push(`${askedKind}/${askedKey}`);
              return Promise.resolve(answer);
            },
          },
        },
      ],
    });
    return follow(kind, key);
  }

  /** The resolver again in the same application, as the router runs it for the address a redirect names. */
  function follow(kind: string, key: string) {
    const route = {
      data: { hubKind: kind },
      paramMap: new Map([['key', key]]) as unknown as ActivatedRouteSnapshot['paramMap'],
    } as unknown as ActivatedRouteSnapshot;
    return runInInjectionContext(TestBed.inject(EnvironmentInjector), () =>
      hubPageResolver(route, {} as RouterStateSnapshot),
    ) as Promise<HubOutcome>;
  }

  it('answers a merged category with a 301 to the one that stands for it, read once, and keeps the 301', async () => {
    answer = { ok: true, value: hub({ redirectedFromKey: 'sicilian' }) };

    const redirect = (await resolve('cuisines', 'sicilian')) as unknown as RedirectCommand;
    expect(redirect).toBeInstanceOf(RedirectCommand);
    expect(TestBed.inject(Router).serializeUrl(redirect.redirectTo as never)).toBe('/cuisines/italian');
    expect(redirect.navigationBehaviorOptions?.replaceUrl).toBeTrue();
    expect(response.status).toBe(301);

    // The router's navigation to the survivor's address runs the resolver again: it reads nothing, draws the hub, and
    // leaves the status alone. It is not a redirect to itself.
    const outcome = await follow('cuisines', 'italian');
    expect(outcome.kind).toBe('ready');
    expect(asked).toEqual(['cuisines/sicilian']);
    expect(response.status).toBe(301);
  });

  it('reads the hub its own route is for, and answers 200', async () => {
    answer = { ok: true, value: hub() };
    const outcome = await resolve();

    // The kind comes from the route's data, never the address, so only the three routes can ask for a hub.
    expect(asked).toEqual(['cuisines/italian']);
    expect(outcome.kind).toBe('ready');
    expect(response.status).toBe(200);
  });

  it('answers a category that does not exist with 404', async () => {
    answer = {
      ok: false,
      problem: {
        status: 404,
        code: 'search.hub.not_found',
        title: 'There is no such category.',
        fieldErrors: {},
        retry: 'none',
      },
    };
    expect((await resolve()).kind).toBe('not-found');
    expect(response.status).toBe(404);
  });

  it('answers a Search that did not answer with 503 and Retry-After', async () => {
    answer = { ok: false, problem: NO_ANSWER };
    expect((await resolve()).kind).toBe('unavailable');
    expect(response.status).toBe(503);
    expect((response.headers as Headers).get('Retry-After')).toBe('120');
  });

  it('keeps a 200 for a hub with no recipes: it is answered, and asks not to be indexed itself', async () => {
    answer = {
      ok: true,
      value: hub({
        facts: { recipes: 0, tested: 0, quick: 0, quickMinutes: 30 },
        recipes: [],
        siblings: [],
        indexable: false,
      }),
    };
    expect((await resolve()).kind).toBe('ready');
    expect(response.status).toBe(200);
  });
});

describe('HubPageComponent', () => {
  let outcome: HubOutcome;
  let harness: RouterTestingHarness;

  /** Nobody is signed in, so the cards draw no save toggle: that is RP.1.19's, with its own specs. */
  const signedOut: SessionState = { status: 'signed-out' };

  async function open(): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'cuisines/:key', component: HubPageComponent, resolve: { hub: () => outcome } },
          { path: 'recipes/:slug', children: [] },
          { path: 'browse', children: [] },
          { path: 'indian', children: [] },
        ]),
        { provide: SessionService, useValue: { session: () => signedOut, ensureChecked: () => Promise.resolve() } },
      ],
    });
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/cuisines/italian');
    harness.fixture.detectChanges();
    return harness.routeNativeElement!;
  }

  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';
  const head = () => document.head;

  afterEach(() => harness?.fixture.destroy());

  it('draws the server’s heading, its copy, its figures and its cards', async () => {
    outcome = { kind: 'ready', hub: hub() };
    const el = await open();

    expect(text(el.querySelector('h1'))).toBe('Italian recipes');
    expect(text(el.querySelector('pc-page-head .lede'))).toContain('Pasta, risotto');
    expect(text(el.querySelector('.copy h2'))).toBe('About Italian recipes');
    expect(text(el.querySelector('.copy p'))).toContain('Italian cooking is regional');
    expect([...el.querySelectorAll('.hub > dl[pcFacts] dt')].map((t) => text(t))).toEqual([
      'Recipes',
      'Tested in our kitchen',
      'Under 30 min',
    ]);
    expect(el.querySelectorAll('pc-recipe-card').length).toBe(2);
    expect(el.querySelector('a[href="/recipes/pasta-1"]')).toBeTruthy();
  });

  it('sends a cook into the search the hub stands for, with the server’s own query', async () => {
    outcome = { kind: 'ready', hub: hub() };
    const el = await open();

    const link = el.querySelector('a[href="/search?cuisine=italian"]');
    expect(link).toBeTruthy();
    expect(text(link)).toBe('See all 142 Italian recipes');
    expect(text(el.querySelector('.shown'))).toBe('Showing 2 of 142');
  });

  it('offers to narrow rather than to see more when the server says nothing is left behind the search', async () => {
    outcome = {
      kind: 'ready',
      hub: hub({ facts: { recipes: 2, tested: 1, quick: 2, quickMinutes: 30 }, moreInSearch: 0 }),
    };
    const el = await open();

    // The page compares nothing: `moreInSearch` is the server's, and it is what picks the words.
    expect(text(el.querySelector('a[href="/search?cuisine=italian"]'))).toBe('Narrow Italian recipes in search');
  });

  it('names its siblings nav by the hub itself, so the server\u2019s id and the browser\u2019s are the same one', async () => {
    outcome = { kind: 'ready', hub: hub() };
    const el = await open();

    const nav = el.querySelector('.elsewhere');
    expect(nav?.getAttribute('aria-labelledby')).toBe('pc-hub-siblings-cuisines-italian');
    expect(el.querySelector('.elsewhere h2')?.id).toBe('pc-hub-siblings-cuisines-italian');
  });

  it('draws no heading over copy it was given none of', async () => {
    outcome = { kind: 'ready', hub: hub({ paragraphs: [] }) };
    const el = await open();

    expect(el.querySelector('.copy')).toBeNull();
    expect(el.querySelectorAll('pc-recipe-card').length).toBe(2);
  });

  it('links the hubs beside it, biggest first, each read with the noun it counts', async () => {
    outcome = { kind: 'ready', hub: hub() };
    const el = await open();

    expect(text(el.querySelector('.elsewhere h2'))).toBe('Other cuisines');
    const links = [...el.querySelectorAll('.siblings a')] as HTMLAnchorElement[];
    expect(links.map((a) => a.getAttribute('href'))).toEqual(['/cuisines/indian', '/cuisines/greek']);
    expect(text(links[0])).toBe('Indian · 9 recipes');
    expect(el.querySelector('a[href="/browse"]')).toBeTruthy();
  });

  it('writes its canonical URL, its description and its collection data', async () => {
    outcome = { kind: 'ready', hub: hub() };
    await open();

    const origin = document.location.origin;
    expect(head().querySelector('link[rel="canonical"]')?.getAttribute('href')).toBe(`${origin}/cuisines/italian`);
    expect(head().querySelector('meta[name="description"]')?.getAttribute('content')).toContain('Pasta, risotto');
    expect(head().querySelector('meta[name="robots"]')).toBeNull();

    const data = JSON.parse(head().querySelector('script#pc-structured-data')?.textContent ?? '{}');
    expect(data['@type']).toBe('CollectionPage');
    expect(data['name']).toBe('Italian recipes');
    expect(data['mainEntity'].numberOfItems).toBe(2);
    expect(data['mainEntity'].itemListElement[0].url).toBe(`${origin}/recipes/pasta-1`);
    expect(data['breadcrumb'].itemListElement.map((i: { name: string }) => i.name)).toEqual([
      'Browse',
      'Italian recipes',
    ]);
  });

  it('says a hub has nothing yet, and asks crawlers to leave it, without claiming an error', async () => {
    outcome = {
      kind: 'ready',
      hub: hub({
        facts: { recipes: 0, tested: 0, quick: 0, quickMinutes: 30 },
        recipes: [],
        siblings: [],
        indexable: false,
      }),
    };
    const el = await open();

    expect(el.querySelector('pc-empty-state')).toBeTruthy();
    expect(el.querySelectorAll('pc-recipe-card').length).toBe(0);
    expect(el.querySelector('.elsewhere')).toBeNull();

    // Its copy is still true; what it is not is a page worth a crawler's time (PC-215).
    expect(text(el.querySelector('.copy p'))).toContain('Italian cooking is regional');
    expect(head().querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex');
    expect(head().querySelector('script#pc-structured-data')).toBeNull();
  });

  it('keeps one head for a category that does not exist, and asks not to be indexed', async () => {
    outcome = { kind: 'not-found', kindAsked: 'cuisines', key: 'klingon' };
    const el = await open();

    expect(text(el.querySelector('h1'))).toBe('There is no such category');
    expect(el.querySelectorAll('h1').length).toBe(1);
    expect(el.querySelector('pc-notice')).toBeTruthy();
    expect(el.querySelector('a[href="/browse"]')).toBeTruthy();
    expect(head().querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex');
  });

  it('says a hub could not be loaded, and offers the page again', async () => {
    outcome = { kind: 'unavailable', kindAsked: 'cuisines', key: 'italian' };
    const el = await open();

    expect(text(el.querySelector('h1'))).toBe('This category could not be loaded');
    expect(text(el.querySelector('pc-notice'))).toContain('try again in a moment');
    expect(el.querySelector('.again a')?.getAttribute('href')).toBe('/cuisines/italian');
  });

  it('keeps the breadcrumb in every state, so a page that found nothing still says where it sits', async () => {
    for (const outcomeForState of [
      { kind: 'ready', hub: hub() } as HubOutcome,
      { kind: 'not-found', kindAsked: 'cuisines', key: 'klingon' } as HubOutcome,
    ]) {
      outcome = outcomeForState;
      const el = await open();
      const crumb = el.querySelector('pc-page-head .breadcrumb a');

      // The arrow is the library's and is hidden from a screen reader; the words are the destination's.
      expect(text(crumb)).toContain('Browse');
      expect(crumb?.getAttribute('href')).toBe('/browse');
      harness.fixture.destroy();
      TestBed.resetTestingModule();
    }
  });
});
