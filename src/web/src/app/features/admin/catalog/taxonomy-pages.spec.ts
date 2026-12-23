import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../models/account.models';
import {
  AdminTaxonomyTerm,
  TaxonomyReference,
  TaxonomyTermPage,
  decodeAdminTaxonomyTerm,
} from '../../../models/catalog.models';
import { TaxonomyApiService } from '../../../services/taxonomy-api.service';
import { TaxonomyEditorComponent } from './taxonomy-editor/taxonomy-editor.component';
import { TaxonomyLibraryComponent } from './taxonomy-library/taxonomy-library.component';

const REFERENCE: TaxonomyReference = {
  facets: ['cuisine', 'course', 'main-ingredient'],
  states: ['active', 'retired', 'merged'],
  locales: ['en-US'],
  defaultLocale: 'en-US',
  limits: { keyMaxLength: 60, nameMaxLength: 80, ledeMaxLength: 300, paragraphMaxLength: 1200, maxParagraphs: 6 },
};

const ITALIAN: AdminTaxonomyTerm = {
  id: 'i1',
  facet: 'cuisine',
  key: 'italian',
  state: 'active',
  version: 3,
  mergedInto: null,
  words: [
    {
      locale: 'en-US',
      name: 'Italian',
      lede: 'Pasta, risotto and slow ragus.',
      paragraphs: ['Butter and rice in the north, tomato and olive oil in the south.'],
    },
  ],
  createdAt: '2026-12-06T12:00:00Z',
  updatedAt: '2026-12-06T12:00:00Z',
};

const ITALIANO: AdminTaxonomyTerm = {
  ...ITALIAN,
  id: 'i2',
  key: 'italiano',
  version: 1,
  words: [{ locale: 'en-US', name: 'Italiano', lede: null, paragraphs: [] }],
};

const PAGE: TaxonomyTermPage = {
  items: [
    {
      id: 'i1',
      facet: 'cuisine',
      key: 'italian',
      name: 'Italian',
      state: 'active',
      hasCopy: true,
      updatedAt: '2026-12-06T12:00:00Z',
    },
    {
      id: 'f1',
      facet: 'cuisine',
      key: 'fusion',
      name: 'Fusion',
      state: 'retired',
      hasCopy: false,
      updatedAt: '2026-12-06T12:00:00Z',
    },
  ],
  nextCursor: 'Y3Vpc2luZR9mdXNpb24',
};

const ok = <T>(value: T): Outcome<T> => ({ ok: true, value });

function refused(
  status: number,
  code: string,
  title: string,
  fieldErrors: Record<string, string[]> = {},
): Outcome<never> {
  const problem: Problem = { status, code, title, fieldErrors, retry: status === 409 ? 'reread' : 'none' };
  return { ok: false, problem };
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('the taxonomy manager pages (AD-04, RP.4.5)', () => {
  let api: jasmine.SpyObj<TaxonomyApiService>;
  let harness: RouterTestingHarness;

  const page = () => harness.routeNativeElement as HTMLElement;
  const text = () => page().textContent?.replace(/\s+/g, ' ') ?? '';
  const control = <T extends HTMLElement = HTMLInputElement>(selector: string) => page().querySelector<T>(selector)!;
  const render = async () => {
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    await settle();
    harness.detectChanges();
  };
  const open = async (url: string) => {
    await harness.navigateByUrl(url);
    await render();
  };
  const type = async (selector: string, value: string) => {
    const field = control<HTMLInputElement | HTMLTextAreaElement>(selector);
    field.value = value;
    field.dispatchEvent(new Event('input'));
    await render();
  };
  const submit = async () => {
    control<HTMLFormElement>('form').dispatchEvent(new Event('submit', { cancelable: true }));
    await render();
  };
  const button = (label: string) =>
    [...page().querySelectorAll<HTMLButtonElement>('button')].find(
      (candidate) => candidate.textContent?.trim() === label,
    )!;

  beforeEach(async () => {
    api = jasmine.createSpyObj<TaxonomyApiService>('TaxonomyApiService', [
      'getReference',
      'listTerms',
      'getTerm',
      'createTerm',
      'saveTerm',
      'mergeTerm',
      'retireTerm',
      'reinstateTerm',
    ]);
    api.getReference.and.resolveTo(ok(REFERENCE));
    api.listTerms.and.resolveTo(ok(PAGE));
    api.getTerm.and.resolveTo(ok(ITALIAN));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'admin/catalog/taxonomy', component: TaxonomyLibraryComponent },
          { path: 'admin/catalog/taxonomy/new', component: TaxonomyEditorComponent },
          { path: 'admin/catalog/taxonomy/:id', component: TaxonomyEditorComponent },
        ]),
        { provide: TaxonomyApiService, useValue: api },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  describe('the library', () => {
    it('lists active terms with their facet, their state and whether they have landing copy', async () => {
      await open('/admin/catalog/taxonomy');

      expect(api.listTerms).toHaveBeenCalledWith(null, 'active', '', null);
      const links = [...page().querySelectorAll<HTMLAnchorElement>('.entry-title a')];
      expect(links.map((link) => link.textContent?.trim())).toEqual(['Italian', 'Fusion']);
      expect(links[0].getAttribute('href')).toBe('/admin/catalog/taxonomy/i1');
      expect(text()).toContain('Cuisine');
      expect(text()).toContain('Retired');
      expect(text()).toContain('Has landing copy');
      expect(text()).toContain('Showing the first 2 terms.');
    });

    it('narrows by facet and by state, and pages on with the cursor the server gave', async () => {
      await open('/admin/catalog/taxonomy');

      button('Cuisine').click();
      await render();
      expect(api.listTerms).toHaveBeenCalledWith('cuisine', 'active', '', null);

      button('Retired').click();
      await render();
      expect(api.listTerms).toHaveBeenCalledWith('cuisine', 'retired', '', null);

      api.listTerms.and.resolveTo(
        ok({ items: [{ ...PAGE.items[0], id: 'g1', key: 'greek', name: 'Greek' }], nextCursor: null }),
      );
      button('Load more').click();
      await render();

      expect(api.listTerms).toHaveBeenCalledWith('cuisine', 'retired', '', 'Y3Vpc2luZR9mdXNpb24');
      expect(text()).toContain('Showing 3 terms.');
      expect(button('Load more')).toBeUndefined();
    });

    it('tells a person without the Editor role that the page is for catalogue editors', async () => {
      api.listTerms.and.resolveTo(refused(403, 'forbidden', 'Forbidden'));

      await open('/admin/catalog/taxonomy');

      expect(text()).toContain('This page is for catalogue editors');
      expect(button('Try again')).toBeUndefined();
    });
  });

  describe('a term', () => {
    it('offers a facet and a key only while creating, and never afterwards', async () => {
      await open('/admin/catalog/taxonomy/new');
      expect(control('#term-key')).toBeTruthy();
      expect(control('#term-facet')).toBeTruthy();

      await open('/admin/catalog/taxonomy/i1');

      // A rename is the term's words: the key is the address of the page that browses it and never moves.
      expect(page().querySelector('#term-key')).toBeNull();
      expect(page().querySelector('#term-facet')).toBeNull();
      expect(text()).toContain('italian');
    });

    it('creates a term with its words and its landing copy, then moves to its own page', async () => {
      api.createTerm.and.resolveTo(ok(ITALIAN));

      await open('/admin/catalog/taxonomy/new');
      await type('#term-key', 'italian');
      await type('#term-name', 'Italian');
      await type('#term-lede', 'Pasta, risotto and slow ragus.');
      button('Add a paragraph').click();
      await render();
      await type('#term-paragraph-0', 'Butter and rice in the north.');
      await submit();

      expect(api.createTerm).toHaveBeenCalledWith({
        facet: 'cuisine',
        key: 'italian',
        words: [
          {
            locale: 'en-US',
            name: 'Italian',
            lede: 'Pasta, risotto and slow ragus.',
            paragraphs: ['Butter and rice in the north.'],
          },
        ],
      });
      expect(TestBed.inject(Router).url).toBe('/admin/catalog/taxonomy/i1');
    });

    it('saves the words and the copy at the version it was read at, and says what the server refused', async () => {
      api.saveTerm.and.resolveTo(
        refused(400, 'catalog.taxonomy_term.invalid', 'Check the highlighted fields.', {
          'words[0].lede': ['Keep the sentence to 300 characters.'],
        }),
      );

      await open('/admin/catalog/taxonomy/i1');
      await type('#term-name', 'Italian food');
      await submit();

      expect(api.saveTerm).toHaveBeenCalledWith('i1', {
        version: 3,
        words: [
          {
            locale: 'en-US',
            name: 'Italian food',
            lede: 'Pasta, risotto and slow ragus.',
            paragraphs: ['Butter and rice in the north, tomato and olive oil in the south.'],
          },
        ],
      });
      expect(text()).toContain('Keep the sentence to 300 characters.');
    });

    it("reads a stale save as the server's own sentence and keeps what was typed", async () => {
      api.saveTerm.and.resolveTo(
        refused(409, 'catalog.taxonomy_term.stale.conflict', 'Someone else changed this term since you opened it.'),
      );

      await open('/admin/catalog/taxonomy/i1');
      await type('#term-name', 'Italian food');
      await submit();

      expect(text()).toContain('Someone else changed this term');
      expect(control<HTMLInputElement>('#term-name').value).toBe('Italian food');
    });

    it('retires a term and says that retiring is not a move', async () => {
      api.retireTerm.and.resolveTo(ok({ ...ITALIAN, state: 'retired', version: 4 }));

      await open('/admin/catalog/taxonomy/i1');
      expect(text()).toContain('answers "not found" rather than sending anyone elsewhere');

      button('Retire term').click();
      await render();

      expect(api.retireTerm).toHaveBeenCalledWith('i1', 3);
      expect(button('Reinstate term')).toBeTruthy();
    });

    it('merges a term into another of its own facet and moves to the survivor', async () => {
      api.getTerm.and.resolveTo(ok(ITALIANO));
      api.mergeTerm.and.resolveTo(
        ok({ ...ITALIANO, state: 'merged', version: 2, mergedInto: { id: 'i1', key: 'italian', name: 'Italian' } }),
      );

      await open('/admin/catalog/taxonomy/i2');
      button('Merge into…').click();
      await render();

      // The candidates are active terms of this term's own facet, never itself.
      await type('#term-merge-target', 'ital');
      await new Promise((resolve) => setTimeout(resolve, 300));
      await render();
      expect(api.listTerms).toHaveBeenCalledWith('cuisine', 'active', 'ital', null);

      // The drawer moves itself to <body> while open, so its options are read from the document.
      api.getTerm.and.resolveTo(ok(ITALIAN));
      document.querySelectorAll<HTMLElement>('[role="option"]')[0]?.click();
      await render();

      button('Merge').click();
      await render();

      expect(api.mergeTerm).toHaveBeenCalledWith('i2', 1, 'i1', 3);
      expect(TestBed.inject(Router).url).toBe('/admin/catalog/taxonomy/i1');
    });

    it('says a merged term answers as another and offers no form', async () => {
      api.getTerm.and.resolveTo(
        ok({ ...ITALIANO, state: 'merged', version: 2, mergedInto: { id: 'i1', key: 'italian', name: 'Italian' } }),
      );

      await open('/admin/catalog/taxonomy/i2');

      expect(text()).toContain('Merged into another term');
      expect(text()).toContain('the page that browsed it redirects there');
      expect(page().querySelector('form')).toBeNull();
    });
  });

  describe('the decoder', () => {
    it('refuses an answer that says merged without naming the term that answers for it', () => {
      const body = { ...ITALIANO, state: 'merged', mergedInto: null };

      expect(decodeAdminTaxonomyTerm(body)).toBeNull();
    });

    it('refuses an answer that names a survivor while saying it is active', () => {
      const body = { ...ITALIAN, mergedInto: { id: 'i1', key: 'italian', name: 'Italian' } };

      expect(decodeAdminTaxonomyTerm(body)).toBeNull();
    });

    it('reads a term with no landing copy as no copy rather than an empty sentence', () => {
      expect(decodeAdminTaxonomyTerm(ITALIANO)?.words[0].lede).toBeNull();
      expect(decodeAdminTaxonomyTerm(ITALIANO)?.words[0].paragraphs).toEqual([]);
    });
  });
});
