import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../../models/account.models';
import { DeskAffiliateLink, DeskAffiliatePage } from '../../../../models/affiliate.models';
import { AffiliateDeskApiService } from '../../../../services/affiliate-desk-api.service';
import { AffiliateLinksDeskComponent } from './affiliate-links-desk.component';
import { whereShown } from './affiliate-words';

const link = (overrides: Partial<DeskAffiliateLink> = {}): DeskAffiliateLink => ({
  id: 'l-pot',
  product: 'Lodge pot',
  retailer: 'Amazon',
  url: 'https://shop.example.com/pot?tag=x-20',
  subject: 'Dutch oven',
  subjectKind: 'equipment',
  subjectId: 's-pot',
  subjectOffered: true,
  state: 'active',
  onRecipes: true,
  updatedAt: '2026-12-21T09:00:00+00:00',
  version: 3,
  editable: true,
  ...overrides,
});

const PEPPER = link({
  id: 'l-pepper',
  product: 'Aranya pepper',
  subject: 'black pepper',
  subjectKind: 'ingredient',
  state: 'off',
  onRecipes: false,
});

const ok = <T>(value: T): Outcome<T> => ({ ok: true, value });
const page = (links: readonly DeskAffiliateLink[], more: Partial<DeskAffiliatePage> = {}) =>
  ok<DeskAffiliatePage>({ links, nextCursor: null, editable: true, ...more });
const refused = (problem: Partial<Problem>): Outcome<never> => ({
  ok: false,
  problem: { status: 409, code: 'x', title: 'No.', fieldErrors: {}, retry: 'none', ...problem },
});

describe('where a link shows', () => {
  it('says where a link shows from the server’s own answers', () => {
    expect(whereShown(link())).toContain('every recipe that uses Dutch oven');
    expect(whereShown(link({ onRecipes: false }))).toContain('a newer link for Dutch oven');
    expect(whereShown(link({ onRecipes: false, subjectOffered: false }))).toContain('no longer offers Dutch oven');
    expect(whereShown(PEPPER)).toBe('Shown nowhere while it is off.');
  });
});

describe('the affiliate links desk (GR-09, RP.4.6)', () => {
  let api: jasmine.SpyObj<AffiliateDeskApiService>;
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
  const button = (label: string) => all<HTMLButtonElement>('button').find((candidate) => text(candidate) === label);
  const click = async (label: string) => {
    button(label)!.click();
    await render();
  };
  const openLink = async (name: string) => {
    one<HTMLButtonElement>(`button[aria-label="Edit ${name}"], button[aria-label="Read ${name}"]`).click();
    await render();
  };
  const type = async (selector: string, value: string) => {
    const field = one(selector);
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
  const pick = async (words: string, name: string) => {
    await type('#link-subject', words);
    await new Promise((resolve) => setTimeout(resolve, 300));
    await render();
    const option = all<HTMLElement>('[role=option]').find((candidate) => text(candidate).startsWith(name))!;
    option.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true }));
    option.click();
    await render();
  };
  const start = async () => {
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/admin/commerce/affiliate-links');
    await render();
  };

  beforeEach(() => {
    api = jasmine.createSpyObj<AffiliateDeskApiService>('AffiliateDeskApiService', [
      'list',
      'get',
      'subjects',
      'create',
      'save',
      'turnOff',
      'turnOn',
    ]);
    api.list.and.resolveTo(page([link(), PEPPER]));
    api.subjects.and.resolveTo(ok([{ id: 's-wok', key: 'wok', name: 'Wok' }]));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'admin/commerce/affiliate-links', component: AffiliateLinksDeskComponent }]),
        { provide: AffiliateDeskApiService, useValue: api },
      ],
    });
  });

  afterEach(() => harness.fixture.destroy());

  it('lists each link with what it is for, its shop and whether recipes show it', async () => {
    await start();
    const cards = all('pc-card').map(text);

    expect(cards.length).toBe(2);
    expect(cards[0]).toContain('ForDutch oven');
    expect(cards[0]).toContain('ShopAmazon');
    expect(cards[0]).toContain('On recipesYes');
    expect(cards[1]).toContain('Off');
    expect(cards[1]).toContain('On recipesNo');
  });

  it('asks the server again for a kind and a state, and clears both', async () => {
    await start();
    api.list.and.resolveTo(page([]));
    await choose('pc-toolbar select', 'ingredient');
    await click('Off');
    expect(api.list.calls.mostRecent().args).toEqual(['off', 'ingredient', '', null]);
    expect(text(document.body)).toContain('No link matches');

    await click('Clear filters');
    expect(api.list.calls.mostRecent().args).toEqual(['all', null, '', null]);
    expect(text(document.body)).toContain('There are no links yet');
  });

  it('adds the next page to the list and says when it could not be read', async () => {
    api.list.and.resolveTo(page([link()], { nextCursor: 'c1' }));
    await start();
    api.list.and.resolveTo(refused({ status: 503, title: 'Commerce is away.', retry: 'later' }));
    await click('Load more');
    expect(text(document.body)).toContain('Commerce is away.');

    api.list.and.resolveTo(page([PEPPER]));
    await click('Load more');
    expect(api.list.calls.mostRecent().args).toEqual(['all', null, '', 'c1']);
    expect(text(one('.pager-summary'))).toBe('Showing 2 links.');
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Edit Aranya pepper');
  });

  it('adds a link for something picked out of the catalogue, and says where it shows', async () => {
    await start();
    await click('New link');
    await pick('Wo', 'Wok');
    expect(api.subjects.calls.mostRecent().args).toEqual(['equipment', 'Wo']);
    await type('#link-product', 'Carbon steel wok');
    await type('#link-retailer', 'A shop');
    await type('#link-url', 'https://shop.example.com/wok');
    api.create.and.resolveTo(ok(link({ product: 'Carbon steel wok', subject: 'Wok' })));
    await click('Add link');

    expect(api.create).toHaveBeenCalledOnceWith({
      subjectKind: 'equipment',
      subjectId: 's-wok',
      product: 'Carbon steel wok',
      retailer: 'A shop',
      url: 'https://shop.example.com/wok',
    });
    expect(drawer()).toBeNull();
    expect(text(one('pc-notice[role=status]'))).toContain(
      'Added Carbon steel wok. Shown on every recipe that uses Wok, and in any article that names it.',
    );
  });

  it('forgets a subject that is of the other kind, and looks among that kind', async () => {
    await start();
    await openLink('Lodge pot');
    expect(one('#link-subject').value).toBe('Dutch oven');
    await choose('#link-kind', 'ingredient');

    expect(one('#link-subject').value).toBe('');
    expect(api.subjects.calls.mostRecent().args).toEqual(['ingredient', '']);
    api.save.and.resolveTo(
      refused({ status: 400, title: 'Check the highlighted fields.', fieldErrors: { subjectId: ['Choose one.'] } }),
    );
    await click('Save');
    expect(api.save.calls.mostRecent().args[1].subjectId).toBeNull();
    expect(text(drawer())).toContain('Choose one.');
  });

  it('puts a refusal beside its field and keeps everything typed', async () => {
    await start();
    await openLink('Lodge pot');
    await type('#link-url', 'http://not-safe.example');
    api.save.and.resolveTo(
      refused({
        status: 400,
        title: 'Check the highlighted fields.',
        fieldErrors: { url: ['Paste the full https address.'] },
      }),
    );
    await click('Save');

    expect(one('#link-url').getAttribute('aria-invalid')).toBe('true');
    expect(text(drawer())).toContain('Paste the full https address.');
    expect(one('#link-url').value).toBe('http://not-safe.example');
  });

  it('reads a link again when somebody else changed it first, and saves from there', async () => {
    await start();
    await openLink('Lodge pot');
    await type('#link-product', 'Mine');
    api.save.and.resolveTo(refused({ title: 'Somebody else changed this link.', retry: 'reread' }));
    api.get.and.resolveTo(ok(link({ version: 8 })));
    await click('Save');
    expect(text(drawer())).toContain('Somebody else changed this link.');
    expect(one('#link-product').value).toBe('Mine');

    api.save.and.resolveTo(ok(link({ product: 'Mine', version: 9 })));
    await click('Save');
    expect(api.save.calls.mostRecent().args).toEqual([
      'l-pot',
      jasmine.objectContaining({ version: 8, product: 'Mine' }),
    ]);
  });

  it('keeps what was typed when the drawer is closed, and turns a link off without sending it', async () => {
    await start();
    await openLink('Lodge pot');
    await type('#link-product', 'Half a thought');
    await click('Close');
    await openLink('Lodge pot');
    expect(one('#link-product').value).toBe('Half a thought');

    api.turnOff.and.resolveTo(ok(link({ state: 'off', onRecipes: false, version: 4 })));
    await click('Turn off');
    expect(api.turnOff).toHaveBeenCalledOnceWith('l-pot', 3);
    expect(api.save).not.toHaveBeenCalled();
    expect(text(one('pc-notice[role=status]'))).toContain('Turned off Lodge pot. No recipe or article shows it');
  });

  it('opens an ingredient’s link as an ingredient’s, and turns it on again', async () => {
    await start();
    await openLink('Aranya pepper');
    expect(one<HTMLSelectElement>('#link-kind').value).toBe('ingredient');
    expect(one('#link-subject').value).toBe('black pepper');
    api.turnOn.and.resolveTo(ok({ ...PEPPER, state: 'active', onRecipes: true }));
    await click('Turn on');
    expect(api.turnOn).toHaveBeenCalledOnceWith('l-pepper', 3);
  });

  it('lets a writer read a link and offers nothing to change', async () => {
    api.list.and.resolveTo(page([link({ editable: false })], { editable: false }));
    await start();
    expect(button('New link')).toBeUndefined();
    await openLink('Lodge pot');

    expect(text(drawer())).toContain('https://shop.example.com/pot?tag=x-20');
    expect(drawer().querySelector('form')).toBeNull();
    expect(button('Save')).toBeUndefined();
    expect(button('Turn off')).toBeUndefined();
    expect(api.subjects).not.toHaveBeenCalled();
  });

  it('tells somebody without a desk role why, and offers no retry', async () => {
    api.list.and.resolveTo(refused({ status: 403, title: 'Forbidden' }));
    await start();
    expect(text(document.body)).toContain('Ask a platform administrator for the role.');
    expect(button('Try again')).toBeUndefined();
  });
});
