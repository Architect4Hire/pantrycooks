import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../models/account.models';
import { EditorialDesk, EditorialItem, EditorialItemDetail, EditorialVerb } from '../../../models/editorial.models';
import { EditorialApiService } from '../../../services/editorial-api.service';
import { CmsDeskComponent } from './desk/cms-desk.component';

const DRAFT: EditorialItem = {
  id: 'p1',
  kind: 'article',
  state: 'draft',
  title: 'Braising, explained',
  slug: 'braising-explained',
  summary: 'Low, slow and covered.',
  writerAccountId: 'a1',
  createdAt: '2026-12-10T09:00:00Z',
  updatedAt: '2026-12-10T09:00:00Z',
  scheduledFor: null,
  publishedAt: null,
  version: 1,
  available: [{ verb: 'submit', needsNote: false, needsInstant: false }],
  editable: true,
};

const PUBLISHED: EditorialItem = {
  ...DRAFT,
  id: 'p2',
  state: 'published',
  title: 'Winter stews',
  slug: 'winter-stews',
  publishedAt: '2026-12-11T09:00:00Z',
  version: 6,
  available: [],
  editable: false,
};

const DESK: EditorialDesk = { items: [DRAFT, PUBLISHED], nextCursor: 'bmV4dA' };

const DETAIL: EditorialItemDetail = { item: DRAFT, reviewNote: 'Tighten the standfirst.' };

const ok = <T>(value: T): Outcome<T> => ({ ok: true, value });

function refused(
  status: number,
  code: string,
  title: string,
  fieldErrors: Record<string, string[]> = {},
): Outcome<never> {
  const retry = status === 409 ? 'reread' : status === 503 ? 'later' : 'none';
  const problem: Problem = { status, code, title, fieldErrors, retry };
  return { ok: false, problem };
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('the editorial desk (AD-01, RP.4.1)', () => {
  let api: jasmine.SpyObj<EditorialApiService>;
  let harness: RouterTestingHarness;

  const page = () => harness.routeNativeElement as HTMLElement;
  const text = () => page().textContent?.replace(/\s+/g, ' ') ?? '';
  const everywhere = () => `${page().textContent ?? ''} ${document.body.textContent ?? ''}`.replace(/\s+/g, ' ');
  const render = async () => {
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    await settle();
    harness.detectChanges();
  };
  const open = async () => {
    await harness.navigateByUrl('/admin/cms');
    await render();
  };
  /** A drawer moves itself to `<body>`, so its controls are looked for there as well. */
  const button = (label: string) =>
    [...document.querySelectorAll<HTMLButtonElement>('button')].find(
      (candidate) => candidate.textContent?.trim() === label,
    )!;
  const press = async (label: string) => {
    button(label).click();
    await render();
  };
  /** The library's choice group draws a real radio per option, labelled by the move's words. */
  const radio = (label: string) =>
    [...document.querySelectorAll<HTMLLabelElement>('pc-choice-group label')]
      .find((candidate) => candidate.textContent?.includes(label))!
      .querySelector<HTMLInputElement>('input')!;
  const move = (verb: EditorialVerb, needsNote = false, needsInstant = false) => ({ verb, needsNote, needsInstant });

  beforeEach(async () => {
    api = jasmine.createSpyObj<EditorialApiService>('EditorialApiService', ['list', 'get', 'create', 'save', 'move']);
    api.list.and.resolveTo(ok(DESK));

    // Answered per piece, as the server answers it: the drawer reads the piece it was opened on.
    api.get.and.callFake((id: string) =>
      Promise.resolve(id === PUBLISHED.id ? ok({ item: PUBLISHED, reviewNote: null }) : ok(DETAIL)),
    );

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'admin/cms', component: CmsDeskComponent }]),
        { provide: EditorialApiService, useValue: api },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  it('shows every piece with the kind and the state the server gave', async () => {
    await open();

    expect(api.list).toHaveBeenCalledWith(null, null, null);
    expect([...page().querySelectorAll<HTMLElement>('.entry-title')].map((entry) => entry.textContent?.trim())).toEqual(
      ['Braising, explained', 'Winter stews'],
    );
    expect(text()).toContain('Article');
    expect(text()).toContain('Draft');
    expect(text()).toContain('Published');
    expect(text()).toContain('Showing the first 2 pieces.');
  });

  it('narrows by state and by kind, each as its own read', async () => {
    await open();

    await press('Approved');
    expect(api.list).toHaveBeenCalledWith('approved', null, null);

    const kinds = page().querySelector<HTMLSelectElement>('select')!;
    kinds.value = 'menu';
    kinds.dispatchEvent(new Event('change'));
    await render();

    expect(api.list).toHaveBeenCalledWith('approved', 'menu', null);
  });

  it('pages on with the cursor the server gave', async () => {
    await open();
    api.list.and.resolveTo(ok({ items: [], nextCursor: null }));

    await press('Load more');

    expect(api.list).toHaveBeenCalledWith(null, null, 'bmV4dA');
  });

  it('offers only the moves the server said this caller may take', async () => {
    await open();

    // The draft's own `available` is one move; the published piece's is none. The page draws the server's answer and
    // works nothing out from the state (`.claude/rules/frontend.md`).
    await press('Open');
    expect(everywhere()).toContain('Send for review');
    expect(everywhere()).not.toContain('Publish now');

    await press('Close');

    const buttons = [...page().querySelectorAll<HTMLButtonElement>('button')].filter(
      (candidate) => candidate.textContent?.trim() === 'Open',
    );
    buttons[1].click();
    await render();

    expect(everywhere()).toContain('There is nothing for you to do to this piece');
  });

  it('reads the editor’s words beside what the list holds, and shows them to its writer', async () => {
    await open();
    await press('Open');

    expect(api.get).toHaveBeenCalledWith('p1');
    expect(everywhere()).toContain('Tighten the standfirst.');
  });

  it('takes a move from the version the piece was read at', async () => {
    await open();
    await press('Open');

    radio('Send for review').click();
    await render();

    api.move.and.resolveTo(ok({ item: { ...DRAFT, state: 'in-review', version: 2, available: [] }, reviewNote: null }));
    await press('Send for review');

    expect(api.move).toHaveBeenCalledWith('p1', 1, 'submit', null, null);
    expect(text()).toContain('with an editor');
  });

  it('asks for words when the server’s move needs them, and shows the field error it answers', async () => {
    api.get.and.resolveTo(
      ok({ item: { ...DRAFT, state: 'in-review', available: [move('request-changes', true)] }, reviewNote: null }),
    );
    await open();
    await press('Open');

    radio('Ask for changes').click();
    await render();

    expect(document.querySelector('#cms-note')).not.toBeNull();

    api.move.and.resolveTo(
      refused(400, 'editorial.item.transition.invalid', 'Say what has to change.', {
        note: ['Its writer reads them.'],
      }),
    );
    await press('Ask for changes');

    expect(everywhere()).toContain('Its writer reads them.');
  });

  it('asks for an instant when a piece is scheduled, and sends it as one', async () => {
    api.get.and.resolveTo(
      ok({ item: { ...DRAFT, state: 'approved', available: [move('schedule', false, true)] }, reviewNote: null }),
    );
    await open();
    await press('Open');

    radio('Schedule').click();
    await render();

    const field = document.querySelector<HTMLInputElement>('#cms-publish-at')!;
    field.value = '2027-01-01T09:00';
    field.dispatchEvent(new Event('input'));
    await render();

    api.move.and.resolveTo(ok({ item: { ...DRAFT, state: 'scheduled' }, reviewNote: null }));
    await press('Schedule');

    const sent = api.move.calls.mostRecent().args;
    expect(sent[2]).toBe('schedule');
    expect(sent[4]).toBe(new Date('2027-01-01T09:00').toISOString());
  });

  it('writes a draft and says so', async () => {
    await open();
    await press('Write a piece');

    const title = document.querySelector<HTMLInputElement>('#cms-new-title')!;
    title.value = 'Stock';
    title.dispatchEvent(new Event('input'));

    const slug = document.querySelector<HTMLInputElement>('#cms-new-slug')!;
    slug.value = 'stock-from-scratch';
    slug.dispatchEvent(new Event('input'));
    await render();

    api.create.and.resolveTo(ok({ item: { ...DRAFT, title: 'Stock' }, reviewNote: null }));
    await press('Write the draft');

    expect(api.create).toHaveBeenCalledWith('article', 'Stock', 'stock-from-scratch', null);
    expect(text()).toContain('Draft written: Stock.');
  });

  it('keeps what was typed when a drawer is closed, rather than making somebody type it again', async () => {
    await open();
    await press('Write a piece');

    const title = document.querySelector<HTMLInputElement>('#cms-new-title')!;
    title.value = 'Stock';
    title.dispatchEvent(new Event('input'));
    await render();

    await press('Cancel');
    await press('Write a piece');

    expect(document.querySelector<HTMLInputElement>('#cms-new-title')!.value).toBe('Stock');

    // And a draft's own fields, which the drawer it is read in can change.
    await press('Cancel');
    await press('Open');

    const edited = document.querySelector<HTMLInputElement>('#cms-title')!;
    edited.value = 'Braising, revisited';
    edited.dispatchEvent(new Event('input'));
    await render();

    await press('Close');
    await press('Open');

    expect(document.querySelector<HTMLInputElement>('#cms-title')!.value).toBe('Braising, revisited');
  });

  it('says when the piece could not be read in full, rather than showing it as having no editor’s note', async () => {
    api.get.and.resolveTo(refused(503, 'editorial.unavailable', 'Editorial is not answering.'));
    await open();
    await press('Open');

    // The list's own row is still drawn; this is the degraded state beside it.
    expect(everywhere()).toContain('Editorial is not answering.');
    expect(button('Try again')).toBeDefined();
  });

  it('reads the piece again when the server says the version is stale', async () => {
    await open();
    await press('Open');

    radio('Send for review').click();
    await render();

    api.get.calls.reset();
    api.move.and.resolveTo(
      refused(409, 'editorial.item.stale.conflict', 'Somebody else changed this piece while you were reading it.'),
    );
    await press('Send for review');

    // A stale version is a sentence *and* a way forward: the piece is read again, so the next attempt carries the
    // version the server actually holds.
    expect(api.get).toHaveBeenCalledWith('p1');
    expect(everywhere()).toContain('Somebody else changed this piece');
  });

  it('shows a taken slug on the field the server named', async () => {
    await open();
    await press('Write a piece');

    api.create.and.resolveTo(
      refused(409, 'editorial.item.slug.conflict', 'Another piece of the same kind already has that slug.', {
        slug: ['Choose another.'],
      }),
    );
    await press('Write the draft');

    expect(everywhere()).toContain('Choose another.');
  });

  it('says in words when the desk is not this person’s, and offers no retry', async () => {
    api.list.and.resolveTo(refused(403, 'editorial.item.forbidden', 'Forbidden'));
    await open();

    expect(text()).toContain('This page is for the editorial desk');
    expect(button('Try again')).toBeUndefined();
  });

  it('leaves the fields fixed when the server says the piece is not editable', async () => {
    api.get.and.resolveTo(ok({ item: PUBLISHED, reviewNote: null }));
    api.list.and.resolveTo(ok({ items: [PUBLISHED], nextCursor: null }));
    await open();
    await press('Open');

    expect(document.querySelector('#cms-title')).toBeNull();
    expect(everywhere()).toContain('Its fields are fixed in this state');
  });
});
