import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, PLATFORM_ID, REQUEST_CONTEXT, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { NO_ANSWER } from '../../models/account.models';
import {
  AffiliateLink,
  decodeAffiliateLinks,
  decodeAffiliateSubjects,
  decodeDeskAffiliatePage,
} from '../../models/affiliate.models';
import { Recipe } from '../../models/recipe.models';
import { AffiliateDeskApiService } from '../../services/affiliate-desk-api.service';
import { AffiliatesApiService } from '../../services/affiliates-api.service';
import { AffiliateLinksComponent } from './affiliate-links.component';

const POT: AffiliateLink = {
  id: 'l-pot',
  product: 'Lodge 6-quart Dutch oven',
  retailer: 'Amazon',
  url: 'https://shop.example.com/pot?tag=pantrycooks-20&ref=a%20b',
  subject: 'Dutch oven',
};
const PEPPER: AffiliateLink = {
  id: 'l-pepper',
  product: 'Aranya pepper',
  retailer: 'Diaspora Co.',
  url: 'https://spice.example.com/p',
  subject: 'black pepper',
};

const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

@Component({
  imports: [AffiliateLinksComponent],
  template: `<pc-affiliate-links [links]="links()" [heading]="heading()" [saysWhatFor]="heading() !== ''" />`,
})
class HostComponent {
  readonly links = signal<readonly AffiliateLink[]>([POT, PEPPER]);
  readonly heading = signal('');
}

describe('AffiliateLinksComponent (GR-09, RP.4.6)', () => {
  function draw(links: readonly AffiliateLink[], heading = ''): HTMLElement {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.links.set(links);
    fixture.componentInstance.heading.set(heading);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('says what the links are before the first of them, in the same card, and on every one', () => {
    for (const heading of ['', 'Where to buy']) {
      const el = draw([POT, PEPPER], heading);
      const card = el.querySelector('pc-card')!;
      const disclosure = card.querySelector('.disclosure')!;
      const links = [...card.querySelectorAll('a')];

      expect(el.querySelectorAll('a').length).withContext('no link outside the card').toBe(links.length);
      expect(text(disclosure)).toBe(
        'We may earn a commission if you buy through these links. It costs you nothing extra.',
      );
      for (const link of links) {
        expect(disclosure.compareDocumentPosition(link) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
        expect(text(link)).toContain('(affiliate link, opens in a new tab)');
      }
      expect(
        [...card.querySelectorAll('.terms')].every((terms) => text(terms).includes('Affiliate link, ')),
      ).toBeTrue();
    }
  });

  it('speaks of one link as one', () => {
    expect(text(draw([POT]).querySelector('.disclosure'))).toContain('through this link.');
  });

  it('sends the address the server gave, adds nothing, and tells the shop no more than the site', () => {
    const link = draw([POT]).querySelector('a')!;

    expect(link.getAttribute('href')).toBe(POT.url);
    expect(link.getAttribute('rel')).toBe('sponsored nofollow noopener');
    expect(link.getAttribute('referrerpolicy')).toBe('origin');
    expect(link.getAttribute('target')).toBe('_blank');
    expect(link.getAttributeNames().filter((name) => name.startsWith('data-') || name === 'ping')).toEqual([]);
  });

  it('is a titled card that says what each is for on a recipe, and an unmarked aside in an article', () => {
    const titled = draw([POT, PEPPER], 'Where to buy');
    expect(text(titled.querySelector('h2'))).toBe('Where to buy');
    expect([...titled.querySelectorAll('.terms')].map(text)).toEqual([
      'For Dutch oven · Affiliate link, Amazon',
      'For black pepper · Affiliate link, Diaspora Co.',
    ]);

    const aside = draw([POT]);
    expect(aside.querySelector('h2')).toBeNull();
    expect(aside.querySelector('aside')?.getAttribute('aria-label')).toBe('Where to buy');
    expect(text(aside.querySelector('.terms'))).toBe('Affiliate link, Amazon');
  });

  it('stays off paper wherever it is, an article among them', () => {
    const el = draw([POT]);
    // Attached, because nothing detached has a computed style to print or not.
    document.body.appendChild(el);
    const card = el.querySelector('pc-affiliate-links')!;
    expect(card.checkVisibility()).withContext('on screen').toBeTrue();

    // A test cannot switch to print media, so what is held under it is applied to the screen, and put back.
    const rules = [...document.styleSheets]
      .flatMap((sheet) => [...sheet.cssRules])
      .filter((rule): rule is CSSMediaRule => rule instanceof CSSMediaRule && rule.media.mediaText === 'print');
    try {
      for (const rule of rules) rule.media.mediaText = 'all';
      expect(card.checkVisibility()).withContext('on paper').toBeFalse();
    } finally {
      for (const rule of rules) rule.media.mediaText = 'print';
      el.remove();
    }
  });

  it('draws nothing at all, disclosure included, when there is nothing to buy', () => {
    expect(text(draw([], 'Where to buy'))).toBe('');
  });
});

describe('the affiliate contract', () => {
  const desk = {
    ...POT,
    subjectKind: 'equipment',
    subjectId: 's-1',
    subjectOffered: true,
    state: 'active',
    onRecipes: true,
    createdAt: '2026-12-21T09:00:00Z',
    updatedAt: '2026-12-21T09:00:00Z',
    version: 1,
    editable: true,
  };

  it('reads what Commerce writes', () => {
    expect(decodeAffiliateLinks({ links: [{ ...POT, subjectKind: 'equipment' }] })).toEqual([POT]);
    expect(
      decodeDeskAffiliatePage({ links: [desk], nextCursor: null, editable: false })?.links[0].onRecipes,
    ).toBeTrue();
    expect(decodeAffiliateSubjects({ subjects: [{ id: 's', kind: 'equipment', key: 'wok', name: 'Wok' }] })).toEqual([
      { id: 's', key: 'wok', name: 'Wok' },
    ]);
  });

  it('refuses an answer it cannot trust, an address that is not https among them', () => {
    for (const url of ['http://shop.example.com', 'javascript:alert(1)', null]) {
      expect(decodeAffiliateLinks({ links: [{ ...POT, url }] })).toBeNull();
    }
    expect(decodeAffiliateLinks({})).toBeNull();
    expect(
      decodeDeskAffiliatePage({ links: [{ ...desk, state: 'gone' }], nextCursor: null, editable: true }),
    ).toBeNull();
    expect(decodeDeskAffiliatePage({ links: [{ ...desk, version: 0 }], nextCursor: null, editable: true })).toBeNull();
    expect(decodeDeskAffiliatePage({ links: [], nextCursor: null })).toBeNull();
    expect(decodeAffiliateSubjects({ subjects: [{ id: 's' }] })).toBeNull();
  });
});

describe('AffiliatesApiService', () => {
  const recipe = (equipment: readonly string[], ingredients: readonly (string | null)[]) =>
    ({
      taxonomy: { equipment: equipment.map((key) => ({ key, name: key })) },
      ingredientGroups: [
        { lines: ingredients.map((ingredientKey, at) => ({ id: `l${at}`, text: 'x', scaled: null, ingredientKey })) },
      ],
    }) as unknown as Recipe;

  function setUp(platform: 'browser' | 'server', origin: string | null = null) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: PLATFORM_ID, useValue: platform },
        { provide: REQUEST_CONTEXT, useValue: { cspNonce: 'n', commerceApiOrigin: origin } },
      ],
    });
    return { api: TestBed.inject(AffiliatesApiService), http: TestBed.inject(HttpTestingController) };
  }

  it('says what the recipe uses, once each, and nothing about who is reading', async () => {
    const { api, http } = setUp('browser');
    const read = api.forRecipe(recipe(['dutch-oven', 'wok'], ['salt', null, 'black-pepper', 'salt']));
    const request = http.expectOne(
      '/api/v1/affiliates/for-recipe?equipment=dutch-oven,wok&ingredients=salt,black-pepper',
    );

    expect(request.request.headers.keys()).toEqual([]);
    request.flush({ links: [{ ...POT, subjectKind: 'equipment' }] });
    expect(await read).toEqual({ ok: true, value: [POT] });
  });

  it('asks for the links an article names, in its order, and asks nothing when there is nothing to ask', async () => {
    const { api, http } = setUp('browser');
    void api.byIds(['b', 'a']);
    http.expectOne('/api/v1/affiliates/links?ids=b,a');

    expect(await api.byIds([])).toEqual({ ok: true, value: [] });
    expect(await api.forRecipe(recipe([], [null]))).toEqual({ ok: true, value: [] });
    http.verify();
  });

  it('never asks about more ingredients than the server answers for', () => {
    const { api, http } = setUp('browser');
    void api.forRecipe(
      recipe(
        [],
        Array.from({ length: 130 }, (_, at) => `i${at}`),
      ),
    );
    const request = http.expectOne((sent) => sent.url === '/api/v1/affiliates/for-recipe');
    expect(request.request.params.get('ingredients')!.split(',').length).toBe(100);
  });

  it('reads Commerce directly on the server, and is no answer where it was given no address', async () => {
    const { api, http } = setUp('server', 'http://commerce-api:5391');
    void api.byIds(['a']);
    http.expectOne('http://commerce-api:5391/api/v1/affiliates/links?ids=a');

    TestBed.resetTestingModule();
    expect(await setUp('server').api.byIds(['a'])).toEqual({ ok: false, problem: NO_ANSWER });
  });
});

describe('AffiliateDeskApiService', () => {
  it('asks each route for what it takes', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(AffiliateDeskApiService);
    const http = TestBed.inject(HttpTestingController);
    const base = '/api/v1/admin/commerce/affiliate-links';

    void api.list('all', null, '', null);
    http.expectOne(`${base}?state=all`);
    void api.list('active', 'ingredient', ' pep ', 'c1', 10);
    http.expectOne(`${base}?state=active&kind=ingredient&q=pep&cursor=c1&limit=10`);
    void api.subjects('equipment', ' wok ');
    http.expectOne(`${base}/subjects?kind=equipment&q=wok`);
    void api.turnOff('a', 2);
    expect(http.expectOne(`${base}/a/turn-off`).request.body).toEqual({ version: 2 });
    void api.turnOn('a', 3);
    expect(http.expectOne(`${base}/a/turn-on`).request.body).toEqual({ version: 3 });
    http.verify();
  });
});
