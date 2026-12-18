import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../../models/account.models';
import { ContributorDesk, DeskContributor } from '../../../../models/contributor.models';
import { EditorialItem } from '../../../../models/editorial.models';
import { EditorialApiService } from '../../../../services/editorial-api.service';
import { ContributorsComponent } from './contributors.component';

const PAGE: EditorialItem = {
  id: 'c1',
  kind: 'contributor',
  state: 'draft',
  title: 'Ana Reyes',
  slug: 'ana-reyes',
  summary: 'Ana writes about bread.',
  writerAccountId: 'a1',
  byline: [],
  createdAt: '2026-12-10T09:00:00Z',
  updatedAt: '2026-12-10T09:00:00Z',
  scheduledFor: null,
  publishedAt: null,
  version: 1,
  available: [{ verb: 'submit', needsNote: false, needsInstant: false }],
  editable: true,
};

const ANA: DeskContributor = {
  item: PAGE,
  origin: 'staff',
  externalUrl: null,
  mine: true,
  claimed: true,
};

const JO: DeskContributor = {
  item: {
    ...PAGE,
    id: 'c2',
    state: 'published',
    title: 'Jo Fenwick',
    slug: 'jo-fenwick',
    summary: 'Jo publishes Weeknight Bakes.',
    publishedAt: '2026-12-11T09:00:00Z',
    version: 7,
    available: [],
    editable: false,
  },
  origin: 'pantrypress',
  externalUrl: 'https://weeknightbakes.example/about',
  mine: false,
  claimed: false,
};

const DESK: ContributorDesk = { contributors: [ANA, JO], nextCursor: 'bmV4dA' };

const ok = <T>(value: T): Outcome<T> => ({ ok: true, value });

function refused(status: number, code: string, title: string, fieldErrors: Record<string, string[]> = {}) {
  const retry = status === 409 ? 'reread' : status === 503 ? 'later' : 'none';
  const problem: Problem = { status, code, title, fieldErrors, retry };
  return { ok: false, problem } as Outcome<never>;
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('the desk’s contributors (ED-09, RP.4.3)', () => {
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
    await harness.navigateByUrl('/admin/cms/contributors');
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
  const field = (id: string) => document.querySelector<HTMLInputElement | HTMLTextAreaElement>(`#${id}`)!;
  const type = async (id: string, value: string) => {
    const control = field(id);
    control.value = value;
    control.dispatchEvent(new Event('input'));
    await render();
  };

  beforeEach(async () => {
    api = jasmine.createSpyObj<EditorialApiService>('EditorialApiService', [
      'listContributors',
      'getContributor',
      'createContributor',
      'saveContributor',
    ]);
    api.listContributors.and.resolveTo(ok(DESK));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'admin/cms/contributors', component: ContributorsComponent }]),
        { provide: EditorialApiService, useValue: api },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  it('shows every contributor with the state and the origin the server gave', async () => {
    await open();

    expect(api.listContributors).toHaveBeenCalledWith(null, null);
    expect([...page().querySelectorAll<HTMLElement>('.person-name')].map((row) => row.textContent?.trim())).toEqual([
      'Ana Reyes',
      'Jo Fenwick',
    ]);
    expect(text()).toContain('PantryCooks staff');
    expect(text()).toContain('PantryPress creator');
    expect(text()).toContain('Draft');
    expect(text()).toContain('Published');
  });

  it('links the public page only where the desk has published it', async () => {
    await open();

    // The restriction, as the page draws it: a draft has no page to visit, so there is no link to one.
    const links = [...page().querySelectorAll<HTMLAnchorElement>('a')].filter(
      (link) => link.textContent?.trim() === 'See the page',
    );

    expect(links.length).toBe(1);
    expect(links[0].getAttribute('href')).toBe('/contributors/jo-fenwick');
  });

  it('writes a contributor’s page, with whose byline it is read from the session', async () => {
    await open();
    api.createContributor.and.resolveTo(ok(ANA));

    await press('New contributor');
    await type('contributor-name', 'Ana Reyes');
    await type('contributor-slug', 'ana-reyes');
    await type('contributor-bio', 'Ana writes about bread.');
    await press('Write the page');

    expect(api.createContributor).toHaveBeenCalledWith({
      name: 'Ana Reyes',
      slug: 'ana-reyes',
      bio: 'Ana writes about bread.',
      origin: 'staff',
      externalUrl: null,

      // `mine` is a claim about the caller, never an account id: the server reads the account from the session.
      mine: false,
    });
    expect(text()).toContain('An editor passes it before it is public.');
  });

  it('saves the address on screen rather than a blank, because an omission keeps the current one', async () => {
    await open();
    api.saveContributor.and.resolveTo(ok(ANA));

    await press('Open');
    await type('contributor-name', 'Ana Reyes-Ward');
    await press('Save');

    expect(api.saveContributor).toHaveBeenCalledWith('c1', {
      version: 1,
      name: 'Ana Reyes-Ward',
      slug: 'ana-reyes',
      bio: 'Ana writes about bread.',
      origin: 'staff',
      externalUrl: null,
      mine: true,
    });
  });

  it('leaves whose byline a page is alone when it is somebody else’s', async () => {
    // A page an account holds that is not the caller's: `claimed` without `mine`.
    const theirs: DeskContributor = { ...ANA, mine: false, claimed: true };
    api.listContributors.and.resolveTo(ok({ contributors: [theirs], nextCursor: null }));
    api.saveContributor.and.resolveTo(ok(theirs));

    await open();
    await press('Open');

    // The choice is not offered, and the save says nothing about it: whose byline a page is, is that account's own
    // to set and to let go, and an editor fixing a name must not un-claim it as a side effect.
    expect(everywhere()).toContain('This page is somebody else’s own byline.');
    expect(document.querySelector('pc-checkbox')).toBeNull();

    await type('contributor-name', 'Ana Reyes-Ward');
    await press('Save');

    expect(api.saveContributor).toHaveBeenCalledWith('c1', {
      version: 1,
      name: 'Ana Reyes-Ward',
      slug: 'ana-reyes',
      bio: 'Ana writes about bread.',
      origin: 'staff',
      externalUrl: null,
      mine: null,
    });
  });

  it('says a draft has no page yet and sends the moves to the desk', async () => {
    await open();

    await press('Open');

    expect(everywhere()).toContain('Nothing is at this address while the page is not published');
    expect(everywhere()).toContain('Take it through the workflow on the desk');
  });

  it('reads a page the whole desk may read and offers no Save for one it may not write', async () => {
    await open();

    const reads = [...document.querySelectorAll<HTMLButtonElement>('button')].filter(
      (candidate) => candidate.textContent?.trim() === 'Read',
    );
    reads[0].click();
    await render();

    // The server's `editable`, never this page's reading of the state.
    expect(everywhere()).toContain('Jo publishes Weeknight Bakes.');
    expect(button('Save')).toBeUndefined();
  });

  it('says what the server refused, on the field it is about', async () => {
    await open();
    api.createContributor.and.resolveTo(
      refused(400, 'editorial.contributor.invalid', 'That is not an address.', { slug: ['Lower-case letters.'] }),
    );

    await press('New contributor');
    await type('contributor-name', 'Ana Reyes');
    await type('contributor-slug', 'Ana Reyes');
    await press('Write the page');

    expect(everywhere()).toContain('Lower-case letters.');
  });

  it('tells somebody without a desk role why, and offers no retry', async () => {
    api.listContributors.and.resolveTo(refused(403, 'editorial.item.forbidden', 'Not yours.'));

    await open();

    expect(text()).toContain('This page is for the editorial desk.');
    expect(button('Try again')).toBeUndefined();
  });

  it('keeps what was typed when the drawer is closed and brings it back', async () => {
    await open();

    await press('Open');
    await type('contributor-bio', 'Ana writes about sourdough.');
    await press('Close');
    await press('Open');

    expect(field('contributor-bio').value).toBe('Ana writes about sourdough.');
  });
});
