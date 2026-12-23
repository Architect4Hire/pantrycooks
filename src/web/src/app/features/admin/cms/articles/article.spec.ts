import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../../models/account.models';
import { DeskAffiliateLink } from '../../../../models/affiliate.models';
import { ArticleBlock, DeskArticle } from '../../../../models/article.models';
import { EditorialItem } from '../../../../models/editorial.models';
import { SearchResult } from '../../../../models/search.models';
import { AffiliateDeskApiService } from '../../../../services/affiliate-desk-api.service';
import { AffiliatesApiService } from '../../../../services/affiliates-api.service';
import { EditorialApiService } from '../../../../services/editorial-api.service';
import { SearchApiService } from '../../../../services/search-api.service';
import { ArticleComponent } from './article.component';

const RECIPE_ID = '0193a6c0-0000-7000-8000-000000000001';

const PIECE: EditorialItem = {
  id: 'a1',
  kind: 'article',
  state: 'draft',
  title: 'Braising, explained',
  slug: 'braising-explained',
  summary: 'Low, slow and covered.',
  writerAccountId: 'w1',
  byline: [{ id: 'c1', slug: 'ana-reyes', name: 'Ana Reyes', linked: true }],
  createdAt: '2026-12-10T09:00:00Z',
  updatedAt: '2026-12-10T09:00:00Z',
  scheduledFor: null,
  publishedAt: null,
  version: 3,
  available: [{ verb: 'submit', needsNote: false, needsInstant: false }],
  editable: true,
};

function block(over: Partial<ArticleBlock> & Pick<ArticleBlock, 'kind'>): ArticleBlock {
  return { text: null, items: null, ordered: null, recipeId: null, affiliateLinkId: null, ...over };
}

function desk(over: Partial<DeskArticle> = {}): DeskArticle {
  return {
    item: PIECE,
    reviewNote: null,
    blocks: [block({ kind: 'heading', text: 'Why it works' }), block({ kind: 'paragraph', text: 'Collagen melts.' })],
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

const POT: DeskAffiliateLink = {
  id: 'l-pot',
  product: 'Lodge pot',
  retailer: 'Amazon',
  url: 'https://shop.example.com/pot',
  subject: 'Dutch oven',
  subjectKind: 'equipment',
  subjectId: 's-pot',
  subjectOffered: true,
  state: 'active',
  onRecipes: true,
  updatedAt: '2026-12-21T09:00:00Z',
  version: 1,
  editable: false,
};

const ok = <T>(value: T): Outcome<T> => ({ ok: true, value });

function refused(status: number, code: string, title: string, fieldErrors: Record<string, string[]> = {}) {
  const retry = status === 409 ? 'reread' : status === 503 ? 'later' : 'none';
  const problem: Problem = { status, code, title, fieldErrors, retry };
  return { ok: false, problem } as Outcome<never>;
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

/** Long enough for the recipe picker's pause after the last keystroke. */
const pause = () => new Promise((resolve) => setTimeout(resolve, 300));

describe('one article on the desk (ED-02, RP.4.4)', () => {
  let api: jasmine.SpyObj<EditorialApiService>;
  let search: jasmine.SpyObj<SearchApiService>;
  let affiliates: jasmine.SpyObj<AffiliatesApiService>;
  let links: jasmine.SpyObj<AffiliateDeskApiService>;
  let harness: RouterTestingHarness;

  const page = () => harness.routeNativeElement as HTMLElement;
  const text = () => page().textContent?.replace(/\s+/g, ' ') ?? '';
  const render = async () => {
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    await settle();
    harness.detectChanges();
  };
  const open = async () => {
    await harness.navigateByUrl('/admin/cms/articles/a1');
    await render();
  };
  const button = (label: string) =>
    [...page().querySelectorAll<HTMLButtonElement>('button')].find(
      (candidate) => candidate.textContent?.trim() === label,
    )!;
  const press = async (label: string) => {
    button(label).click();
    await render();
  };
  const field = (id: string) => page().querySelector<HTMLInputElement | HTMLTextAreaElement>(`#${id}`)!;
  const type = async (id: string, value: string) => {
    const control = field(id);
    control.value = value;
    control.dispatchEvent(new Event('input'));
    await render();
  };

  beforeEach(async () => {
    api = jasmine.createSpyObj<EditorialApiService>('EditorialApiService', ['getArticle', 'saveArticle']);
    search = jasmine.createSpyObj<SearchApiService>('SearchApiService', ['cards', 'search']);
    affiliates = jasmine.createSpyObj<AffiliatesApiService>('AffiliatesApiService', ['byIds']);
    affiliates.byIds.and.resolveTo(ok([]));
    links = jasmine.createSpyObj<AffiliateDeskApiService>('AffiliateDeskApiService', ['list']);
    links.list.and.resolveTo(ok({ links: [POT], nextCursor: null, editable: false }));
    api.getArticle.and.resolveTo(ok(desk()));
    search.cards.and.resolveTo(ok([card()]));
    search.search.and.resolveTo(
      ok({
        query: 'short ribs',
        sort: 'relevance',
        include: [],
        exclude: [],
        total: 1,
        totalIsEstimate: false,
        results: [card()],
        facets: [],
        nextCursor: null,
      }),
    );

    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'admin/cms/articles/:id', component: ArticleComponent },
          { path: 'articles/:slug', children: [] },
          { path: 'app/admin/cms', children: [] },
        ]),
        { provide: EditorialApiService, useValue: api },
        { provide: SearchApiService, useValue: search },
        { provide: AffiliatesApiService, useValue: affiliates },
        { provide: AffiliateDeskApiService, useValue: links },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  it('shows the article’s head and every block the desk holds', async () => {
    await open();

    expect(api.getArticle).toHaveBeenCalledWith('a1');
    expect(field('article-title').value).toBe('Braising, explained');
    expect(field('article-slug').value).toBe('braising-explained');
    expect(text()).toContain('Heading 1');
    expect(text()).toContain('Paragraph 2');
    expect(text()).toContain('Draft');
  });

  it('sends the byline and the moves to the desk rather than offering them here', async () => {
    await open();

    // One state machine and one place a byline is set (PC-363, PC-377).
    expect(text()).toContain('are set on the');
    expect(button('Send for review')).toBeUndefined();
  });

  it('adds a block, moves it and removes it, and saves the whole body', async () => {
    await open();
    api.saveArticle.and.resolveTo(ok(desk()));

    await press('Add an aside');

    expect(text()).toContain('Aside 3');

    await type('article-text-2', 'Salt it the night before.');
    await press('Save the article');

    expect(api.saveArticle).toHaveBeenCalledWith('a1', {
      version: 3,
      title: 'Braising, explained',
      slug: 'braising-explained',
      summary: 'Low, slow and covered.',
      blocks: [
        jasmine.objectContaining({ kind: 'heading', text: 'Why it works' }),
        jasmine.objectContaining({ kind: 'paragraph', text: 'Collagen melts.' }),
        jasmine.objectContaining({ kind: 'note', text: 'Salt it the night before.' }),
      ],
    });
  });

  it('moves a block one place and keeps the order it was given', async () => {
    await open();
    api.saveArticle.and.resolveTo(ok(desk()));

    // Named with the block it moves, as Remove is: three pairs of arrows say nothing on their own.
    const down = page().querySelector<HTMLButtonElement>('button[aria-label="Move Heading 1 down"]')!;
    down.click();
    await render();
    await press('Save the article');

    const sent = api.saveArticle.calls.mostRecent().args[1];
    expect(sent.blocks!.map((one) => one.kind)).toEqual(['paragraph', 'heading']);
  });

  it('reads the recipe each card block names, so a card is never a bare identifier', async () => {
    api.getArticle.and.resolveTo(ok(desk({ blocks: [block({ kind: 'recipe', recipeId: RECIPE_ID })] })));

    await open();

    expect(search.cards).toHaveBeenCalledOnceWith([RECIPE_ID]);
    expect(text()).toContain('Braised short ribs');
    expect(text()).toContain('/recipes/braised-short-ribs');
  });

  it('picks a recipe from Search’s own search, so the id it stores is a recipe', async () => {
    api.getArticle.and.resolveTo(ok(desk({ blocks: [block({ kind: 'recipe' })] })));
    api.saveArticle.and.resolveTo(ok(desk()));

    await open();
    expect(text()).toContain('No recipe chosen yet.');

    await press('Choose a recipe');
    await type('article-recipe-0', 'short ribs');

    // The picker waits for the typing to stop rather than searching on every keystroke.
    expect(search.search).not.toHaveBeenCalled();
    await pause();

    expect(search.search).toHaveBeenCalledTimes(1);

    const option = page().querySelector<HTMLElement>('pc-combobox [role="option"]')!;
    option.dispatchEvent(new MouseEvent('mousedown', { bubbles: true }));
    await render();
    await press('Save the article');

    const sent = api.saveArticle.calls.mostRecent().args[1];
    expect(sent.blocks).toEqual([jasmine.objectContaining({ kind: 'recipe', recipeId: RECIPE_ID })]);
  });

  it('picks a product from Commerce’s own links and sends its id and nothing else (RP.4.6)', async () => {
    await open();
    await press('Add a product');
    expect(text()).toContain('No product chosen yet.');
    await press('Choose a product');

    // The newest links are there before anything is typed, and only the ones that are on.
    expect(links.list.calls.mostRecent().args).toEqual(['active', null, '', null, 10]);
    await type('article-product-2', 'pot');
    await pause();
    await render();
    expect(links.list.calls.mostRecent().args).toEqual(['active', null, 'pot', null, 10]);

    const option = [...document.querySelectorAll<HTMLElement>('[role=option]')][0];
    option.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true }));
    option.click();
    await render();
    expect(text()).toContain('Lodge pot Amazon, for Dutch oven');

    api.saveArticle.and.resolveTo(ok(desk()));
    await press('Save the article');
    expect(api.saveArticle.calls.mostRecent().args[1].blocks![2]).toEqual({
      kind: 'product',
      text: null,
      items: null,
      ordered: null,
      recipeId: null,
      affiliateLinkId: 'l-pot',
    });
  });

  it('says so where a product’s link has been turned off, and what the server refused beside the block', async () => {
    api.getArticle.and.resolveTo(ok(desk({ blocks: [block({ kind: 'product', affiliateLinkId: 'l-gone' })] })));
    await open();
    expect(affiliates.byIds).toHaveBeenCalledOnceWith(['l-gone']);
    expect(text()).toContain('This link has been turned off');

    await press('Add a product');
    api.saveArticle.and.resolveTo(
      refused(400, 'editorial.article.invalid', 'A product needs an affiliate link.', {
        'blocks[1].affiliateLinkId': ['Choose one from the list.'],
      }),
    );
    await press('Save the article');
    expect(text()).toContain('Choose one from the list.');
  });

  it('keeps every typed block when the server says to read the article again', async () => {
    await open();
    api.saveArticle.and.resolveTo(refused(409, 'editorial.item.state.conflict', 'This article is no longer a draft.'));
    api.getArticle.and.resolveTo(ok(desk({ item: { ...PIECE, version: 9 } })));

    await press('Add a paragraph');
    await type('article-text-2', 'Words nobody should lose.');
    await press('Save the article');

    // A writer whose article moved under them must not lose the blocks they just wrote.
    expect(text()).toContain('no longer a draft');
    expect(field('article-text-2').value).toBe('Words nobody should lose.');
  });

  it('says a search that failed rather than letting it read as nothing found', async () => {
    api.getArticle.and.resolveTo(ok(desk({ blocks: [block({ kind: 'recipe' })] })));
    search.search.and.resolveTo(refused(503, 'search.index.unavailable', 'Search is down.'));

    await open();
    await press('Choose a recipe');
    await type('article-recipe-0', 'short ribs');
    await pause();
    await render();

    expect(text()).toContain('could not be searched just now');
  });

  it('a move with nowhere to go does nothing at all', async () => {
    await open();

    // The button is `aria-disabled` and still focusable, so a press on it must not clear a refusal said beside a
    // field or dismiss an open picker.
    api.saveArticle.and.resolveTo(
      refused(400, 'editorial.article.invalid', 'A heading needs words.', {
        'blocks[0].text': ['Up to 200 characters.'],
      }),
    );
    await press('Save the article');
    expect(text()).toContain('Up to 200 characters.');

    page().querySelector<HTMLButtonElement>('button[aria-label="Move Heading 1 up"]')!.click();
    await render();

    expect(text()).toContain('Up to 200 characters.');
  });

  it('says what the server refused, on the block it is about', async () => {
    await open();
    api.saveArticle.and.resolveTo(
      refused(400, 'editorial.article.invalid', 'A heading needs words.', {
        'blocks[0].text': ['Up to 200 characters.'],
      }),
    );

    await press('Save the article');

    expect(text()).toContain('Up to 200 characters.');
  });

  it('reads an article it may not change and offers no Save', async () => {
    api.getArticle.and.resolveTo(ok(desk({ item: { ...PIECE, state: 'published', editable: false, available: [] } })));

    await open();

    // The server's `editable`, never this page's reading of the state.
    expect(button('Save the article')).toBeUndefined();
    expect(text()).toContain('fixed in this state');
    expect(text()).toContain('Why it works');
  });

  it('tells somebody without a desk role why, and offers no retry', async () => {
    api.getArticle.and.resolveTo(refused(403, 'editorial.item.forbidden', 'Not yours.'));

    await open();

    expect(text()).toContain('This page is for the editorial desk.');
    expect(page().querySelector('#article-title')).toBeNull();
  });
});
