import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../../models/account.models';
import {
  AdminTaxonomyTerm,
  TaxonomyTermPage,
  TaxonomyTermSummary,
  decodeAdminTaxonomyTerm,
  decodeTaxonomyTermPage,
} from '../../../../models/taxonomy.models';
import { TaxonomyApiService } from '../../../../services/taxonomy-api.service';
import { TaxonomyComponent } from './taxonomy.component';
import { facetWords, hubAddress } from './taxonomy-words';

const summary = (overrides: Partial<TaxonomyTermSummary> = {}): TaxonomyTermSummary => ({
  id: 't-nordic',
  facet: 'cuisine',
  key: 'nordic',
  name: 'Nordic',
  state: 'active',
  version: 3,
  hasHub: true,
  hasLanding: true,
  mergedInto: null,
  updatedAt: '2026-12-21T09:00:00+00:00',
  ...overrides,
});

const term = (overrides: Partial<AdminTaxonomyTerm> = {}): AdminTaxonomyTerm => ({
  id: 't-nordic',
  facet: 'cuisine',
  key: 'nordic',
  state: 'active',
  version: 3,
  hasHub: true,
  mergedInto: null,
  names: [{ locale: 'en-US', name: 'Nordic' }],
  landing: [{ locale: 'en-US', lede: 'Rye and butter.', body: 'Cold-weather cooking.' }],
  createdAt: '2026-12-20T09:00:00+00:00',
  updatedAt: '2026-12-21T09:00:00+00:00',
  ...overrides,
});

const SCANDI = summary({ id: 't-scandi', key: 'scandinavian', name: 'Scandinavian', version: 7, hasLanding: false });
const WOK = summary({ id: 't-wok', facet: 'equipment', key: 'wok', name: 'Wok', hasHub: false, hasLanding: false });
const GONE = summary({
  id: 't-gone',
  key: 'scandi',
  name: 'Scandi',
  state: 'merged',
  mergedInto: { id: 't-nordic', key: 'nordic', name: 'Nordic' },
});

const page = (items: readonly TaxonomyTermSummary[], nextCursor: string | null = null): Outcome<TaxonomyTermPage> => ({
  ok: true,
  value: { items, nextCursor },
});
const ok = <T>(value: T): Outcome<T> => ({ ok: true, value });
const refused = (problem: Partial<Problem>): Outcome<never> => ({
  ok: false,
  problem: { status: 409, code: 'x', title: 'No.', fieldErrors: {}, retry: 'none', ...problem },
});

describe('the taxonomy contract', () => {
  it('reads a page and a term as Catalog writes them', () => {
    expect(decodeTaxonomyTermPage({ items: [summary(), GONE], nextCursor: null })?.items[1].mergedInto?.key).toBe(
      'nordic',
    );
    expect(decodeAdminTaxonomyTerm(term())?.landing[0].lede).toBe('Rye and butter.');
  });

  it('refuses an answer it cannot trust, rather than drawing part of it', () => {
    expect(decodeTaxonomyTermPage({ items: [{ ...summary(), version: 0 }], nextCursor: null })).toBeNull();
    expect(decodeTaxonomyTermPage({ items: [{ ...summary(), state: 'deleted' }], nextCursor: null })).toBeNull();
    expect(decodeTaxonomyTermPage({ items: [], nextCursor: 4 })).toBeNull();
    expect(decodeAdminTaxonomyTerm({ ...term(), mergedInto: 'nordic' })).toBeNull();
    expect(decodeAdminTaxonomyTerm({ ...term(), landing: [{ locale: 'en-US', lede: 'One.' }] })).toBeNull();
  });

  it('names a kind it has not been taught by its key, and gives a page only to the three that have one', () => {
    expect(facetWords('main-ingredient')).toBe('Main ingredient');
    expect(facetWords('texture')).toBe('texture');
    expect(hubAddress('main-ingredient', 'tofu-tempeh')).toBe('/ingredients/tofu-tempeh');
    expect(hubAddress('equipment', 'wok')).toBeNull();
  });
});

describe('TaxonomyApiService', () => {
  it('asks each route for what it takes', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(TaxonomyApiService);
    const http = TestBed.inject(HttpTestingController);
    const base = '/api/v1/admin/catalog/taxonomy';

    void api.list('cuisine', 'all', ' nor ', 'c1', 11);
    http.expectOne(`${base}?state=all&facet=cuisine&q=nor&cursor=c1&limit=11`);
    void api.list(null, 'active', '', null);
    http.expectOne(`${base}?state=active`);
    void api.merge('a', 2, 'b', 5);
    expect(http.expectOne(`${base}/a/merge`).request.body).toEqual({ version: 2, intoTermId: 'b', intoVersion: 5 });
    void api.retire('a', 2);
    expect(http.expectOne(`${base}/a/retire`).request.body).toEqual({ version: 2 });
    void api.reinstate('a', 3);
    expect(http.expectOne(`${base}/a/reinstate`).request.body).toEqual({ version: 3 });
    http.verify();
  });
});

describe('the taxonomy manager (RP.4.5)', () => {
  let api: jasmine.SpyObj<TaxonomyApiService>;
  let harness: RouterTestingHarness;

  const settle = () => new Promise((resolve) => setTimeout(resolve));
  const render = async () => {
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    await settle();
    harness.detectChanges();
  };

  // The open drawer moves itself to <body>, so the page is looked for in the document.
  const all = <T extends HTMLElement>(selector: string) => [...document.querySelectorAll<T>(selector)];
  const one = <T extends HTMLElement = HTMLInputElement>(selector: string) => document.querySelector<T>(selector)!;
  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';
  const drawer = () => one<HTMLElement>('[role=dialog]');
  const button = (label: string) => all<HTMLButtonElement>('button').find((candidate) => text(candidate) === label)!;
  const click = async (label: string) => {
    button(label).click();
    await render();
  };
  const edit = async (name: string) => {
    one<HTMLButtonElement>(`button[aria-label="Edit ${name}"], button[aria-label="Read ${name}"]`).click();
    await render();
  };
  const type = async (selector: string, value: string) => {
    const field = one<HTMLInputElement | HTMLTextAreaElement>(selector);
    field.value = value;
    field.dispatchEvent(new Event('input'));
    await render();
  };
  const choose = async (selector: string, value: string) => {
    const select = one<HTMLSelectElement>(selector);
    select.value = value;
    select.dispatchEvent(new Event('change'));
    await render();
  };
  /** Types in the merge drawer's box, waits out its pause, and picks the option that says `name`. */
  const pick = async (name: string) => {
    await type('#merge-target', name);
    await new Promise((resolve) => setTimeout(resolve, 300));
    await render();
    const option = all<HTMLElement>('[role=option]').find((candidate) => text(candidate).startsWith(name))!;
    option.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true }));
    option.click();
    await render();
  };

  beforeEach(async () => {
    api = jasmine.createSpyObj<TaxonomyApiService>('TaxonomyApiService', [
      'list',
      'get',
      'create',
      'save',
      'retire',
      'reinstate',
      'merge',
    ]);
    api.list.and.resolveTo(page([summary(), SCANDI, WOK, GONE]));
    api.get.and.resolveTo(ok(term()));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'admin/catalog/taxonomy', component: TaxonomyComponent }]),
        { provide: TaxonomyApiService, useValue: api },
      ],
    });
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/admin/catalog/taxonomy');
    await render();
  });

  afterEach(() => harness.fixture.destroy());

  it('lists the terms with what each is, what it stands for and where its page is', () => {
    const cards = all('pc-card').map((card) => text(card));
    expect(cards.length).toBe(4);
    expect(cards[0]).toContain('Cuisine');
    expect(cards[0]).toContain('Written');
    expect(cards[1]).toContain('Not written yet');
    expect(cards[2]).not.toContain('Page words');
    expect(cards[3]).toContain('Merged');

    // The hub is a public page, in the other half of the site: a plain address, for offered terms with a page only.
    expect(all<HTMLAnchorElement>('pc-card a').map((link) => link.getAttribute('href'))).toEqual([
      '/cuisines/nordic',
      '/cuisines/scandinavian',
    ]);
  });

  it('asks the server again for a kind and a state, and clears both', async () => {
    await choose('pc-toolbar select', 'occasion');
    expect(api.list.calls.mostRecent().args).toEqual(['occasion', 'active', '', null]);

    api.list.and.resolveTo(page([]));
    await click('Retired');
    expect(api.list.calls.mostRecent().args).toEqual(['occasion', 'retired', '', null]);
    expect(text(document.body)).toContain('No term matches');

    await click('Clear filters');
    expect(api.list.calls.mostRecent().args).toEqual([null, 'active', '', null]);
  });

  it('says a refusal in words, and offers no second try that cannot help', async () => {
    api.list.and.resolveTo(refused({ status: 403 }));
    await click('Retired');
    expect(text(one('pc-list-shell [role=alert]'))).toContain('Editor role');
    expect(button('Try again')).toBeUndefined();
  });

  it('writes a new term, asking for its page’s words only when its kind has a page', async () => {
    await click('New term');
    expect(one('#term-lede')).toBeNull();
    await choose('#term-facet', 'equipment');
    expect(one('#term-lede')).toBeNull();
    await choose('#term-facet', 'cuisine');
    expect(one('#term-lede')).not.toBeNull();

    await type('#term-name', 'Baltic');
    await type('#term-key', ' baltic ');
    api.create.and.resolveTo(ok(term({ id: 't-baltic', key: 'baltic', names: [{ locale: 'en-US', name: 'Baltic' }] })));
    await click('Create term');

    // Nothing was written for the page, so nothing is said about it.
    expect(api.create).toHaveBeenCalledOnceWith({
      facet: 'cuisine',
      key: 'baltic',
      names: [{ locale: 'en-US', name: 'Baltic' }],
    });
    expect(drawer()).toBeNull();
    expect(text(one('pc-notice[role=status]'))).toContain('Baltic is ready to use');
  });

  it('puts the server’s word on each field and keeps what was typed', async () => {
    await click('New term');
    await type('#term-name', 'Nordic');
    api.create.and.resolveTo(
      refused({
        title: 'Check the highlighted fields.',
        fieldErrors: { key: ['Choose another key.'], 'names[0].name': ['Already taken.'], facet: ['Choose one.'] },
      }),
    );
    await click('Create term');

    expect(text(drawer())).toContain('Choose another key.');
    expect(text(drawer())).toContain('Already taken.');
    expect(one('#term-key').getAttribute('aria-invalid')).toBe('true');
    expect(one('#term-name').value).toBe('Nordic');

    // Closed and opened again, it is still there.
    await click('Close');
    await click('New term');
    expect(one('#term-name').value).toBe('Nordic');
  });

  it('shows a term’s key and never offers it, and a rename sends nothing about the page', async () => {
    await edit('Nordic');
    expect(one('#term-key')).toBeNull();
    expect(text(drawer())).toContain('/cuisines/nordic');

    await type('#term-name', 'Nordic food');
    api.save.and.resolveTo(ok(term({ version: 4, names: [{ locale: 'en-US', name: 'Nordic food' }] })));
    await click('Save');

    expect(api.save).toHaveBeenCalledOnceWith('t-nordic', {
      version: 3,
      names: [{ locale: 'en-US', name: 'Nordic food' }],
    });
    expect(text(one('pc-notice[role=status]'))).toContain('Saved Nordic food.');
  });

  it('sends the page’s words when they change, clears them when both are emptied, and keeps other languages', async () => {
    const italian = { locale: 'it-IT', lede: 'Segale e burro.', body: 'Cucina del freddo.' };
    api.get.and.resolveTo(
      ok(
        term({ names: [...term().names, { locale: 'it-IT', name: 'Nordica' }], landing: [...term().landing, italian] }),
      ),
    );
    api.save.and.resolveTo(ok(term({ version: 4 })));

    await edit('Nordic');
    await type('#term-body', 'One.\n\nTwo.');
    await click('Save');
    expect(api.save.calls.mostRecent().args[1]).toEqual({
      version: 3,
      names: [
        { locale: 'en-US', name: 'Nordic' },
        { locale: 'it-IT', name: 'Nordica' },
      ],
      landing: [{ locale: 'en-US', lede: 'Rye and butter.', body: 'One.\n\nTwo.' }, italian],
    });

    await edit('Nordic');
    await type('#term-lede', '');
    await type('#term-body', ' ');
    await click('Save');
    expect(api.save.calls.mostRecent().args[1].landing).toEqual([italian]);
  });

  it('reads a term somebody else changed again, and keeps what was typed for the next try', async () => {
    await edit('Nordic');
    await type('#term-name', 'Mine');
    api.save.and.resolveTo(refused({ title: 'Someone else changed this term.', retry: 'reread' }));
    api.get.and.resolveTo(ok(term({ version: 9, names: [{ locale: 'en-US', name: 'Theirs' }] })));
    await click('Save');

    expect(text(drawer())).toContain('Someone else changed this term.');
    expect(one('#term-name').value).toBe('Mine');

    api.save.and.resolveTo(ok(term({ version: 10 })));
    await click('Save');
    expect(api.save.calls.mostRecent().args[1].version).toBe(9);
  });

  it('retires and reinstates from the version it read', async () => {
    api.retire.and.resolveTo(ok(term({ state: 'retired', version: 4 })));
    await edit('Nordic');
    await click('Retire term');
    expect(api.retire).toHaveBeenCalledOnceWith('t-nordic', 3);
    expect(text(one('pc-notice[role=status]'))).toContain('Retired Nordic');

    api.get.and.resolveTo(ok(term({ state: 'retired', version: 4 })));
    api.reinstate.and.resolveTo(ok(term({ version: 5 })));
    await edit('Nordic');
    await click('Reinstate term');
    expect(api.reinstate).toHaveBeenCalledOnceWith('t-nordic', 4);
  });

  it('merges into a term of the same kind, after saying what it does and that it cannot be undone', async () => {
    api.merge.and.resolveTo(ok(term({ id: 't-scandi', names: [{ locale: 'en-US', name: 'Scandinavian' }] })));
    await edit('Nordic');
    api.list.and.resolveTo(page([summary(), SCANDI]));
    await click('Merge into…');

    // Nothing is chosen, so there is nothing to do yet.
    expect(button('Merge for good').getAttribute('aria-disabled')).toBe('true');
    await click('Merge for good');
    expect(api.merge).not.toHaveBeenCalled();

    await pick('Scandinavian');
    expect(api.list.calls.mostRecent().args).toEqual(['cuisine', 'active', 'Scandinavian', null, 11]);
    expect(text(drawer())).toContain('can’t be undone');
    expect(text(drawer())).toContain('/cuisines/scandinavian');

    await click('Merge for good');
    expect(api.merge).toHaveBeenCalledOnceWith('t-nordic', 3, 't-scandi', 7);
    expect(drawer()).toBeNull();
    expect(text(one('pc-notice[role=status]'))).toContain('Merged Nordic into Scandinavian');
  });

  it('never offers a term to itself, and asks for the choice again when either term has moved', async () => {
    await edit('Nordic');
    api.list.and.resolveTo(page([summary(), SCANDI]));
    await click('Merge into…');
    await type('#merge-target', 'N');
    await new Promise((resolve) => setTimeout(resolve, 300));
    await render();
    expect(all('[role=option]').some((option) => text(option).startsWith('Nordic'))).toBeFalse();

    await pick('Scandinavian');
    api.merge.and.resolveTo(refused({ title: 'Someone else changed this term.', retry: 'reread' }));
    await click('Merge for good');
    expect(text(drawer())).toContain('Someone else changed this term.');
    expect(button('Merge for good').getAttribute('aria-disabled')).toBe('true');
  });

  it('keeps what was typed about a term through the merge drawer and back', async () => {
    await edit('Nordic');
    await type('#term-name', 'Half typed');
    await click('Merge into…');
    await click('Back');
    expect(one('#term-name').value).toBe('Half typed');
  });

  it('opens a merged term to read and offers nothing to change', async () => {
    api.get.and.resolveTo(ok(term({ id: 't-gone', state: 'merged', mergedInto: GONE.mergedInto })));
    await edit('Scandi');

    expect(text(drawer())).toContain('was merged into Nordic');
    expect(one('#term-name')).toBeNull();
    expect(button('Save')).toBeUndefined();
    expect(button('Retire term')).toBeUndefined();
  });
});
