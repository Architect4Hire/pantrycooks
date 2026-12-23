import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER } from '../../models/account.models';
import { ArticleBlock, PublicArticle } from '../../models/article.models';
import { SearchResult } from '../../models/search.models';
import { AffiliateLink } from '../../models/affiliate.models';
import { AdsApiService } from '../../services/ads-api.service';
import { AffiliatesApiService } from '../../services/affiliates-api.service';
import { ArticlesApiService } from '../../services/articles-api.service';
import { SearchApiService } from '../../services/search-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { ArticlePageComponent } from './article-page.component';
import { articlePageResolver } from './article-page.resolver';

const RECIPE_ID = '0193a6c0-0000-7000-8000-000000000001';

const OTHER_ID = '0193a6c0-0000-7000-8000-000000000002';

function block(over: Partial<ArticleBlock> & Pick<ArticleBlock, 'kind'>): ArticleBlock {
  return { text: null, items: null, ordered: null, recipeId: null, affiliateLinkId: null, ...over };
}

function article(over: Partial<PublicArticle> = {}): PublicArticle {
  return {
    slug: 'braising-explained',
    title: 'Braising, explained',
    summary: 'Low, slow and covered.',
    byline: [{ id: 'c1', slug: 'ana-reyes', name: 'Ana Reyes', linked: true }],
    blocks: [
      block({ kind: 'heading', text: 'Why it works' }),
      block({ kind: 'paragraph', text: 'Collagen melts at a temperature water never leaves.' }),
      block({ kind: 'list', items: ['A heavy pot', 'A tight lid'], ordered: false }),
      block({ kind: 'recipe', recipeId: RECIPE_ID }),
      block({ kind: 'note', text: 'Salt it the night before.' }),
    ],
    publishedAt: '2026-12-11T09:00:00Z',
    updatedAt: '2026-12-12T09:00:00Z',
    ...over,
  };
}

function card(over: Partial<SearchResult> = {}): SearchResult {
  return {
    id: RECIPE_ID,
    slug: 'braised-short-ribs',
    title: 'Braised short ribs',
    summary: null,
    byline: 'PantryCooks editors',
    tested: true,
    totalMinutes: 210,
    difficulty: 'medium',
    picture: null,
    rating: 4.5,
    ratingCount: 12,
    ...over,
  };
}

const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

/** Nobody is signed in: a public page's personal panels say nothing, and the recipe box asks nothing. */
const signedOut: SessionState = { status: 'signed-out' };

describe('An article’s public page (ED-02, RP.4.4)', () => {
  let api: jasmine.SpyObj<ArticlesApiService>;
  let search: jasmine.SpyObj<SearchApiService>;
  let affiliates: jasmine.SpyObj<AffiliatesApiService>;
  let ads: jasmine.SpyObj<AdsApiService>;
  let harness: RouterTestingHarness;

  beforeEach(() => {
    api = jasmine.createSpyObj<ArticlesApiService>('ArticlesApiService', ['getArticle']);
    search = jasmine.createSpyObj<SearchApiService>('SearchApiService', ['cards', 'search']);
    search.cards.and.resolveTo({ ok: true, value: [card()] });
    affiliates = jasmine.createSpyObj<AffiliatesApiService>('AffiliatesApiService', ['byIds']);
    affiliates.byIds.and.resolveTo({ ok: true, value: [] });
    ads = jasmine.createSpyObj<AdsApiService>('AdsApiService', ['slots']);
    ads.slots.and.resolveTo({ ok: true, value: [] });
  });

  afterEach(() => harness?.fixture.destroy());

  async function open(slug = 'braising-explained'): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([
          {
            path: 'articles/:slug',
            resolve: { article: articlePageResolver },
            component: ArticlePageComponent,
          },
          { path: 'recipes/:slug', children: [] },
          { path: 'contributors/:slug', children: [] },
        ]),
        { provide: ArticlesApiService, useValue: api },
        { provide: SearchApiService, useValue: search },
        { provide: AffiliatesApiService, useValue: affiliates },
        { provide: AdsApiService, useValue: ads },
        { provide: SessionService, useValue: { session: () => signedOut, ensureChecked: () => Promise.resolve() } },
      ],
    });

    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(`/articles/${slug}`);
    harness.fixture.detectChanges();
    return harness.routeNativeElement!;
  }

  const pot = (id: string, product: string): AffiliateLink => ({
    id,
    product,
    retailer: 'A shop',
    url: `https://shop.example.com/${id}`,
    subject: 'Dutch oven',
  });

  it('draws a run of products as one card under one disclosure, where the writer put them (RP.4.6)', async () => {
    api.getArticle.and.resolveTo({
      ok: true,
      value: article({
        blocks: [
          block({ kind: 'paragraph', text: 'The pot matters most.' }),
          block({ kind: 'product', affiliateLinkId: 'a' }),
          block({ kind: 'product', affiliateLinkId: 'gone' }),
          block({ kind: 'product', affiliateLinkId: 'b' }),
          block({ kind: 'paragraph', text: 'Sear in two batches.' }),
          block({ kind: 'product', affiliateLinkId: 'a' }),
        ],
      }),
    });
    affiliates.byIds.and.resolveTo({ ok: true, value: [pot('b', 'Second pot'), pot('a', 'First pot')] });

    const page = await open();
    const order = [...page.querySelectorAll('.block-prose, pc-affiliate-links')].map((el) => el.tagName);
    const cards = [...page.querySelectorAll('pc-affiliate-links')];

    // One read for the article, each link once; the one that is off is simply not in the answer.
    expect(affiliates.byIds).toHaveBeenCalledOnceWith(['a', 'gone', 'b']);
    expect(order).toEqual(['P', 'PC-AFFILIATE-LINKS', 'P', 'PC-AFFILIATE-LINKS']);
    expect([...cards[0].querySelectorAll('a')].map((link) => link.getAttribute('href'))).toEqual([
      'https://shop.example.com/a',
      'https://shop.example.com/b',
    ]);
    expect(cards.every((one) => one.querySelectorAll('.disclosure').length === 1)).toBeTrue();
    expect(text(cards[1])).toContain('through this link');
  });

  it('draws the article without its products when Commerce did not answer or they are all off (RP.4.6)', async () => {
    api.getArticle.and.resolveTo({
      ok: true,
      value: article({
        blocks: [block({ kind: 'paragraph', text: 'Prose.' }), block({ kind: 'product', affiliateLinkId: 'a' })],
      }),
    });
    affiliates.byIds.and.resolveTo({ ok: false, problem: NO_ANSWER });

    const page = await open();
    expect(text(page.querySelector('.block-prose'))).toBe('Prose.');
    expect(page.querySelector('pc-affiliate-links')).toBeNull();
    expect(text(page)).not.toContain('commission');
  });

  it('puts its one ad after the last block, and none where Commerce did not answer (MN-01, RP.4.7)', async () => {
    api.getArticle.and.resolveTo({ ok: true, value: article() });
    ads.slots.and.resolveTo({
      ok: true,
      value: [{ key: 'article-end', frameUrl: 'https://ads.example.com/f?slot=article-end' }],
    });
    const slots = (await open()).querySelectorAll('pc-ad-slot');
    expect(ads.slots).toHaveBeenCalledOnceWith('article');
    expect(slots.length).toBe(1);
    expect(slots[0].nextElementSibling).toBeNull();
    expect(slots[0].parentElement!.tagName).toBe('ARTICLE');

    harness.fixture.destroy();
    TestBed.resetTestingModule();
    ads.slots.and.resolveTo({ ok: false, problem: NO_ANSWER });
    expect((await open()).querySelector('pc-ad-slot')).toBeNull();
  });

  it('draws every block in the order the desk put them in', async () => {
    api.getArticle.and.resolveTo({ ok: true, value: article() });

    const page = await open();

    expect(text(page.querySelector('h1'))).toBe('Braising, explained');
    expect(text(page.querySelector('h2'))).toBe('Why it works');
    expect(text(page.querySelector('.block-prose'))).toContain('Collagen melts');
    expect([...page.querySelectorAll('.block-list li')].map((item) => text(item))).toEqual([
      'A heavy pot',
      'A tight lid',
    ]);
    expect(text(page)).toContain('Salt it the night before.');
  });

  it('reads every embedded card from Search in one request and draws the recipe’s live title and rating', async () => {
    api.getArticle.and.resolveTo({ ok: true, value: article() });

    const page = await open();

    // The restriction: the article holds the recipe's id, and the card is read when the page renders.
    expect(search.cards).toHaveBeenCalledOnceWith([RECIPE_ID]);
    expect(text(page.querySelector('pc-recipe-card'))).toContain('Braised short ribs');

    const link = [...page.querySelectorAll<HTMLAnchorElement>('pc-recipe-card a')].find((anchor) =>
      anchor.getAttribute('href')?.startsWith('/recipes/'),
    )!;
    expect(link.getAttribute('href')).toBe('/recipes/braised-short-ribs');
  });

  it('asks for each recipe once, however many blocks name it', async () => {
    api.getArticle.and.resolveTo({
      ok: true,
      value: article({
        blocks: [block({ kind: 'recipe', recipeId: RECIPE_ID }), block({ kind: 'recipe', recipeId: RECIPE_ID })],
      }),
    });

    await open();

    expect(search.cards).toHaveBeenCalledOnceWith([RECIPE_ID]);
  });

  it('draws no card for a recipe Search did not answer for, and still draws the prose', async () => {
    api.getArticle.and.resolveTo({
      ok: true,
      value: article({
        blocks: [block({ kind: 'paragraph', text: 'The words stay.' }), block({ kind: 'recipe', recipeId: OTHER_ID })],
      }),
    });
    search.cards.and.resolveTo({ ok: true, value: [] });

    const page = await open();

    // A recipe that has left the public is not in Search's answer, so the page draws no card rather than a gap.
    expect(page.querySelector('pc-recipe-card')).toBeNull();
    expect(text(page)).toContain('The words stay.');
  });

  it('still draws the article when Search did not answer, and says the cards are missing', async () => {
    api.getArticle.and.resolveTo({ ok: true, value: article() });
    search.cards.and.resolveTo({ ok: false, problem: NO_ANSWER });

    const page = await open();

    // Search not answering costs the cards, not the article: the prose, the lists and the headings are Editorial's.
    expect(text(page.querySelector('h1'))).toBe('Braising, explained');
    expect(page.querySelector('pc-recipe-card')).toBeNull();

    // And it is said, rather than reading as an article the desk wrote without any cards in it.
    expect(text(page)).toContain('couldn’t be loaded just now');
  });

  it('puts a run of recipe cards in one grid, so a roundup reads across the columns', async () => {
    api.getArticle.and.resolveTo({
      ok: true,
      value: article({
        blocks: [
          block({ kind: 'paragraph', text: 'Ten to cook this week.' }),
          block({ kind: 'recipe', recipeId: RECIPE_ID }),
          block({ kind: 'recipe', recipeId: OTHER_ID }),
        ],
      }),
    });
    search.cards.and.resolveTo({
      ok: true,
      value: [card(), card({ id: OTHER_ID, slug: 'coq-au-vin', title: 'Coq au vin' })],
    });

    const page = await open();
    const grids = page.querySelectorAll('ul[pcCardGrid]');

    expect(grids.length).toBe(1);
    expect(grids[0].querySelectorAll('pc-recipe-card').length).toBe(2);
  });

  it('draws an aside as the author’s words rather than as a status message', async () => {
    api.getArticle.and.resolveTo({
      ok: true,
      value: article({ blocks: [block({ kind: 'note', text: 'Salt it the night before.' })] }),
    });

    const page = await open();

    // `pc-notice` is one sentence about the thing on screen, with a status glyph, which an author's tip is not.
    expect(text(page.querySelector('aside.block-note'))).toContain('Salt it the night before.');
    expect(page.querySelector('aside.block-note pc-notice')).toBeNull();
  });

  it('links a byline only where that contributor’s page is published', async () => {
    api.getArticle.and.resolveTo({
      ok: true,
      value: article({
        byline: [
          { id: 'c1', slug: 'ana-reyes', name: 'Ana Reyes', linked: true },
          { id: 'c2', slug: 'sam-okafor', name: 'Sam Okafor', linked: false },
        ],
      }),
    });

    const page = await open();
    const byline = page.querySelector('.byline')!;

    expect([...byline.querySelectorAll('a')].map((anchor) => text(anchor))).toEqual(['Ana Reyes']);
    expect(text(byline)).toContain('Sam Okafor');
  });

  it('says there is nothing at an address the desk has not published, and indexes nothing', async () => {
    api.getArticle.and.resolveTo({
      ok: false,
      problem: { status: 404, code: 'editorial.article.not_found', title: 'None.', fieldErrors: {}, retry: 'none' },
    });

    const page = await open('nothing-at-all');

    expect(text(page.querySelector('h1'))).toBe('There is nothing to read at this address');
    expect(document.querySelector('meta[name="robots"]')?.getAttribute('content')).toContain('noindex');
    expect(search.cards).not.toHaveBeenCalled();
  });

  it('says so, with a way to try again, when Editorial did not answer', async () => {
    api.getArticle.and.resolveTo({ ok: false, problem: NO_ANSWER });

    const page = await open();

    expect(text(page.querySelector('h1'))).toBe('This article could not be loaded');
    expect(text(page)).toContain('try again in a moment');
  });

  it('writes the canonical URL and the Article data, with each author linked as the byline is', async () => {
    api.getArticle.and.resolveTo({
      ok: true,
      value: article({
        byline: [
          { id: 'c1', slug: 'ana-reyes', name: 'Ana Reyes', linked: true },
          { id: 'c2', slug: 'sam-okafor', name: 'Sam Okafor', linked: false },
        ],
      }),
    });

    await open();

    const canonical = document.querySelector('link[rel="canonical"]')?.getAttribute('href') ?? '';
    const data = JSON.parse(document.querySelector('script[type="application/ld+json"]')?.textContent ?? '{}');

    expect(canonical).toContain('/articles/braising-explained');
    expect(data['@type']).toBe('Article');
    expect(data['headline']).toBe('Braising, explained');
    expect(data['datePublished']).toBe('2026-12-11T09:00:00Z');
    expect(data['dateModified']).toBe('2026-12-12T09:00:00Z');

    // A crawler is told exactly what a reader is told: a name links where the desk published that page, and not
    // where it has not (ED-09, RP.4.3).
    expect(data['author'].map((one: Record<string, unknown>) => one['name'])).toEqual(['Ana Reyes', 'Sam Okafor']);
    expect(data['author'][0]['url']).toContain('/contributors/ana-reyes');
    expect(data['author'][1]['url']).toBeUndefined();

    // No picture of its own, and none invented (`.claude/rules/media.md`).
    expect(data['image']).toBeUndefined();
  });
});
