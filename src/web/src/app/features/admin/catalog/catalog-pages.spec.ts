import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../models/account.models';
import {
  AdminIngredient,
  CatalogReference,
  IngredientPage,
  decodeAdminIngredient,
  decodeIngredientPage,
} from '../../../models/catalog.models';
import { CatalogApiService } from '../../../services/catalog-api.service';
import { IngredientEditorComponent } from './ingredient-editor/ingredient-editor.component';
import { IngredientLibraryComponent } from './ingredient-library/ingredient-library.component';

const REFERENCE: CatalogReference = {
  locale: 'en-US',
  locales: ['en-US'],
  aisles: [
    { key: 'produce', name: 'Produce' },
    { key: 'dairy-eggs', name: 'Dairy and eggs' },
  ],
  allergens: [
    { key: 'milk', name: 'Milk' },
    { key: 'eggs', name: 'Eggs' },
    { key: 'sesame', name: 'Sesame' },
  ],
  diets: [
    { key: 'vegetarian', name: 'Vegetarian' },
    { key: 'vegan', name: 'Vegan' },
    { key: 'gluten-free', name: 'Gluten-free' },
    { key: 'low-carb', name: 'Low-carb' },
  ],
  units: [
    { key: 'g', name: 'gram', plural: 'grams', abbreviation: 'g', dimension: 'mass', system: 'metric' },
    { key: 'cup', name: 'cup', plural: 'cups', abbreviation: 'c', dimension: 'volume', system: 'us' },
    { key: 'tbsp', name: 'tablespoon', plural: 'tablespoons', abbreviation: 'tbsp', dimension: 'volume', system: 'us' },
  ],
  nutritionSources: [{ key: 'usda-fdc', name: 'USDA FoodData Central' }],
  limits: { keyMaxLength: 60, termMaxLength: 80, maxSynonymsPerLocale: 60, citationMaxLength: 400, queryMaxLength: 80 },
};

const BUTTER: AdminIngredient = {
  id: 'b1',
  key: 'butter',
  status: 'active',
  version: 4,
  mergedInto: null,
  names: [{ locale: 'en-US', singular: 'butter', plural: null }],
  synonyms: [{ locale: 'en-US', singular: 'salted butter', plural: null }],
  aisle: 'dairy-eggs',
  density: { grams: 227, amount: 1, unit: 'cup', gramsPerMillilitre: 0.959473, citation: 'USDA FDC 173410.' },
  allergens: [{ allergen: 'milk', status: 'contains', source: 'regulatory-list', citation: 'FD&C Act §201(qq).' }],
  diets: [{ diet: 'vegan', status: 'not-suitable', source: 'editor-review', citation: 'Made from milk.' }],
  measure: 'by-volume',
  nutrition: [{ source: 'usda-fdc', externalId: '173410' }],
  createdAt: '2026-12-03T12:00:00Z',
  updatedAt: '2026-12-03T12:00:00Z',
};

const PAGE: IngredientPage = {
  items: [
    {
      id: 'b1',
      key: 'butter',
      name: 'butter',
      status: 'active',
      aisle: 'dairy-eggs',
      updatedAt: '2026-12-03T12:00:00Z',
    },
    {
      id: 'c1',
      key: 'courgette',
      name: 'courgette',
      status: 'retired',
      aisle: null,
      updatedAt: '2026-12-03T12:00:00Z',
    },
  ],
  nextCursor: 'Y291cmdldHRl',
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

describe('the ingredient catalogue pages (RP.0.9)', () => {
  let api: jasmine.SpyObj<CatalogApiService>;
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
    const field = control(selector);
    field.value = value;
    field.dispatchEvent(new Event('input'));
    await render();
  };
  const choose = async (selector: string, value: string) => {
    const select = control<HTMLSelectElement>(selector);
    select.value = value;
    select.dispatchEvent(new Event('change'));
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
    api = jasmine.createSpyObj<CatalogApiService>('CatalogApiService', [
      'getReference',
      'suggest',
      'listIngredients',
      'getIngredient',
      'createIngredient',
      'saveIngredient',
      'mergeIngredient',
      'retireIngredient',
      'reinstateIngredient',
    ]);
    api.getReference.and.resolveTo(ok(REFERENCE));
    api.listIngredients.and.resolveTo(ok(PAGE));
    api.getIngredient.and.resolveTo(ok(BUTTER));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'admin/catalog/ingredients', component: IngredientLibraryComponent },
          { path: 'admin/catalog/ingredients/new', component: IngredientEditorComponent },
          { path: 'admin/catalog/ingredients/:id', component: IngredientEditorComponent },
        ]),
        { provide: CatalogApiService, useValue: api },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  describe('the library', () => {
    it('lists active ingredients by name, each linking to its page, with its state and aisle in words', async () => {
      await open('/admin/catalog/ingredients');

      expect(api.listIngredients).toHaveBeenCalledWith('', 'active', null);
      const links = [...page().querySelectorAll<HTMLAnchorElement>('.entry-title a')];
      expect(links.map((link) => link.textContent?.trim())).toEqual(['butter', 'courgette']);
      expect(links[0].getAttribute('href')).toBe('/admin/catalog/ingredients/b1');
      expect(text()).toContain('Dairy and eggs');
      expect(text()).toContain('Retired');
      expect(text()).toContain('Showing the first 2 ingredients.');
    });

    it('filters by state and pages on with the cursor the server gave', async () => {
      await open('/admin/catalog/ingredients');

      button('Retired').click();
      await render();
      expect(api.listIngredients).toHaveBeenCalledWith('', 'retired', null);

      api.listIngredients.and.resolveTo(
        ok({ items: [{ ...PAGE.items[0], id: 'd1', key: 'dill', name: 'dill' }], nextCursor: null }),
      );
      button('Load more').click();
      await render();

      expect(api.listIngredients).toHaveBeenCalledWith('', 'retired', 'Y291cmdldHRl');
      expect(text()).toContain('Showing 3 ingredients.');
      expect(button('Load more')).toBeUndefined();
    });

    it('tells a person without the Editor role that the page is for catalogue editors', async () => {
      api.listIngredients.and.resolveTo(refused(403, 'forbidden', 'Forbidden'));

      await open('/admin/catalog/ingredients');

      expect(text()).toContain('This page is for catalogue editors.');
    });
  });

  describe('the editor', () => {
    it('creates an ingredient from what was typed, sending no answer for an allergen left not confirmed', async () => {
      api.createIngredient.and.callFake((sent) => Promise.resolve(ok({ ...BUTTER, id: 'y1', key: sent.key })));
      api.getIngredient.and.resolveTo(ok({ ...BUTTER, id: 'y1', key: 'yuzu' }));
      await open('/admin/catalog/ingredients/new');

      await type('#ingredient-key', 'yuzu');
      await type('#ingredient-name', 'yuzu');
      await type('#ingredient-plural', 'yuzus');
      button('Add synonym').click();
      await render();
      await type('#ingredient-synonym-0', 'yuja');
      await choose('#ingredient-aisle', 'produce');
      await choose('#ingredient-allergen-sesame', 'does-not-contain');
      await choose('#ingredient-allergen-source-sesame', 'editor-review');
      await type('#ingredient-allergen-citation-sesame', 'A whole citrus fruit.');
      await choose('#ingredient-diet-vegan', 'suitable');
      await type('#ingredient-diet-citation-vegan', 'A whole citrus fruit.');
      await type('#ingredient-fdc', '12345');
      expect(text()).toContain('Unsaved changes');

      await submit();

      expect(api.createIngredient).toHaveBeenCalledOnceWith({
        key: 'yuzu',
        names: [{ locale: 'en-US', singular: 'yuzu', plural: 'yuzus' }],
        synonyms: [{ locale: 'en-US', singular: 'yuja', plural: null }],
        aisle: 'produce',
        density: null,
        allergens: [
          {
            allergen: 'sesame',
            status: 'does-not-contain',
            source: 'editor-review',
            citation: 'A whole citrus fruit.',
          },
        ],
        diets: [{ diet: 'vegan', status: 'suitable', source: 'editor-review', citation: 'A whole citrus fruit.' }],
        measure: 'unanswered',
        nutrition: [{ source: 'usda-fdc', externalId: '12345' }],
      });
      expect(TestBed.inject(Router).url).toBe('/admin/catalog/ingredients/y1');
      expect(text()).toContain('Created butter.');
    });

    it('shows the saved ingredient, with the server’s grams per milliliter, and saves at the version it read', async () => {
      api.saveIngredient.and.callFake((_id, sent) =>
        Promise.resolve(ok({ ...BUTTER, ...sent, version: 5 } as AdminIngredient)),
      );
      await open('/admin/catalog/ingredients/b1');

      expect(control('#ingredient-name').value).toBe('butter');
      expect(control('#ingredient-synonym-0').value).toBe('salted butter');
      expect(control('#ingredient-density-grams').value).toBe('227');
      expect(control<HTMLSelectElement>('#ingredient-allergen-milk').value).toBe('contains');
      expect(control<HTMLSelectElement>('#ingredient-diet-vegan').value).toBe('not-suitable');
      expect(control<HTMLSelectElement>('#ingredient-diet-gluten-free').value).toBe('not-confirmed');

      // Only the diets an ingredient is answered for: low-carb depends on amounts, not on what a food is.
      expect(document.querySelector('#ingredient-diet-low-carb')).toBeNull();
      expect(text()).toContain('0.959473');
      expect(text()).not.toContain('Unsaved changes');

      await type('#ingredient-density-grams', '230');
      await submit();

      const [id, sent] = api.saveIngredient.calls.mostRecent().args;
      expect(id).toBe('b1');
      expect(sent.version).toBe(4);
      expect(sent.density).toEqual({ grams: 230, amount: 1, unit: 'cup', citation: 'USDA FDC 173410.' });
      expect(sent.diets).toEqual(BUTTER.diets);
      expect(text()).toContain('Saved.');
    });

    it('shows how a recipe measures it, sends a changed answer, and sends unanswered for none (RP.2.2)', async () => {
      api.saveIngredient.and.callFake((_id, sent) =>
        Promise.resolve(ok({ ...BUTTER, ...sent, version: 5 } as AdminIngredient)),
      );
      await open('/admin/catalog/ingredients/b1');

      expect(control<HTMLSelectElement>('#ingredient-measure').value).toBe('by-volume');

      await choose('#ingredient-measure', 'weighed');
      await submit();
      expect(api.saveIngredient.calls.mostRecent().args[1].measure).toBe('weighed');

      await choose('#ingredient-measure', '');
      await submit();
      expect(api.saveIngredient.calls.mostRecent().args[1].measure).toBe('unanswered');
    });

    it('puts a refusal on the allergen it is about, by where that allergen sat in the list sent', async () => {
      api.saveIngredient.and.resolveTo(
        refused(400, 'catalog.ingredient.invalid', 'Check the highlighted fields.', {
          'allergens[1].citation': ['Say what this rests on: an allergen is never recorded without a source.'],
        }),
      );
      await open('/admin/catalog/ingredients/b1');

      await choose('#ingredient-allergen-eggs', 'does-not-contain');
      await choose('#ingredient-allergen-source-eggs', 'editor-review');
      await submit();

      const eggs = control('#ingredient-allergen-citation-eggs');
      expect(eggs.getAttribute('aria-invalid')).toBe('true');
      expect(control('#ingredient-allergen-citation-milk').getAttribute('aria-invalid')).not.toBe('true');
      expect(text()).toContain('never recorded without a source');
    });

    it('puts a refusal on the diet it is about, by where that diet sat in the list sent', async () => {
      api.saveIngredient.and.resolveTo(
        refused(400, 'catalog.ingredient.invalid', 'Check the highlighted fields.', {
          'diets[0].citation': ['Say what this rests on: a diet is never answered without a source.'],
        }),
      );
      await open('/admin/catalog/ingredients/b1');

      await choose('#ingredient-diet-vegetarian', 'suitable');
      await submit();

      expect(control('#ingredient-diet-citation-vegetarian').getAttribute('aria-invalid')).toBe('true');
      expect(control('#ingredient-diet-citation-vegan').getAttribute('aria-invalid')).not.toBe('true');
      expect(text()).toContain('never answered without a source');
    });

    it('keeps what was typed when someone else saved first, and saves next from the latest version', async () => {
      api.saveIngredient.and.resolveTo(refused(409, 'catalog.ingredient.stale.conflict', 'Stale.'));
      await open('/admin/catalog/ingredients/b1');
      api.getIngredient.and.resolveTo(ok({ ...BUTTER, version: 6 }));

      await type('#ingredient-name', 'sweet cream butter');
      await submit();

      expect(text()).toContain('Someone else changed this ingredient while you were editing.');
      expect(control('#ingredient-name').value).toBe('sweet cream butter');

      api.saveIngredient.and.callFake((_id, sent) => Promise.resolve(ok({ ...BUTTER, version: 7, names: sent.names })));
      await submit();
      expect(api.saveIngredient.calls.mostRecent().args[1].version).toBe(6);
    });

    it('retires an ingredient at the version it read, and says what that means', async () => {
      api.retireIngredient.and.resolveTo(ok({ ...BUTTER, status: 'retired', version: 5 }));
      await open('/admin/catalog/ingredients/b1');

      button('Retire ingredient').click();
      await render();

      expect(api.retireIngredient).toHaveBeenCalledOnceWith('b1', 4);
      expect(text()).toContain('Lookups no longer offer butter');
      expect(button('Reinstate ingredient')).toBeDefined();
    });

    it('shows a merged ingredient as the one it answers as, with no form to change it', async () => {
      api.getIngredient.and.resolveTo(
        ok({ ...BUTTER, status: 'merged', mergedInto: { id: 'z1', key: 'unsalted-butter', name: 'unsalted butter' } }),
      );
      await open('/admin/catalog/ingredients/b1');

      expect(page().querySelector('form')).toBeNull();
      expect(text()).toContain('answers as unsalted butter');
      expect(control<HTMLAnchorElement>('a[href="/admin/catalog/ingredients/z1"]')).not.toBeNull();
    });

    it('says an unknown ingredient is not found, under one head', async () => {
      api.getIngredient.and.resolveTo(
        refused(404, 'catalog.ingredient.not_found', 'There is no ingredient with that id.'),
      );
      await open('/admin/catalog/ingredients/nope');

      expect(page().querySelector('h1')?.textContent).toContain('Ingredient not found');
      expect(page().querySelector('form')).toBeNull();
    });
  });
});

describe('the catalogue decoders (RP.0.9)', () => {
  it('reads an ingredient as the server sends it', () => {
    expect(decodeAdminIngredient(JSON.parse(JSON.stringify(BUTTER)))).toEqual(BUTTER);
  });

  it('refuses an ingredient whose density, allergen or state is not the contract', () => {
    expect(decodeAdminIngredient({ ...BUTTER, density: { grams: '227' } })).toBeNull();
    expect(decodeAdminIngredient({ ...BUTTER, allergens: [{ ...BUTTER.allergens[0], source: 'a blog' }] })).toBeNull();
    expect(decodeAdminIngredient({ ...BUTTER, status: 'deleted' })).toBeNull();
    expect(decodeAdminIngredient({ ...BUTTER, diets: [{ ...BUTTER.diets[0], status: 'free-of' }] })).toBeNull();
    // How a recipe measures it (RP.2.2): an older answer has none, and an answer the page does not know is refused.
    const { measure: _measure, ...older } = BUTTER;
    expect(decodeAdminIngredient(older)?.measure).toBeNull();
    expect(decodeAdminIngredient({ ...BUTTER, measure: 'liquid' })).toBeNull();
    expect(decodeAdminIngredient({ ...BUTTER, mergedInto: { id: 'z1' } })).toBeNull();
  });

  it('reads a page and refuses one without its cursor', () => {
    expect(decodeIngredientPage(PAGE)).toEqual(PAGE);
    expect(decodeIngredientPage({ items: PAGE.items })).toBeNull();
  });
});
