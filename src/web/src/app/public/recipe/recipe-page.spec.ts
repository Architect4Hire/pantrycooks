import { DOCUMENT } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { PLATFORM_ID, REQUEST_CONTEXT, RESPONSE_INIT, TransferState, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  RedirectCommand,
  Router,
  RouterStateSnapshot,
  convertToParamMap,
  provideRouter,
} from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER, Outcome } from '../../models/account.models';
import { Recipe, decodeRecipe } from '../../models/recipe.models';
import {
  BROWSER_READ_TIMEOUT_MS,
  RecipesApiService,
  SERVER_READ_TIMEOUT_MS,
  servingsParam,
  unitsParam,
} from '../../services/recipes-api.service';
import { StepTimers } from '../../core/cooking/step-timers';
import { PreferencesApiService } from '../../services/preferences-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { STRUCTURED_DATA_ID } from './recipe-head';
import { AdsApiService } from '../../services/ads-api.service';
import { AffiliatesApiService } from '../../services/affiliates-api.service';
import { MadeItsApiService } from '../../services/made-its-api.service';
import { ReviewsApiService } from '../../services/reviews-api.service';
import { COOK_PATH, RecipePage, recipePageKey, recipePageResolver } from './recipe-page.resolver';
import { RecipePageComponent } from './recipe-page.component';
import { serializeStructuredData } from '../../core/seo/structured-data';
import { recipeStructuredData } from './recipe-structured-data';
import { minutesWords, servingsWords, tagRows, timerWords, ALLERGEN_STATE_WORDS } from './recipe-words';

/** A picture as Recipes answers one: three formats, two widths each, narrowest first. */
const picture = (id: string, alt: string | null = 'A tray of chicken and peppers') => ({
  assetId: id,
  width: 1600,
  height: 1200,
  altText: alt,
  rightsHolder: 'Sam Lee',
  attribution: 'Sam Lee',
  sources: ['avif', 'webp', 'jpeg'].map((format) => ({
    format,
    mediaType: `image/${format}`,
    srcset: `/api/v1/media/renditions/${id}-${format}-400 400w, /api/v1/media/renditions/${id}-${format}-800 800w`,
    renditions: [400, 800].map((width) => ({
      id: `${id}-${format}-${width}`,
      url: `/api/v1/media/renditions/${id}-${format}-${width}`,
      width,
      height: (width * 3) / 4,
      byteSize: 1000,
    })),
  })),
});

const term = (key: string, name: string) => ({ key, name });

/** The public read's answer for a recipe, as the wire carries it (`openapi-v1.json`). */
function wire(overrides: Record<string, unknown> = {}): Record<string, unknown> {
  return {
    id: '0193a6c0-0000-7000-8000-00000000aaaa',
    slug: 'weeknight-chicken-traybake',
    redirectedFromSlug: null,
    title: 'Weeknight Chicken Traybake',
    summary: 'One tray, one hour, no washing up.',
    times: { prepMinutes: 15, cookMinutes: 45, restMinutes: null, totalMinutes: 60 },
    yield: { text: 'One large tray', servings: 4, batch: null },
    difficulty: 'easy',
    taxonomy: {
      cuisines: [term('american', 'American')],
      courses: [term('main-dish', 'Main dish')],
      mealTypes: [term('dinner', 'Dinner')],
      occasions: [term('weeknight', 'Weeknight')],
      seasons: [],
      mainIngredients: [term('chicken', 'Chicken')],
      techniques: [term('roasting', 'Roasting')],
      equipment: [term('sheet-pan', 'Sheet pan')],
    },
    source: 'editorial',
    testKitchen: {
      tested: true,
      testedAt: '2026-12-01T00:00:00Z',
      notes: 'Dry the skin before it goes in.\nTwo batches, not one.',
    },
    heroPicture: picture('hero'),
    gallery: [],
    ingredientGroups: [
      {
        id: 'g1',
        heading: 'For the tray',
        lines: [
          { id: 'l1', text: '8 chicken thighs', structure: null },
          { id: 'l2', text: '2 peppers', structure: null },
        ],
      },
      { id: 'g2', heading: 'For the sauce', lines: [{ id: 'l3', text: '2 tbsp olive oil', structure: null }] },
    ],
    stepGroups: [
      {
        id: 's1',
        heading: 'Roast',
        steps: [
          { id: 'st1', number: 1, text: 'Heat the oven.', picture: null, timerSeconds: null, ingredientLineIds: [] },
          {
            id: 'st2',
            number: 2,
            text: 'Roast everything.',
            picture: picture('step'),
            timerSeconds: 2700,
            ingredientLineIds: ['l1', 'l2'],
          },
        ],
      },
      {
        id: 's2',
        heading: 'Finish',
        steps: [
          { id: 'st3', number: 3, text: 'Rest, then serve.', picture: null, timerSeconds: 300, ingredientLineIds: [] },
        ],
      },
    ],
    publishedAt: '2026-11-30T10:00:00Z',
    updatedAt: '2026-12-01T10:00:00Z',
    tags: {
      diets: [
        { key: 'vegan', name: 'Vegan', state: 'not-suitable', basis: 'computed' },
        { key: 'gluten-free', name: 'Gluten-free', state: 'suitable', basis: 'computed' },
        { key: 'low-carb', name: 'Low-carb', state: 'not-confirmed', basis: 'computed' },
      ],
      allergens: [
        { key: 'milk', name: 'Milk', state: 'does-not-contain', basis: 'computed' },
        { key: 'wheat', name: 'Wheat', state: 'not-confirmed', basis: 'computed' },
        { key: 'soy', name: 'Soy', state: 'contains', basis: 'override' },
      ],
    },
    ...overrides,
  };
}

const recipe = (overrides: Record<string, unknown> = {}): Recipe => {
  const decoded = decodeRecipe(wire(overrides));
  if (!decoded) throw new Error('The fixture no longer decodes.');
  return decoded;
};

const ORIGIN = 'https://pantrycooks.example';

describe('decodeRecipe', () => {
  it('decodes the public read as its contract writes it', () => {
    const decoded = recipe();

    expect(decoded.title).toBe('Weeknight Chicken Traybake');
    expect(decoded.tested).toBeTrue();
    expect(decoded.testedAt).toBe('2026-12-01T00:00:00Z');
    expect(decoded.testerNotes).toBe('Dry the skin before it goes in.\nTwo batches, not one.');
    expect(decoded.stepGroups.flatMap((g) => g.steps.map((s) => s.number))).toEqual([1, 2, 3]);
    expect(decoded.heroPicture?.sources.map((s) => s.format)).toEqual(['avif', 'webp', 'jpeg']);
    expect(decoded.allergens.map((a) => a.state)).toEqual(['does-not-contain', 'not-confirmed', 'contains']);
  });

  it('writes the measured batch in the server’s words, adding nothing', () => {
    const decoded = recipe({
      yield: {
        text: null,
        servings: null,
        batch: {
          quantity: {
            kind: 'range',
            value: null,
            low: { numerator: 22, denominator: 1 },
            high: null,
            display: '22–26',
          },
          unit: null,
          unitText: 'cookies',
        },
      },
    });
    expect(decoded.yield?.batch).toBe('22–26 cookies');
  });

  it('reads a field an older answer leaves out as absent rather than refusing the recipe', () => {
    const body = wire();
    delete body['gallery'];
    (body['taxonomy'] as Record<string, unknown>)['equipment'] = undefined;
    const decoded = decodeRecipe(JSON.parse(JSON.stringify(body)));

    expect(decoded?.gallery).toEqual([]);
    expect(decoded?.taxonomy.equipment).toEqual([]);
  });

  it('decodes a scaled read: how it was scaled and each line at that count (RP.2.1)', () => {
    const decoded = recipe({
      scaling: { servings: 8, recipeServings: 4, factor: { numerator: 2, denominator: 1 }, rounding: 'kitchen-v1' },
      ingredientGroups: [
        {
          id: 'g1',
          heading: null,
          lines: [
            {
              id: 'l1',
              text: '1 egg',
              structure: null,
              scaled: {
                state: 'scaled',
                amount: '2',
                rest: 'eggs',
                quantity: null,
                unit: null,
                notes: ['about', 'future-note'],
              },
            },
            {
              id: 'l2',
              text: 'Salt',
              structure: null,
              scaled: { state: 'as-written', amount: null, rest: null, notes: [] },
            },
          ],
        },
      ],
    });

    expect(decoded.scaling).toEqual({ servings: 8, recipeServings: 4 });
    // A note this page does not know yet is left out; the amount is still the server's.
    expect(decoded.ingredientGroups[0].lines[0].scaled).toEqual({
      state: 'scaled',
      amount: '2',
      rest: 'eggs',
      notes: ['about'],
    });
    expect(decoded.ingredientGroups[0].lines[1].scaled!.state).toBe('as-written');
    expect(recipe().scaling).toBeNull();
    expect(recipe().ingredientGroups[0].lines[0].scaled).toBeNull();
  });

  it('reads which system a recipe is written and shown in, and an older answer as written in US units (RP.2.2)', () => {
    expect(recipe().units).toEqual({ written: 'us', asked: null });
    expect(recipe({ units: { written: 'metric', asked: 'us', conversions: 'units-v1' } }).units).toEqual({
      written: 'metric',
      asked: 'us',
    });
    expect(decodeRecipe(wire({ units: { written: 'imperial', asked: null } }))).toBeNull();
    expect(decodeRecipe(wire({ units: { written: 'us', asked: 'cups' } }))).toBeNull();
  });

  it('refuses a scaled line it could not draw, and a scaling it cannot read', () => {
    const withLine = (scaled: unknown) =>
      wire({ ingredientGroups: [{ id: 'g', heading: null, lines: [{ id: 'l', text: '1 egg', scaled }] }] });

    expect(decodeRecipe(withLine({ state: 'scaled', amount: null, rest: 'eggs', notes: [] }))).toBeNull();
    expect(decodeRecipe(withLine({ state: 'halved', amount: '2', rest: 'eggs', notes: [] }))).toBeNull();
    expect(decodeRecipe(wire({ scaling: { servings: 'eight', recipeServings: 4 } }))).toBeNull();
  });

  it('refuses an answer it cannot trust rather than drawing part of it', () => {
    expect(decodeRecipe(wire({ title: 42 }))).toBeNull();
    expect(decodeRecipe(wire({ difficulty: 'impossible' }))).toBeNull();
    expect(decodeRecipe(wire({ source: 'imported' }))).toBeNull();
    expect(decodeRecipe(wire({ source: 'ai-adapted' }))).toBeNull();
    expect(decodeRecipe(wire({ heroPicture: { assetId: 'x' } }))).toBeNull();
    expect(
      decodeRecipe(wire({ tags: { diets: [], allergens: [{ key: 'milk', name: 'Milk', state: 'free-of' }] } })),
    ).toBeNull();
    expect(decodeRecipe(null)).toBeNull();
  });
});

describe('the ingredient a line names (RP.4.6)', () => {
  const keyOf = (structure: unknown) =>
    decodeRecipe(
      wire({ ingredientGroups: [{ id: 'g', heading: null, lines: [{ id: 'l', text: '1 egg', structure }] }] }),
    )?.ingredientGroups[0].lines[0].ingredientKey;

  it('is Catalog’s key where the server is sure of one, and never costs the recipe where it is not', () => {
    expect(keyOf({ ingredient: { key: 'egg', name: 'egg' }, optional: false })).toBe('egg');
    expect(keyOf({ ingredient: null })).toBeNull();
    expect(keyOf(null)).toBeNull();
    expect(keyOf(undefined)).toBeNull();
    expect(keyOf({ ingredient: { key: 4 } })).toBeNull();
  });
});

describe('recipe words', () => {
  it('writes a serving count with its noun, one serving and several (RP.2.1)', () => {
    expect(servingsWords(1)).toBe('1 serving');
    expect(servingsWords(2)).toBe('2 servings');
    expect(servingsWords(100)).toBe('100 servings');
  });

  it('writes the server’s minutes and seconds as a cook reads them, and nothing else', () => {
    expect(minutesWords(0)).toBe('0 min');
    expect(minutesWords(45)).toBe('45 min');
    expect(minutesWords(60)).toBe('1 hr');
    expect(minutesWords(75)).toBe('1 hr 15 min');
    expect(timerWords(45)).toBe('45 sec');
    expect(timerWords(900)).toBe('15 min');
    expect(timerWords(90)).toBe('1 min 30 sec');
    expect(timerWords(5400)).toBe('1 hr 30 min');
  });

  it('never says an allergen is absent: the strongest word is what the ingredients are', () => {
    const words = Object.values(ALLERGEN_STATE_WORDS).join(' ').toLowerCase();
    expect(words).not.toContain('free');
    expect(words).not.toContain('safe');
    expect(
      tagRows(recipe().allergens, ['contains', 'not-confirmed', 'does-not-contain'], ALLERGEN_STATE_WORDS),
    ).toEqual([
      { label: 'Contains', names: 'Soy' },
      { label: 'Not confirmed', names: 'Wheat' },
      { label: 'Not in the listed ingredients', names: 'Milk' },
    ]);
  });
});

describe('recipeStructuredData', () => {
  it('is a schema.org Recipe of what the public read answered, with absolute URLs', () => {
    const data = recipeStructuredData(recipe(), ORIGIN);
    const canonical = `${ORIGIN}/recipes/weeknight-chicken-traybake`;

    expect(data['@context']).toBe('https://schema.org');
    expect(data['@type']).toBe('Recipe');
    expect(data['name']).toBe('Weeknight Chicken Traybake');
    expect(data['url']).toBe(canonical);
    expect(data['description']).toBe('One tray, one hour, no washing up.');
    // The JPEG renditions, widest first, on the page's own origin.
    expect(data['image']).toEqual([
      `${ORIGIN}/api/v1/media/renditions/hero-jpeg-800`,
      `${ORIGIN}/api/v1/media/renditions/hero-jpeg-400`,
    ]);
    expect(data['datePublished']).toBe('2026-11-30T10:00:00Z');
    expect(data['dateModified']).toBe('2026-12-01T10:00:00Z');
    expect(data['prepTime']).toBe('PT15M');
    expect(data['cookTime']).toBe('PT45M');
    expect(data['totalTime']).toBe('PT60M');
    expect(data['recipeYield']).toEqual(['4', 'One large tray']);
    expect(data['recipeCategory']).toEqual(['Main dish']);
    expect(data['recipeCuisine']).toEqual(['American']);
    expect(data['keywords']).toBe('Dinner, Weeknight, Chicken, Roasting');
    expect(data['recipeIngredient']).toEqual(['8 chicken thighs', '2 peppers', '2 tbsp olive oil']);
    expect(data['author']).toEqual({ '@type': 'Organization', name: 'PantryCooks', url: `${ORIGIN}/` });
  });

  it('writes a method with headings as sections, numbered by the server across them, each step anchored', () => {
    const sections = recipeStructuredData(recipe(), ORIGIN)['recipeInstructions'] as Record<string, unknown>[];

    expect(sections.map((s) => [s['@type'], s['name']])).toEqual([
      ['HowToSection', 'Roast'],
      ['HowToSection', 'Finish'],
    ]);
    const steps = sections.flatMap((s) => s['itemListElement'] as Record<string, unknown>[]);
    expect(steps.map((s) => s['position'])).toEqual([1, 2, 3]);
    expect(steps[2]['url']).toBe(`${ORIGIN}/recipes/weeknight-chicken-traybake#step-3`);
    expect(steps[1]['image']).toBe(`${ORIGIN}/api/v1/media/renditions/step-jpeg-800`);
  });

  it('writes a method with no headings as plain steps', () => {
    const data = recipeStructuredData(
      recipe({
        stepGroups: [
          {
            id: 's1',
            heading: null,
            steps: [{ id: 'a', number: 1, text: 'Stir.', picture: null, timerSeconds: null, ingredientLineIds: [] }],
          },
        ],
      }),
      ORIGIN,
    );
    expect(data['recipeInstructions']).toEqual([
      { '@type': 'HowToStep', position: 1, text: 'Stir.', url: `${ORIGIN}/recipes/weeknight-chicken-traybake#step-1` },
    ]);
  });

  it('carries the rating the page itself shows, when a recipe has one (RP.3.7)', () => {
    const data = recipeStructuredData(recipe(), ORIGIN, { average: 4.5, ratingCount: 12, reviewCount: 2 });

    expect(data['aggregateRating']).toEqual({
      '@type': 'AggregateRating',
      ratingValue: 4.5,
      ratingCount: 12,
      bestRating: 5,
      worstRating: 1,
    });
  });

  it('claims no rating for a recipe nobody has rated', () => {
    // A ratingValue with no ratingCount is a claim about nothing, and Google refuses it.
    expect(
      'aggregateRating' in recipeStructuredData(recipe(), ORIGIN, { average: null, ratingCount: 0, reviewCount: 0 }),
    ).toBeFalse();
  });

  it('claims no diet, rating, nutrition or author it does not have', () => {
    const data = recipeStructuredData(recipe({ source: 'community' }), ORIGIN);

    // PC-160: a diet label leaves the page without its caveat, so none is exported.
    expect('suitableForDiet' in data).toBeFalse();
    expect('aggregateRating' in data).toBeFalse();
    expect('nutrition' in data).toBeFalse();
    expect('video' in data).toBeFalse();
    // A community recipe has no byline until profiles exist.
    expect('author' in data).toBeFalse();
  });

  it('leaves out what the recipe does not have rather than writing it empty', () => {
    const data = recipeStructuredData(
      recipe({
        summary: null,
        heroPicture: null,
        times: null,
        yield: null,
        publishedAt: null,
        ingredientGroups: [{ id: 'g', heading: null, lines: [] }],
        stepGroups: [{ id: 's', heading: null, steps: [] }],
      }),
      ORIGIN,
    );
    for (const field of [
      'description',
      'image',
      'prepTime',
      'cookTime',
      'totalTime',
      'recipeYield',
      'datePublished',
      'recipeIngredient',
      'recipeInstructions',
    ]) {
      expect(field in data)
        .withContext(field)
        .toBeFalse();
    }
  });

  it('serializes so no text in a recipe can close its script element, and parses back to the same data', () => {
    const lineSeparator = String.fromCharCode(0x2028);
    const data = recipeStructuredData(
      recipe({ title: `Pie </script><script>alert(1)</script> & <!-- more ${lineSeparator}` }),
      ORIGIN,
    );
    const json = serializeStructuredData(data);

    expect(json).not.toContain('<');
    expect(json).not.toContain('>');
    expect(json).not.toContain('&');
    expect(json).not.toContain(lineSeparator);
    expect(JSON.parse(json)).toEqual(data);
  });
});

describe('RecipesApiService', () => {
  function setUp(platform: 'browser' | 'server', origin: string | null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: PLATFORM_ID, useValue: platform },
        { provide: REQUEST_CONTEXT, useValue: { cspNonce: 'n', recipesApiOrigin: origin } },
      ],
    });
    return { api: TestBed.inject(RecipesApiService), http: TestBed.inject(HttpTestingController) };
  }

  it('reads through the gateway in the browser', async () => {
    const { api, http } = setUp('browser', null);
    const answer = api.getRecipe('chicken & rice');

    const request = http.expectOne('/api/v1/recipes/chicken%20%26%20rice');
    expect(request.request.headers.has('Authorization')).toBeFalse();
    request.flush(wire());
    expect((await answer).ok).toBeTrue();
    http.verify();
  });

  it('asks for a serving count in the query, and reads the page’s count as the server would take it', async () => {
    const { api, http } = setUp('browser', null);
    const answer = api.getRecipe('weeknight-chicken-traybake', 6);

    http.expectOne('/api/v1/recipes/weeknight-chicken-traybake?servings=6').flush(wire());
    expect((await answer).ok).toBeTrue();
    http.verify();

    expect(servingsParam('6')).toBe(6);
    expect(servingsParam('100')).toBe(100);
    for (const refused of [null, '', '0', '101', '6.5', '-1', 'six', '06x']) expect(servingsParam(refused)).toBeNull();
  });

  it('asks for a measuring system beside a count, and reads the page’s system as the server would take it', async () => {
    const { api, http } = setUp('browser', null);
    const answer = api.getRecipe('weeknight-chicken-traybake', 6, 'metric');

    http.expectOne('/api/v1/recipes/weeknight-chicken-traybake?servings=6&units=metric').flush(wire());
    expect((await answer).ok).toBeTrue();
    const alone = api.getRecipe('weeknight-chicken-traybake', null, 'us');
    http.expectOne('/api/v1/recipes/weeknight-chicken-traybake?units=us').flush(wire());
    expect((await alone).ok).toBeTrue();
    http.verify();

    expect(unitsParam('metric')).toBe('metric');
    expect(unitsParam('us')).toBe('us');
    for (const refused of [null, '', 'Metric', 'imperial']) expect(unitsParam(refused)).toBeNull();
  });

  it('reads Recipes directly on the server, at the origin service discovery gave, with no token', async () => {
    const { api, http } = setUp('server', 'http://recipes-api:5341');
    const answer = api.getRecipe('weeknight-chicken-traybake');

    const request = http.expectOne('http://recipes-api:5341/api/v1/recipes/weeknight-chicken-traybake');
    expect(request.request.headers.has('Authorization')).toBeFalse();
    request.flush(wire());
    const outcome = await answer;
    expect(outcome.ok && outcome.value.slug).toBe('weeknight-chicken-traybake');
    http.verify();
  });

  it('gives up in the browser after its own, longer timeout, as no answer', async () => {
    jasmine.clock().install();
    try {
      const { api, http } = setUp('browser', null);
      const answer = api.getRecipe('slow');
      http.expectOne('/api/v1/recipes/slow');
      jasmine.clock().tick(BROWSER_READ_TIMEOUT_MS + 1);
      const outcome = await answer;
      expect(!outcome.ok && outcome.problem.status).toBe(0);
      expect(BROWSER_READ_TIMEOUT_MS).toBeGreaterThan(SERVER_READ_TIMEOUT_MS);
    } finally {
      jasmine.clock().uninstall();
    }
  });

  it('calls nowhere else on the server when it was given no origin', async () => {
    const { api, http } = setUp('server', null);
    const outcome = await api.getRecipe('anything');

    expect(outcome).toEqual({ ok: false, problem: NO_ANSWER });
    http.verify();
  });

  it('gives up on the server after its timeout, as no answer', async () => {
    jasmine.clock().install();
    try {
      const { api, http } = setUp('server', 'http://recipes-api:5341');
      const answer = api.getRecipe('slow');
      http.expectOne('http://recipes-api:5341/api/v1/recipes/slow');
      jasmine.clock().tick(SERVER_READ_TIMEOUT_MS + 1);
      const outcome = await answer;
      expect(outcome.ok).toBeFalse();
      expect(!outcome.ok && outcome.problem.status).toBe(0);
    } finally {
      jasmine.clock().uninstall();
    }
  });
});

describe('recipePageResolver', () => {
  let calls: string[];
  let answers: Record<string, Outcome<Recipe>>;
  let response: ResponseInit;

  const problem = (status: number): Outcome<Recipe> => ({ ok: false, problem: { ...NO_ANSWER, status } });

  function setUp(platform: 'browser' | 'server') {
    calls = [];
    response = { status: 200, headers: new Headers() };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: PLATFORM_ID, useValue: platform },
        { provide: RESPONSE_INIT, useValue: platform === 'server' ? response : null },
        {
          provide: RecipesApiService,
          useValue: {
            getRecipe: (slug: string, servings: number | null = null, units: string | null = null) => {
              const query = [
                servings === null ? null : `servings=${servings}`,
                units === null ? null : `units=${units}`,
              ]
                .filter((part) => part !== null)
                .join('&');
              calls.push(query ? `${slug}?${query}` : slug);
              return Promise.resolve(answers[slug] ?? problem(404));
            },
          },
        },
      ],
    });
  }

  const resolve = (slug: string, query: Record<string, string> = {}, path = 'recipes/:slug') =>
    TestBed.runInInjectionContext(() =>
      recipePageResolver(
        {
          paramMap: convertToParamMap({ slug }),
          queryParamMap: convertToParamMap(query),
          routeConfig: { path },
        } as unknown as ActivatedRouteSnapshot,
        {} as RouterStateSnapshot,
      ),
    ) as Promise<RecipePage | RedirectCommand>;

  beforeEach(() => {
    answers = { 'weeknight-chicken-traybake': { ok: true, value: recipe() } };
  });

  it('serves a published recipe with 200 and hands it to the browser, with when it was read', async () => {
    setUp('server');
    const before = Date.now();
    const page = await resolve('weeknight-chicken-traybake');

    expect((page as RecipePage).kind).toBe('ready');
    // The labels are worked out on every read, so the moment of the read is what a printed copy dates them by.
    const readAt = Date.parse((page as Extract<RecipePage, { kind: 'ready' }>).readAt);
    expect(readAt).toBeGreaterThanOrEqual(before - 1000);
    expect(readAt).toBeLessThanOrEqual(Date.now());
    expect(response.status).toBe(200);
    expect(TestBed.inject(TransferState).get(recipePageKey('weeknight-chicken-traybake'), null)?.kind).toBe('ready');
  });

  it('reads Community’s two sections beside each other, after Recipes has answered', async () => {
    setUp('server');

    const started: string[] = [];
    let releaseReviews: () => void = () => {};
    let releaseMadeIts: () => void = () => {};

    TestBed.overrideProvider(ReviewsApiService, {
      useValue: {
        getReviews: () => {
          started.push('reviews');
          return new Promise((resolve) => {
            releaseReviews = () => resolve({ ok: false, problem: NO_ANSWER });
          });
        },
      },
    });

    TestBed.overrideProvider(MadeItsApiService, {
      useValue: {
        getMadeIts: () => {
          started.push('made-its');
          return new Promise((resolve) => {
            releaseMadeIts = () => resolve({ ok: false, problem: NO_ANSWER });
          });
        },
      },
    });

    const resolving = resolve('weeknight-chicken-traybake');
    await Promise.resolve();
    await Promise.resolve();

    // Both are Community's, both are sections of this page, and both are keyed on the recipe's id — so they wait for
    // Recipes and then run beside each other. One waiting for the other would add its whole latency to the render.
    expect(started).toEqual(['reviews', 'made-its']);

    releaseReviews();
    releaseMadeIts();

    const page = (await resolving) as Extract<RecipePage, { kind: 'ready' }>;

    // Neither answered, and the recipe is still a page: each section renders a placeholder of its own.
    expect(page.kind).toBe('ready');
    expect(page.reviews).toBeNull();
    expect(page.madeIts).toBeNull();
    expect(response.status).toBe(200);
  });

  it('reads the affiliate links with the page, never in cook mode, and loses only them to a Commerce that is away', async () => {
    setUp('server');
    const link = {
      id: 'l',
      product: 'Pot',
      retailer: 'A shop',
      url: 'https://shop.example.com',
      subject: 'Dutch oven',
    };
    const forRecipe = jasmine.createSpy('forRecipe').and.resolveTo({ ok: true, value: [link] });
    TestBed.overrideProvider(AffiliatesApiService, { useValue: { forRecipe } });
    const affiliates = (page: unknown) => (page as Extract<RecipePage, { kind: 'ready' }>).affiliates;

    // GR-09, RP.4.6. In the page the server renders, so the link and its disclosure are there with JavaScript off.
    expect(affiliates(await resolve('weeknight-chicken-traybake'))).toEqual([link]);
    expect(forRecipe).toHaveBeenCalledOnceWith(jasmine.objectContaining({ slug: 'weeknight-chicken-traybake' }));

    // Nothing is sold in cook mode, so nothing is even asked.
    expect(affiliates(await resolve('weeknight-chicken-traybake', { servings: '6' }, COOK_PATH))).toEqual([]);
    expect(forRecipe).toHaveBeenCalledTimes(1);

    forRecipe.and.resolveTo({ ok: false, problem: NO_ANSWER });
    const without = await resolve('weeknight-chicken-traybake', { servings: '8' });
    expect((without as RecipePage).kind).toBe('ready');
    expect(affiliates(without)).toEqual([]);
    expect(response.status).toBe(200);
  });

  it('reads its ad slots with the page, never in cook mode or for a recipe that is not there (MN-01, RP.4.7)', async () => {
    setUp('server');
    const slot = { key: 'recipe-middle', frameUrl: 'https://ads.example.com/f?slot=recipe-middle' };
    const slots = jasmine.createSpy('slots').and.resolveTo({ ok: true, value: [slot] });
    TestBed.overrideProvider(AdsApiService, { useValue: { slots } });
    const ads = (page: unknown) => (page as Extract<RecipePage, { kind: 'ready' }>).ads;

    expect(ads(await resolve('weeknight-chicken-traybake'))).toEqual([slot]);
    expect(slots).toHaveBeenCalledOnceWith('recipe');

    expect(ads(await resolve('weeknight-chicken-traybake', { servings: '6' }, COOK_PATH))).toEqual([]);
    await resolve('a-draft');
    expect(slots).toHaveBeenCalledTimes(1);

    slots.and.resolveTo({ ok: false, problem: NO_ANSWER });
    expect(ads(await resolve('weeknight-chicken-traybake', { servings: '8' }))).toEqual([]);
  });

  it('answers a recipe that is not public with 404, and says no more than Recipes did', async () => {
    setUp('server');
    const page = await resolve('a-draft');

    expect(page).toEqual({ kind: 'not-found' });
    expect(response.status).toBe(404);
  });

  it('answers a Recipes that did not answer with 503 and asks a crawler to come back', async () => {
    answers['slow'] = problem(0);
    answers['broken'] = problem(500);
    setUp('server');

    expect(await resolve('slow')).toEqual({ kind: 'unavailable' });
    expect(response.status).toBe(503);
    expect((response.headers as Headers).get('Retry-After')).toBe('120');
    expect(await resolve('broken')).toEqual({ kind: 'unavailable' });
  });

  it('answers a retired slug with a 301 to the canonical one, read once, and keeps the 301', async () => {
    answers['old-traybake'] = { ok: true, value: recipe({ redirectedFromSlug: 'old-traybake' }) };
    setUp('server');

    const redirect = await resolve('old-traybake');
    expect(redirect).toBeInstanceOf(RedirectCommand);
    expect(TestBed.inject(Router).serializeUrl((redirect as RedirectCommand).redirectTo as never)).toBe(
      '/recipes/weeknight-chicken-traybake',
    );
    expect(response.status).toBe(301);

    // The router's navigation to the canonical slug runs the resolver again: it reads nothing and keeps the 301.
    const page = await resolve('weeknight-chicken-traybake');
    expect((page as RecipePage).kind).toBe('ready');
    expect(Date.parse((page as Extract<RecipePage, { kind: 'ready' }>).readAt)).not.toBeNaN();
    expect(calls).toEqual(['old-traybake']);
    expect(response.status).toBe(301);
  });

  it('reads a page opened at a serving count scaled, on the server too, under its own key (RP.2.1)', async () => {
    setUp('server');

    expect(((await resolve('weeknight-chicken-traybake', { servings: '6' })) as RecipePage).kind).toBe('ready');
    expect(calls).toEqual(['weeknight-chicken-traybake?servings=6']);
    const transfer = TestBed.inject(TransferState);
    expect(transfer.hasKey(recipePageKey('weeknight-chicken-traybake', 6))).toBeTrue();
    expect(transfer.hasKey(recipePageKey('weeknight-chicken-traybake'))).toBeFalse();
  });

  it('reads a count the server would refuse as no count, rather than failing the page', async () => {
    setUp('server');

    for (const servings of ['0', '101', 'six', '2.5', '-4', '']) {
      expect(((await resolve('weeknight-chicken-traybake', { servings })) as RecipePage).kind).toBe('ready');
    }
    expect(new Set(calls)).toEqual(new Set(['weeknight-chicken-traybake']));
    expect(response.status).toBe(200);
  });

  it('reads a page opened in a measuring system in it, under its own key, keeping it through a 301 (RP.2.2)', async () => {
    answers['old-traybake'] = { ok: true, value: recipe({ redirectedFromSlug: 'old-traybake' }) };
    setUp('server');

    expect(((await resolve('weeknight-chicken-traybake', { units: 'metric' })) as RecipePage).kind).toBe('ready');
    expect(
      TestBed.inject(TransferState).hasKey(recipePageKey('weeknight-chicken-traybake', null, 'metric')),
    ).toBeTrue();

    const redirect = await resolve('old-traybake', { servings: '6', units: 'metric' });
    expect(TestBed.inject(Router).serializeUrl((redirect as RedirectCommand).redirectTo as never)).toBe(
      '/recipes/weeknight-chicken-traybake?servings=6&units=metric',
    );
    expect(calls).toEqual(['weeknight-chicken-traybake?units=metric', 'old-traybake?servings=6&units=metric']);

    // A system the server would refuse is no system.
    expect(((await resolve('weeknight-chicken-traybake', { units: 'imperial' })) as RecipePage).kind).toBe('ready');
    expect(calls.at(-1)).toBe('weeknight-chicken-traybake');
  });

  it('keeps the serving count through a retired slug’s 301', async () => {
    answers['old-traybake'] = { ok: true, value: recipe({ redirectedFromSlug: 'old-traybake' }) };
    setUp('server');

    const redirect = await resolve('old-traybake', { servings: '6' });
    expect(TestBed.inject(Router).serializeUrl((redirect as RedirectCommand).redirectTo as never)).toBe(
      '/recipes/weeknight-chicken-traybake?servings=6',
    );
    expect(((await resolve('weeknight-chicken-traybake', { servings: '6' })) as RecipePage).kind).toBe('ready');
    expect(calls).toEqual(['old-traybake?servings=6']);
  });

  it('reads the server’s outcome once in the browser and then reads afresh', async () => {
    setUp('browser');
    const transfer = TestBed.inject(TransferState);
    transfer.set(recipePageKey('weeknight-chicken-traybake'), { kind: 'not-found' });

    expect(await resolve('weeknight-chicken-traybake')).toEqual({ kind: 'not-found' });
    expect(calls).toEqual([]);
    expect(transfer.hasKey(recipePageKey('weeknight-chicken-traybake'))).toBeFalse();

    expect(((await resolve('weeknight-chicken-traybake')) as RecipePage).kind).toBe('ready');
    expect(calls).toEqual(['weeknight-chicken-traybake']);
  });
});

/**
 * Paper, as near as a test can get: a test cannot switch to print media, so this applies every rule the document
 * holds under `@media print` — the page's and the library's — to the screen where it stands, so the cascade keeps
 * its order, and returns what puts it back.
 */
function onPaper(): () => void {
  const printed = Array.from(document.styleSheets)
    .flatMap((sheet) => Array.from(sheet.cssRules))
    .filter((rule): rule is CSSMediaRule => rule instanceof CSSMediaRule && rule.media.mediaText === 'print');
  for (const rule of printed) rule.media.mediaText = 'all';
  return () => printed.forEach((rule) => (rule.media.mediaText = 'print'));
}

describe('RecipePageComponent', () => {
  let page: RecipePage;
  let session: ReturnType<typeof signal<SessionState>>;
  let harness: RouterTestingHarness;
  let doc: Document;
  /** The stepper's and the toggle's reads, in order, each with the answer the spec gives it when it chooses. */
  let reads: {
    slug: string;
    servings: number | null;
    units: string | null;
    answer: (outcome: Outcome<Recipe>) => void;
  }[];
  /** Who the session says the visitor is, and the system their account prefers (RP.0.7). */
  let startSession: SessionState;
  let preferredUnits: string;

  beforeEach(() => {
    startSession = { status: 'signed-out' };
    preferredUnits = 'us';
    // Timers and checks are the tab's: no spec inherits another's, and a spec may seed its own after this.
    sessionStorage.clear();
  });

  async function open(at = '/recipes/weeknight-chicken-traybake'): Promise<HTMLElement> {
    session = signal<SessionState>(startSession);
    reads = [];
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'recipes/:slug', component: RecipePageComponent, resolve: { page: () => page } }]),
        { provide: SessionService, useValue: { session, ensureChecked: () => Promise.resolve() } },
        {
          provide: RecipesApiService,
          useValue: {
            getRecipe: (slug: string, servings: number | null = null, units: string | null = null) =>
              new Promise<Outcome<Recipe>>((answer) => reads.push({ slug, servings, units, answer })),
          },
        },
        {
          provide: PreferencesApiService,
          useValue: {
            getPreferences: () =>
              Promise.resolve({
                ok: true,
                value: {
                  version: 1,
                  diets: [],
                  allergens: [],
                  dislikes: [],
                  skillLevel: null,
                  unitSystem: preferredUnits,
                  householdSize: null,
                },
              }),
          },
        },
      ],
    });
    doc = TestBed.inject(DOCUMENT);
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(at);
    harness.fixture.detectChanges();
    return harness.routeNativeElement!;
  }

  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';
  /** A fact as a person reads it: its term, then its value. */
  const fact = (el: Element) => `${text(el.querySelector('dt'))} ${text(el.querySelector('dd'))}`;
  const structuredData = () => doc.getElementById(STRUCTURED_DATA_ID);

  afterEach(() => {
    // The page clears its head when it goes; leave none behind for the next spec.
    harness?.fixture.destroy();
  });

  describe('with a recipe', () => {
    beforeEach(
      () =>
        (page = {
          kind: 'ready',
          recipe: recipe(),
          readAt: '2026-12-11T15:30:00Z',
          reviews: null,
          madeIts: null,
          affiliates: [],
          ads: [],
        }),
    );

    it('opens with one page head: the title, the summary, the dated Tested badge alone and the picture', async () => {
      const el = await open();

      expect(el.querySelectorAll('h1').length).toBe(1);
      expect(text(el.querySelector('h1'))).toBe('Weeknight Chicken Traybake');
      expect(text(el.querySelector('pc-page-head .lede'))).toBe('One tray, one hour, no washing up.');
      // The date is in the badge's own words, so the mark is never a colour and a glyph alone (ED-01, RP.4.2).
      expect(Array.from(el.querySelectorAll('pc-page-head pc-badge')).map(text)).toEqual(['Tested · December 1, 2026']);
      const hero = el.querySelector<HTMLImageElement>('pc-page-head img')!;
      expect(hero.getAttribute('fetchpriority')).toBe('high');
      expect(hero.getAttribute('loading')).toBeNull();
      expect(hero.getAttribute('width')).toBe('1600');
      expect(hero.getAttribute('alt')).toBe('A tray of chicken and peppers');
    });

    it('puts where to buy after the recipe and before the reviews, never beside an ingredient or a step (RP.4.6)', async () => {
      page = {
        ...(page as Extract<RecipePage, { kind: 'ready' }>),
        affiliates: [
          {
            id: 'l',
            product: 'Lodge pan',
            retailer: 'A shop',
            url: 'https://shop.example.com/p',
            subject: 'Sheet pan',
          },
        ],
      };
      const el = await open();
      const shop = el.querySelector('pc-affiliate-links')!;
      const before = (one: Element, other: Element) =>
        (one.compareDocumentPosition(other) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0;

      expect(text(shop.querySelector('h2'))).toBe('Where to buy');
      expect(text(shop)).toContain('For Sheet pan · Affiliate link, A shop');
      expect(before(el.querySelector('.lists')!, shop)).toBeTrue();
      expect(before(shop, el.querySelector('pc-recipe-reviews')!)).toBeTrue();
      expect(el.querySelector('.lists a[rel*=sponsored], aside a[rel*=sponsored]')).toBeNull();

      // Off paper: only what is marked for it prints (PC-165).
      expect(shop.closest('.on-paper')).toBeNull();
      // And nothing about it is told to a crawler as part of the recipe.
      expect(structuredData()!.textContent).not.toContain('shop.example.com');
    });

    it('puts an ad past the recipe and its labels, one at the foot, and none it was not given (MN-01, RP.4.7)', async () => {
      const slot = (key: string) => ({ key, frameUrl: `https://ads.example.com/f?slot=${key}` });
      page = {
        ...(page as Extract<RecipePage, { kind: 'ready' }>),
        ads: [slot('recipe-middle'), slot('recipe-end'), slot('somewhere-new')],
      };
      const el = await open();
      const slots = [...el.querySelectorAll('pc-ad-slot')];
      const before = (one: Element, other: Element) =>
        (one.compareDocumentPosition(other) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0;
      const card = (name: string) =>
        [...el.querySelectorAll('pc-topic-card')].find((one) => text(one.querySelector('h2')) === name)!;

      expect(slots.length).toBe(2);
      expect(slots.every((one) => one.parentElement!.classList.contains('main'))).toBeTrue();
      expect(before(card('Diet and allergens'), slots[0])).toBeTrue();
      expect(before(card('About this recipe'), slots[0])).toBeTrue();
      expect(before(slots[0], card('Reviews'))).toBeTrue();
      expect(slots[1].nextElementSibling).withContext('the last thing in the column').toBeNull();
      expect(slots.some((one) => one.closest('.on-paper'))).toBeFalse();
    });

    it('draws no ad, and no room for one, where there are none', async () => {
      expect((await open()).querySelector('pc-ad-slot')).toBeNull();
    });

    it('draws no shop card where there is nothing to buy', async () => {
      expect((await open()).querySelector('pc-affiliate-links')).toBeNull();
    });

    it('draws what our kitchen found, in its own words, where there is a verdict (ED-01, RP.4.2)', async () => {
      const el = await open();
      const card = Array.from(el.querySelectorAll('pc-topic-card')).find(
        (one) => text(one.querySelector('h2')) === 'From our test kitchen',
      );

      expect(card).toBeTruthy();
      expect(text(card!.querySelector('.tester-notes'))).toContain('Dry the skin before it goes in.');
    });

    it('shows the facts the server gave, in words and with nothing added', async () => {
      const el = await open();
      const facts = Array.from(el.querySelectorAll('dl[layout="across"] [pcFact]')).map(fact);

      expect(facts).toEqual([
        'Prep 15 min',
        'Cook 45 min',
        'Total 1 hr',
        'Serves 4',
        'Makes One large tray',
        'Level Easy',
      ]);
    });

    it('lists the ingredients by group, the author’s text verbatim, under the server’s headings', async () => {
      const el = await open();
      const card = el.querySelectorAll('pc-topic-card')[1];

      expect(text(card.querySelector('h2'))).toBe('Ingredients');
      expect(Array.from(card.querySelectorAll('h3')).map(text)).toEqual(['For the tray', 'For the sauce']);
      expect(Array.from(card.querySelectorAll('ul[pcRuledList] > li')).map(text)).toEqual([
        '8 chicken thighs',
        '2 peppers',
        '2 tbsp olive oil',
      ]);
    });

    it('numbers the method as the server does, on through every heading, each step anchored, with its timer in words', async () => {
      const el = await open();
      const lists = Array.from(el.querySelectorAll<HTMLOListElement>('ol[pcRuledList]'));
      const steps = lists.flatMap((list) => Array.from(list.querySelectorAll<HTMLLIElement>(':scope > li')));

      expect(lists.map((list) => list.start)).toEqual([1, 3]);
      expect(steps.map((step) => step.value)).toEqual([1, 2, 3]);
      expect(steps.map((step) => step.id)).toEqual(['step-1', 'step-2', 'step-3']);
      // On paper the time in words; on screen a timer to start (RP.2.4).
      expect(text(steps[1].querySelector('.timer'))).toBe('Timer: 45 min');
      expect(text(steps[2].querySelector('.timer'))).toBe('Timer: 5 min');
      expect(Array.from(el.querySelectorAll('ol pc-timer-button button')).map((button) => text(button))).toEqual([
        'Start 45-min timer',
        'Start 5-min timer',
      ]);
      expect(steps[1].querySelector('img')!.getAttribute('loading')).toBe('lazy');
    });

    it('labels diets and allergens with their caveat, and never calls a recipe free of anything', async () => {
      const el = await open();
      const card = Array.from(el.querySelectorAll('pc-topic-card')).find(
        (c) => text(c.querySelector('h2')) === 'Diet and allergens',
      )!;

      expect(text(card)).toContain('not a guarantee');
      expect(Array.from(card.querySelectorAll('[pcFact]')).map(fact)).toEqual([
        'Contains Soy',
        'Not confirmed Wheat',
        'Not in the listed ingredients Milk',
        'Suits Gluten-free',
        'Not confirmed Low-carb',
        'Does not suit Vegan',
      ]);
      expect(text(card).toLowerCase()).not.toMatch(/\bfree of\b|\bsafe\b|\bhealthy\b/);
    });

    it('says what the recipe is and where it came from', async () => {
      const el = await open();
      const card = Array.from(el.querySelectorAll('pc-topic-card')).find(
        (c) => text(c.querySelector('h2')) === 'About this recipe',
      )!;

      expect(Array.from(card.querySelectorAll('[pcFact]')).map(fact)).toEqual([
        'Cuisine American',
        'Course Main dish',
        'Meal Dinner',
        'Occasion Weeknight',
        'Main ingredient Chicken',
        'Technique Roasting',
        'Equipment Sheet pan',
        'From The PantryCooks kitchen',
        'Published November 30, 2026',
        'Picture Photo: Sam Lee · © Sam Lee',
      ]);
    });

    it('asks a visitor who is not signed in to sign in for the pantry, the plan and the list', async () => {
      const el = await open();
      const panels = Array.from(el.querySelectorAll('pc-kitchen-panel, pc-plan-panel, pc-shopping-list-panel'));

      expect(panels.map((p) => text(p.querySelector('h2')))).toEqual([
        'From your pantry',
        'This week’s dinners',
        'Shopping list',
      ]);
      for (const panel of panels) {
        expect(panel.querySelector('a')!.getAttribute('href')).toBe('/app/account/sign-in');
      }
      // Three links, three names: each says what signing in there is for.
      expect(panels.map((p) => text(p.querySelector('a')))).toEqual([
        'Sign in to see your pantry',
        'Sign in to plan this recipe',
        'Sign in to add to your shopping list',
      ]);
      // Nothing personal is drawn: no pantry match, no plan day, no list line.
      // Nothing personal: no pantry match, plan or status. The lines to tick off are the tab's own (RP.2.5).
      expect(el.querySelector('pc-pantry-match, pc-plan-day, pc-pantry-status')).toBeNull();
    });

    it('never asks a signed-in cook to sign in', async () => {
      const el = await open();
      session.set({ status: 'signed-in', displayName: 'Sam' });
      harness.fixture.detectChanges();

      const panels = Array.from(el.querySelectorAll('pc-kitchen-panel'));
      expect(panels.every((p) => p.querySelector('a') === null)).toBeTrue();
      expect(text(panels[0])).toContain('isn’t open yet');
    });

    it('writes its title, canonical link, Open Graph tags and structured data into the head', async () => {
      await open();
      const canonical = `${doc.location.origin}/recipes/weeknight-chicken-traybake`;

      expect(doc.title).toBe('Weeknight Chicken Traybake · PantryCooks');
      expect(doc.head.querySelector('link[rel="canonical"]')!.getAttribute('href')).toBe(canonical);
      expect(doc.head.querySelector('meta[property="og:url"]')!.getAttribute('content')).toBe(canonical);
      expect(doc.head.querySelector('meta[property="og:image"]')!.getAttribute('content')).toBe(
        `${doc.location.origin}/api/v1/media/renditions/hero-jpeg-800`,
      );
      expect(doc.head.querySelector('meta[name="twitter:card"]')!.getAttribute('content')).toBe('summary_large_image');
      expect(doc.head.querySelector('meta[name="robots"]')).toBeNull();
      const script = structuredData()!;
      expect(script.getAttribute('type')).toBe('application/ld+json');
      expect(JSON.parse(script.textContent!)['@type']).toBe('Recipe');
      expect(doc.head.querySelectorAll(`#${STRUCTURED_DATA_ID}`).length).toBe(1);
    });

    it('takes its head away when the page goes', async () => {
      await open();
      harness.fixture.destroy();

      expect(structuredData()).toBeNull();
      expect(doc.head.querySelector('link[rel="canonical"]')).toBeNull();
      expect(doc.head.querySelector('meta[property^="og:"]')).toBeNull();
    });

    describe('on paper', () => {
      let el: HTMLElement;
      let off: () => void = () => undefined;

      beforeEach(async () => {
        el = await open();
        // Attached, because nothing detached has a computed style to print or not.
        doc.body.appendChild(harness.fixture.nativeElement);
      });

      afterEach(() => {
        off();
        harness.fixture.nativeElement.remove();
      });

      const printed = (node: Element | null) => node !== null && node.checkVisibility();
      const card = (name: string) =>
        Array.from(el.querySelectorAll('pc-topic-card')).find((c) => text(c.querySelector('h2')) === name) ?? null;

      it('prints as a recipe card: the title, the facts, the ingredients, the method and the allergens', () => {
        off = onPaper();

        expect(printed(el.querySelector('h1')))
          .withContext('the title')
          .toBeTrue();
        expect(printed(el.querySelector('pc-page-head .lede')))
          .withContext('the summary')
          .toBeTrue();
        expect(printed(el.querySelector('dl[layout="across"]')))
          .withContext('the facts')
          .toBeTrue();
        const lines = Array.from(card('Ingredients')!.querySelectorAll('li'));
        expect(lines.length).toBe(3);
        expect(lines.every(printed)).withContext('every ingredient line').toBeTrue();
        // The method's steps: the timers tray above them is screen-only.
        const steps = Array.from(card('Method')!.querySelectorAll('ol[pcRuledList] > li'));
        expect(steps.length).toBe(3);
        expect(steps.every(printed)).withContext('every step').toBeTrue();
        expect(printed(card('Method')!.querySelector('.timer')))
          .withContext('a step’s timer in words')
          .toBeTrue();
        // Two balanced columns: the lines sit at two distinct left edges.
        const lefts = new Set(lines.map((line) => Math.round(line.getBoundingClientRect().left)));
        expect(lefts.size).toBe(2);
      });

      it('prints the allergen labels with their caveat, and leaves the diets on screen (PC-167)', () => {
        off = onPaper();
        const labels = card('Diet and allergens')!;

        expect(printed(labels)).toBeTrue();
        expect(printed(labels.querySelector('p')))
          .withContext('the caveat')
          .toBeTrue();
        const lists = Array.from(labels.querySelectorAll('dl'));
        expect(lists.length).toBe(2);
        expect(printed(lists[0])).withContext('the allergens').toBeTrue();
        expect(Array.from(lists[0].querySelectorAll('[pcFact]')).map(fact)).toEqual([
          'Contains Soy',
          'Not confirmed Wheat',
          'Not in the listed ingredients Milk',
        ]);
        expect(printed(lists[1])).withContext('the diets').toBeFalse();
        const headings = Array.from(labels.querySelectorAll('h3')).filter(printed).map(text);
        expect(headings).toEqual(['Allergens']);
        // Side by side, so the labels take a line rather than a column.
        const tops = new Set(
          Array.from(lists[0].querySelectorAll('[pcFact]')).map((row) => Math.round(row.getBoundingClientRect().top)),
        );
        expect(tops.size).toBe(1);
      });

      it('dates the labels it prints by the read they were worked out on, on paper only (PC-167)', () => {
        const asOf = card('Diet and allergens')!.querySelector('.as-of');
        expect(printed(asOf)).withContext('on screen').toBeFalse();

        off = onPaper();
        expect(printed(asOf)).withContext('on paper').toBeTrue();
        expect(text(asOf)).toBe(
          'Worked out on December 11, 2026, when this copy was read. The page always has the latest labels.',
        );
      });

      it('leaves off the way back, the button, the pictures, the panels, the rail and anything not marked for paper', () => {
        off = onPaper();

        expect(printed(el.querySelector('a[pcBackLink]')))
          .withContext('the breadcrumb')
          .toBeFalse();
        expect(printed(el.querySelector('pc-page-head button')))
          .withContext('the print button')
          .toBeFalse();
        expect(printed(el.querySelector('pc-page-head img')))
          .withContext('the hero')
          .toBeFalse();
        expect(printed(el.querySelector('.step-picture')))
          .withContext('a step’s picture')
          .toBeFalse();
        expect(Array.from(el.querySelectorAll('pc-kitchen-panel')).some(printed))
          .withContext('a panel')
          .toBeFalse();
        expect(printed(el.querySelector('aside')))
          .withContext('the rail')
          .toBeFalse();
        expect(printed(card('About this recipe')))
          .withContext('what the recipe is')
          .toBeFalse();
        // Anything a later prompt adds to the page's columns — an ad, the reviews — prints only if it says so.
        const unmarked = Array.from(el.querySelectorAll('.main > :not(.on-paper)'));
        expect(unmarked.length).toBeGreaterThan(0);
        expect(unmarked.some(printed)).toBeFalse();
      });

      it('says where it came from on paper, the canonical address written out, and not on screen (PC-168)', () => {
        const source = el.querySelector('.source');
        expect(printed(source)).withContext('on screen').toBeFalse();

        off = onPaper();
        expect(printed(source)).withContext('on paper').toBeTrue();
        expect(text(source)).toBe(`From PantryCooks · ${doc.location.origin}/recipes/weeknight-chicken-traybake`);
      });
    });

    it('opens the browser’s print dialog, where Save as PDF is', async () => {
      const el = await open();
      const print = spyOn(doc.defaultView!, 'print');
      const button = el.querySelector<HTMLButtonElement>('pc-page-head button[pcButton]')!;

      expect(text(button)).toBe('Print or save as PDF');
      expect(button.type).toBe('button');
      button.click();
      expect(print).toHaveBeenCalledTimes(1);
    });

    it('says so, rather than drawing an empty list, when a recipe has no ingredients or method yet', async () => {
      page = {
        kind: 'ready',
        recipe: recipe({
          ingredientGroups: [{ id: 'g', heading: null, lines: [] }],
          stepGroups: [{ id: 's', heading: null, steps: [] }],
        }),
        readAt: '2026-12-11T15:30:00Z',
        reviews: null,
        madeIts: null,
        affiliates: [],
        ads: [],
      };
      const el = await open();

      expect(text(el)).toContain('No ingredients are listed for this recipe yet.');
      expect(text(el)).toContain('No method is written for this recipe yet.');
      expect(el.querySelector('ol[pcRuledList], ul[pcRuledList]')).toBeNull();
    });
  });

  describe('scaling servings (RP.2.1)', () => {
    /** The public read scaled to `servings`, as Recipes answers it: each line with the server's `scaled`. */
    const scaledTo = (servings: number, lines: Record<string, unknown>[]) =>
      recipe({
        scaling: {
          servings,
          recipeServings: 4,
          factor: { numerator: servings, denominator: 4 },
          rounding: 'kitchen-v1',
        },
        ingredientGroups: [
          {
            id: 'g1',
            heading: 'For the tray',
            lines: [
              { id: 'l1', text: '8 chicken thighs', structure: null, scaled: lines[0] },
              { id: 'l2', text: '2 peppers', structure: null, scaled: lines[1] },
            ],
          },
          {
            id: 'g2',
            heading: 'For the sauce',
            lines: [{ id: 'l3', text: '2 tbsp olive oil', structure: null, scaled: lines[2] }],
          },
        ],
      });

    const scaled = (amount: string, rest: string, notes: string[] = []) => ({
      state: 'scaled',
      amount,
      rest,
      quantity: null,
      unit: null,
      notes,
    });

    const atTwo = scaledTo(2, [
      scaled('4', 'chicken thighs'),
      { state: 'not-scaled', amount: null, rest: null, quantity: null, unit: null, notes: [] },
      scaled('1', 'tbsp olive oil', ['about', 'smallest']),
    ]);
    const atFive = scaledTo(5, [
      scaled('10', 'chicken thighs'),
      scaled('2 1/2', 'peppers', ['about']),
      scaled('2 1/2 tbsp', 'olive oil'),
    ]);

    const lines = (el: HTMLElement) =>
      Array.from(el.querySelectorAll('pc-topic-card')[1].querySelectorAll('ul[pcRuledList] > li')).map(text);
    const count = (el: HTMLElement) => text(el.querySelector('pc-servings-stepper output'));
    const press = (el: HTMLElement, name: 'More servings' | 'Fewer servings') => {
      el.querySelector<HTMLButtonElement>(`pc-servings-stepper button[aria-label="${name}"]`)!.click();
      harness.fixture.detectChanges();
    };
    const settle = async () => {
      for (let i = 0; i < 5; i++) await Promise.resolve();
      await harness.fixture.whenStable();
      harness.fixture.detectChanges();
    };
    const facts = (el: HTMLElement) => Array.from(el.querySelectorAll('dl[layout="across"] [pcFact]')).map(fact);

    beforeEach(
      () =>
        (page = {
          kind: 'ready',
          recipe: recipe(),
          readAt: '2026-12-11T15:30:00Z',
          reviews: null,
          madeIts: null,
          affiliates: [],
          ads: [],
        }),
    );

    it('puts the stepper at the top of the ingredients at the count the recipe serves, and says nothing more', async () => {
      const el = await open();
      const card = el.querySelectorAll('pc-topic-card')[1];

      expect(card.querySelector('pc-servings-stepper')).not.toBeNull();
      expect(count(el)).toBe('4');
      expect(card.querySelector('.scaled-note')).toBeNull();
      expect(lines(el)).toEqual(['8 chicken thighs', '2 peppers', '2 tbsp olive oil']);
      // It counts on screen; on paper the note says which count a copy is for.
      expect(card.querySelector('.servings')!.classList).toContain('screen-only');
      expect(reads).toEqual([]);
    });

    it('draws no stepper for a recipe that does not say how many it serves', async () => {
      page = {
        kind: 'ready',
        recipe: recipe({ yield: { text: 'About 24 cookies', servings: null, batch: null } }),
        readAt: '2026-12-11T15:30:00Z',
        reviews: null,
        madeIts: null,
        affiliates: [],
        ads: [],
      };
      const el = await open();

      expect(el.querySelector('pc-servings-stepper')).toBeNull();
    });

    it('asks the server for the new count and keeps the amounts on screen until they arrive', async () => {
      const el = await open();

      press(el, 'More servings');

      expect(reads.map((read) => [read.slug, read.servings])).toEqual([['weeknight-chicken-traybake', 5]]);
      expect(count(el)).toBe('5');
      expect(lines(el)).toEqual(['8 chicken thighs', '2 peppers', '2 tbsp olive oil']);
      expect(el.querySelector('pc-sheet.ingredients')!.getAttribute('aria-busy')).toBe('true');

      reads[0].answer({ ok: true, value: atFive });
      await settle();

      expect(lines(el)).toEqual(['10 chicken thighs', 'about 2 1/2 peppers', '2 1/2 tbsp olive oil']);
      expect(el.querySelector('pc-topic-card pc-check-row .quantity')).not.toBeNull();
      expect(el.querySelector('pc-sheet.ingredients')!.getAttribute('aria-busy')).toBeNull();
      expect(text(el.querySelector('.scaled-note'))).toBe(
        'Scaled from 4 to 5 servings. Amounts are rounded to kitchen measures; the method’s amounts, times and pan size are as written.',
      );
      expect(TestBed.inject(Router).url).toBe('/recipes/weeknight-chicken-traybake?servings=5');
    });

    it('shows the count on screen in the facts, and leaves out the author’s wording for another count', async () => {
      const el = await open();
      press(el, 'More servings');
      reads[0].answer({ ok: true, value: atFive });
      await settle();

      expect(facts(el)).toEqual(['Prep 15 min', 'Cook 45 min', 'Total 1 hr', 'Serves 5', 'Level Easy']);
    });

    it('says what the server noted about a line, and which lines it did not scale', async () => {
      const el = await open();
      press(el, 'Fewer servings');
      press(el, 'Fewer servings');
      reads[1].answer({ ok: true, value: atTwo });
      await settle();

      expect(lines(el)).toEqual([
        '4 chicken thighs',
        '2 peppers (not scaled: adjust it for 2 servings)',
        'about 1 tbsp olive oil (rounded up to the smallest measure)',
      ]);
    });

    it('drops an answer that arrives after a later press', async () => {
      const el = await open();
      press(el, 'Fewer servings');
      press(el, 'Fewer servings');

      reads[1].answer({ ok: true, value: atTwo });
      await settle();
      reads[0].answer({
        ok: true,
        value: scaledTo(3, [
          scaled('6', 'chicken thighs'),
          scaled('1 1/2', 'peppers'),
          scaled('1 1/2 tbsp', 'olive oil'),
        ]),
      });
      await settle();

      expect(count(el)).toBe('2');
      expect(lines(el)[0]).toBe('4 chicken thighs');
    });

    it('puts the count back and says so when the server does not answer, keeping the amounts it had', async () => {
      const el = await open();
      press(el, 'More servings');
      reads[0].answer({ ok: false, problem: NO_ANSWER });
      await settle();

      expect(count(el)).toBe('4');
      expect(lines(el)).toEqual(['8 chicken thighs', '2 peppers', '2 tbsp olive oil']);
      const notice = el.querySelector('.lists pc-notice')!;
      expect(notice.getAttribute('role')).toBe('alert');
      expect(text(notice)).toContain('They’re shown for 4 servings in US units');
      expect(TestBed.inject(Router).url).toBe('/recipes/weeknight-chicken-traybake');

      // The next press tries again, and the notice goes.
      press(el, 'More servings');
      expect(el.querySelector('.lists pc-notice')).toBeNull();
    });

    it('goes back to the author’s text, and drops the count from the address, at the recipe’s own count', async () => {
      const el = await open();
      press(el, 'More servings');
      reads[0].answer({ ok: true, value: atFive });
      await settle();

      press(el, 'Fewer servings');
      // The recipe's own count is asked for too, so no press counts as another view of the page (PC-232).
      expect(reads[1].servings).toBe(4);
      reads[1].answer({
        ok: true,
        value: recipe({
          scaling: { servings: 4, recipeServings: 4, factor: { numerator: 1, denominator: 1 }, rounding: 'kitchen-v1' },
        }),
      });
      await settle();

      expect(lines(el)).toEqual(['8 chicken thighs', '2 peppers', '2 tbsp olive oil']);
      expect(el.querySelector('.scaled-note')).toBeNull();
      expect(TestBed.inject(Router).url).toBe('/recipes/weeknight-chicken-traybake');
    });

    it('opens scaled when the server read it scaled, and keeps the head and the method as written', async () => {
      page = {
        kind: 'ready',
        recipe: atFive,
        readAt: '2026-12-11T15:30:00Z',
        reviews: null,
        madeIts: null,
        affiliates: [],
        ads: [],
      };
      const el = await open('/recipes/weeknight-chicken-traybake?servings=5');

      expect(count(el)).toBe('5');
      expect(lines(el)[0]).toBe('10 chicken thighs');
      expect(text(el.querySelector('h1'))).toBe('Weeknight Chicken Traybake');
      // The structured data is the recipe as its author wrote it, at any count.
      const data = JSON.parse(structuredData()!.textContent!);
      expect(data.recipeIngredient).toEqual(['8 chicken thighs', '2 peppers', '2 tbsp olive oil']);
      expect(doc.head.querySelector('link[rel="canonical"]')!.getAttribute('href')).not.toContain('servings');
    });
  });

  describe('cooking from the page (RP.2.3, RP.2.4, RP.2.5)', () => {
    beforeEach(() => {
      sessionStorage.clear();
      page = {
        kind: 'ready',
        recipe: recipe(),
        readAt: '2026-12-11T15:30:00Z',
        reviews: null,
        madeIts: null,
        affiliates: [],
        ads: [],
      };
    });

    afterEach(() => {
      for (const timer of TestBed.inject(StepTimers).timers()) TestBed.inject(StepTimers).reset(timer.key);
      sessionStorage.clear();
    });

    const rows = (el: HTMLElement) => Array.from(el.querySelectorAll<HTMLElement>('pc-topic-card pc-check-row'));

    it('lists each ingredient as a line to tick off, kept for the tab and cleared at a press', async () => {
      const el = await open();
      expect(rows(el).map(text)).toEqual(['8 chicken thighs', '2 peppers', '2 tbsp olive oil']);
      expect(el.querySelector('.clear-checks')).toBeNull();

      rows(el)[1].querySelector('input')!.click();
      harness.fixture.detectChanges();
      expect(rows(el)[1].hasAttribute('data-checked')).toBeTrue();
      expect(JSON.parse(sessionStorage.getItem(`pc-checked:${page.kind === 'ready' ? page.recipe.id : ''}`)!)).toEqual([
        'l2',
      ]);

      el.querySelector<HTMLButtonElement>('.clear-checks button')!.click();
      harness.fixture.detectChanges();
      expect(rows(el).some((row) => row.hasAttribute('data-checked'))).toBeFalse();
      expect(el.querySelector('.clear-checks')).toBeNull();
    });

    it('brings the tab’s checks back after it loads, and the server never sees them', async () => {
      sessionStorage.setItem('pc-checked:0193a6c0-0000-7000-8000-00000000aaaa', JSON.stringify(['l1', 'l3']));
      const el = await open();
      await harness.fixture.whenStable();
      harness.fixture.detectChanges();

      expect(rows(el).map((row) => row.hasAttribute('data-checked'))).toEqual([true, false, true]);
    });

    it('reads another recipe’s checks when an in-app link opens it, and never writes over them', async () => {
      sessionStorage.setItem('pc-checked:other', JSON.stringify(['l3']));
      const el = await open();
      await harness.fixture.whenStable();

      const before = harness.routeDebugElement!.componentInstance;
      page = {
        kind: 'ready',
        recipe: recipe({ id: 'other', slug: 'other-recipe' }),
        readAt: '2026-12-11T15:30:00Z',
        reviews: null,
        madeIts: null,
        affiliates: [],
        ads: [],
      };
      await harness.navigateByUrl('/recipes/other-recipe');
      harness.fixture.detectChanges();
      // The same page, reused for the new recipe, as the router does: its first-render work does not run again.
      expect(harness.routeDebugElement!.componentInstance).toBe(before);

      expect(rows(el).map((row) => row.hasAttribute('data-checked'))).toEqual([false, false, true]);
      rows(el)[0].querySelector('input')!.click();
      harness.fixture.detectChanges();
      expect(JSON.parse(sessionStorage.getItem('pc-checked:other')!)).toEqual(['l3', 'l1']);
    });

    it('starts a step’s timer, which the tray above the method then holds', async () => {
      const el = await open();
      expect(el.querySelector('pc-timers-tray section')).toBeNull();

      el.querySelector<HTMLButtonElement>('ol pc-timer-button button')!.click();
      harness.fixture.detectChanges();

      const tray = el.querySelector('pc-timers-tray section')!;
      expect(text(tray.querySelector('h2'))).toBe('Timers');
      expect(text(tray.querySelector('.which'))).toBe('Step 2');
      expect(text(tray.querySelector('pc-timer-button .words'))).toBe('Pause · 45:00 left');
    });

    it('opens cook mode as the page’s primary action, at the count and in the system on screen', async () => {
      const el = await open();
      const cook = Array.from(el.querySelectorAll<HTMLAnchorElement>('pc-page-head a')).find(
        (link) => text(link) === 'Start cook mode',
      )!;
      expect(cook.getAttribute('href')).toBe('/recipes/weeknight-chicken-traybake/cook');
      expect(cook.getAttribute('variant')).toBe('primary');
    });
  });

  describe('measuring systems (RP.2.2)', () => {
    const scaled = (amount: string, rest: string, notes: string[] = []) => ({
      state: 'scaled',
      amount,
      rest,
      quantity: null,
      unit: null,
      notes,
    });
    const notConverted = { state: 'not-scaled', amount: null, rest: null, quantity: null, unit: null, notes: [] };

    /** The public read in `asked`, as Recipes answers it: each line with the server's `scaled`, or null when as written. */
    const shownIn = (
      asked: 'us' | 'metric',
      lines: (Record<string, unknown> | null)[],
      servings: number | null = null,
    ) =>
      recipe({
        units: { written: 'us', asked, conversions: 'units-v1' },
        scaling:
          servings === null
            ? null
            : { servings, recipeServings: 4, factor: { numerator: servings, denominator: 4 }, rounding: 'kitchen-v2' },
        ingredientGroups: [
          {
            id: 'g1',
            heading: 'For the tray',
            lines: [
              { id: 'l1', text: '8 chicken thighs', structure: null, scaled: lines[0] },
              { id: 'l2', text: '2 peppers', structure: null, scaled: lines[1] },
            ],
          },
          {
            id: 'g2',
            heading: 'For the sauce',
            lines: [{ id: 'l3', text: '1 cup almond flour', structure: null, scaled: lines[2] }],
          },
        ],
      });

    const inMetric = shownIn('metric', [null, notConverted, scaled('235 ml', 'almond flour', ['no-weight'])]);

    const lines = (el: HTMLElement) =>
      Array.from(el.querySelectorAll('pc-topic-card')[1].querySelectorAll('ul[pcRuledList] > li')).map(text);
    const pressed = (el: HTMLElement) =>
      Array.from(el.querySelectorAll('pc-segmented button[aria-pressed="true"]')).map(text);
    const choose = (el: HTMLElement, label: 'US' | 'Metric') => {
      Array.from(el.querySelectorAll<HTMLButtonElement>('pc-segmented button'))
        .find((button) => text(button) === label)!
        .click();
      harness.fixture.detectChanges();
    };
    const settle = async () => {
      for (let i = 0; i < 5; i++) await Promise.resolve();
      await harness.fixture.whenStable();
      harness.fixture.detectChanges();
    };

    beforeEach(
      () =>
        (page = {
          kind: 'ready',
          recipe: recipe(),
          readAt: '2026-12-11T15:30:00Z',
          reviews: null,
          madeIts: null,
          affiliates: [],
          ads: [],
        }),
    );

    it('starts on the system the recipe is written in, beside the stepper, and asks for nothing', async () => {
      const el = await open();
      await settle();

      const row = el.querySelectorAll('pc-topic-card')[1].querySelector('.servings')!;
      expect(row.querySelector('pc-servings-stepper')).not.toBeNull();
      expect(
        row.querySelector('pc-segmented')!.querySelector('[role="group"]')?.getAttribute('aria-label') ?? 'Units',
      ).toBe('Units');
      expect(pressed(el)).toEqual(['US']);
      expect(reads).toEqual([]);
    });

    it('shows the server’s amounts in metric, says how they were converted, and keeps the choice in the address', async () => {
      const el = await open();
      choose(el, 'Metric');

      expect(reads.map((read) => [read.servings, read.units])).toEqual([[4, 'metric']]);
      expect(pressed(el)).toEqual(['Metric']);

      reads[0].answer({ ok: true, value: inMetric });
      await settle();

      expect(lines(el)).toEqual([
        '8 chicken thighs',
        '2 peppers (not converted to metric)',
        '235 ml almond flour (no weight is known for it, so it’s measured by volume)',
      ]);
      expect(text(el.querySelector('.scaled-note'))).toBe(
        'Shown in metric: weighed ingredients in grams, the rest in millilitres, and small amounts in teaspoons and tablespoons. Amounts are rounded to kitchen measures; the method’s amounts, times and pan size are as written.',
      );
      expect(TestBed.inject(Router).url).toBe('/recipes/weeknight-chicken-traybake?units=metric');
    });

    it('goes back to the author’s text, and drops the system from the address, at the written system', async () => {
      const el = await open();
      choose(el, 'Metric');
      reads[0].answer({ ok: true, value: inMetric });
      await settle();

      choose(el, 'US');
      expect(reads[1].units).toBe('us');
      reads[1].answer({ ok: true, value: shownIn('us', [null, null, null]) });
      await settle();

      expect(lines(el)).toEqual(['8 chicken thighs', '2 peppers', '1 cup almond flour']);
      expect(el.querySelector('.scaled-note')).toBeNull();
      expect(TestBed.inject(Router).url).toBe('/recipes/weeknight-chicken-traybake');
    });

    it('converts at the count on the stepper, and says both', async () => {
      const el = await open();
      el.querySelector<HTMLButtonElement>('pc-servings-stepper button[aria-label="More servings"]')!.click();
      harness.fixture.detectChanges();
      reads[0].answer({
        ok: true,
        value: shownIn(
          'us',
          [scaled('10', 'chicken thighs'), scaled('2 1/2', 'peppers', ['about']), scaled('1 1/4 cups', 'almond flour')],
          5,
        ),
      });
      await settle();

      choose(el, 'Metric');
      expect(reads[1].servings).toBe(5);
      reads[1].answer({
        ok: true,
        value: shownIn(
          'metric',
          [
            scaled('10', 'chicken thighs'),
            scaled('2 1/2', 'peppers', ['about']),
            scaled('295 ml', 'almond flour', ['no-weight']),
          ],
          5,
        ),
      });
      await settle();

      expect(text(el.querySelector('.scaled-note'))).toContain('Scaled from 4 to 5 servings. Shown in metric');
      expect(TestBed.inject(Router).url).toBe('/recipes/weeknight-chicken-traybake?servings=5&units=metric');
    });

    it('offers the toggle for a recipe with no serving count, and converts it as written', async () => {
      page = {
        kind: 'ready',
        recipe: recipe({ yield: { text: 'About 24 cookies', servings: null, batch: null } }),
        readAt: '2026-12-11T15:30:00Z',
        reviews: null,
        madeIts: null,
        affiliates: [],
        ads: [],
      };
      const el = await open();

      expect(el.querySelector('pc-servings-stepper')).toBeNull();
      choose(el, 'Metric');

      expect(reads.map((read) => [read.servings, read.units])).toEqual([[null, 'metric']]);
    });

    it('puts the toggle back and says so when the server does not answer', async () => {
      const el = await open();
      choose(el, 'Metric');
      reads[0].answer({ ok: false, problem: NO_ANSWER });
      await settle();

      expect(pressed(el)).toEqual(['US']);
      expect(text(el.querySelector('.lists pc-notice'))).toContain('in US units');
      expect(lines(el)).toEqual(['8 chicken thighs', '2 peppers', '2 tbsp olive oil']);
    });

    it('switches a signed-in cook who prefers metric once the page has loaded, without touching the address', async () => {
      startSession = { status: 'signed-in', displayName: 'Ada' };
      preferredUnits = 'metric';
      const el = await open();
      await settle();

      expect(reads.map((read) => [read.servings, read.units])).toEqual([[4, 'metric']]);
      reads[0].answer({ ok: true, value: inMetric });
      await settle();

      expect(pressed(el)).toEqual(['Metric']);
      expect(TestBed.inject(Router).url).toBe('/recipes/weeknight-chicken-traybake');
    });

    it('leaves a signed-in cook on the system the address chose, and a visitor on the written one', async () => {
      startSession = { status: 'signed-in', displayName: 'Ada' };
      preferredUnits = 'metric';
      page = {
        kind: 'ready',
        recipe: shownIn('us', [null, null, null]),
        readAt: '2026-12-11T15:30:00Z',
        reviews: null,
        madeIts: null,
        affiliates: [],
        ads: [],
      };
      await open('/recipes/weeknight-chicken-traybake?units=us');
      await settle();
      expect(reads).toEqual([]);

      harness.fixture.destroy();
      TestBed.resetTestingModule();
      startSession = { status: 'signed-out' };
      page = {
        kind: 'ready',
        recipe: recipe(),
        readAt: '2026-12-11T15:30:00Z',
        reviews: null,
        madeIts: null,
        affiliates: [],
        ads: [],
      };
      await open();
      await settle();
      expect(reads).toEqual([]);
    });
  });

  it('says a recipe that is not public cannot be found, and keeps it out of the index', async () => {
    page = { kind: 'not-found' };
    const el = await open('/recipes/a-draft');

    expect(el.querySelectorAll('h1').length).toBe(1);
    expect(text(el.querySelector('h1'))).toBe('We can’t find that recipe');
    expect(el.querySelector('.layout')).toBeNull();
    // Nothing to print, so no button to print it and no address to print.
    expect(el.querySelector('button')).toBeNull();
    expect(el.querySelector('.source')).toBeNull();
    expect(doc.head.querySelector('meta[name="robots"]')!.getAttribute('content')).toBe('noindex');
    expect(structuredData()).toBeNull();
    expect(doc.head.querySelector('link[rel="canonical"]')).toBeNull();
  });

  it('says a recipe it could not load could not be loaded, with a way to try again', async () => {
    page = { kind: 'unavailable' };
    const el = await open('/recipes/weeknight-chicken-traybake');

    expect(text(el.querySelector('h1'))).toBe('This recipe can’t be shown right now');
    // Server-rendered and there from the start: the heading says it, and no live region announces it again.
    expect(el.querySelector('pc-notice')!.getAttribute('role')).toBeNull();
    expect(el.querySelector('a[pcButton]')!.getAttribute('href')).toBe('/recipes/weeknight-chicken-traybake');
    expect(doc.head.querySelector('meta[name="robots"]')!.getAttribute('content')).toBe('noindex');
  });
});
