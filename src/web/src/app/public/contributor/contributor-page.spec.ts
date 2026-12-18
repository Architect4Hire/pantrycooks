import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER } from '../../models/account.models';
import { PublicContributor } from '../../models/contributor.models';
import { ContributorsApiService } from '../../services/contributors-api.service';
import { ContributorPageComponent } from './contributor-page.component';
import { contributorPageResolver } from './contributor-page.resolver';

function contributor(over: Partial<PublicContributor> = {}): PublicContributor {
  return {
    slug: 'ana-reyes',
    name: 'Ana Reyes',
    bio: 'Ana writes about bread.',
    origin: 'staff',
    externalUrl: null,
    publishedAt: '2026-03-02T12:00:00Z',
    ...over,
  };
}

const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

describe('A contributor’s public page (ED-09, RP.4.3)', () => {
  let api: jasmine.SpyObj<ContributorsApiService>;
  let harness: RouterTestingHarness;

  beforeEach(() => {
    api = jasmine.createSpyObj<ContributorsApiService>('ContributorsApiService', ['getContributor']);
  });

  afterEach(() => harness?.fixture.destroy());

  async function open(slug = 'ana-reyes'): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([
          {
            path: 'contributors/:slug',
            resolve: { contributor: contributorPageResolver },
            component: ContributorPageComponent,
          },
        ]),
        { provide: ContributorsApiService, useValue: api },
      ],
    });

    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(`/contributors/${slug}`);
    harness.fixture.detectChanges();
    return harness.routeNativeElement!;
  }

  it('draws the name, the sentence under it and where they come from', async () => {
    api.getContributor.and.resolveTo({ ok: true, value: contributor() });

    const page = await open();

    expect(text(page.querySelector('h1'))).toBe('Ana Reyes');
    expect(text(page)).toContain('Ana writes about bread.');
    expect(text(page)).toContain('Writes for PantryCooks');
    expect(text(page)).toContain('On PantryCooks since March 2026');
  });

  it('credits a PantryPress creator with a link to their own site, not vouched for', async () => {
    api.getContributor.and.resolveTo({
      ok: true,
      value: contributor({ origin: 'pantrypress', externalUrl: 'https://weeknightbakes.example/about' }),
    });

    const page = await open();
    const link = [...page.querySelectorAll<HTMLAnchorElement>('a')].find((candidate) =>
      candidate.href.includes('weeknightbakes.example'),
    )!;

    expect(text(page)).toContain('Publishes on PantryPress');
    expect(link.getAttribute('rel')).toBe('nofollow noopener');
  });

  it('says there is nobody at an address the desk has not published, and indexes nothing', async () => {
    // Editorial answers one 404 for an address nobody has taken and for every page it has not published, so the page
    // says one thing too (ED-09, RP.4.3).
    api.getContributor.and.resolveTo({
      ok: false,
      problem: { status: 404, code: 'editorial.contributor.not_found', title: 'None.', fieldErrors: {}, retry: 'none' },
    });

    const page = await open('nobody-at-all');

    expect(text(page.querySelector('h1'))).toBe('There is nobody at this address');
    expect(text(page)).toContain('Nobody writes for PantryCooks at this address');
    expect(document.querySelector('meta[name="robots"]')?.getAttribute('content')).toContain('noindex');
  });

  it('says so, with a way to try again, when Editorial did not answer', async () => {
    api.getContributor.and.resolveTo({ ok: false, problem: NO_ANSWER });

    const page = await open();

    expect(text(page.querySelector('h1'))).toBe('This page could not be loaded');
    expect(text(page)).toContain('try again in a moment');
  });

  it('writes the page’s canonical URL and its ProfilePage data, with their site as sameAs', async () => {
    api.getContributor.and.resolveTo({
      ok: true,
      value: contributor({ externalUrl: 'https://anareyes.example' }),
    });

    await open();

    const canonical = document.querySelector('link[rel="canonical"]')?.getAttribute('href') ?? '';
    const data = JSON.parse(document.querySelector('script[type="application/ld+json"]')?.textContent ?? '{}');

    expect(canonical).toContain('/contributors/ana-reyes');
    expect(data['@type']).toBe('ProfilePage');
    expect(data['mainEntity']['@type']).toBe('Person');
    expect(data['mainEntity']['name']).toBe('Ana Reyes');
    expect(data['mainEntity']['sameAs']).toEqual(['https://anareyes.example']);

    // No picture is carried, and none is invented from a name (`.claude/rules/media.md`).
    expect(data['mainEntity']['image']).toBeUndefined();
  });

  it('says their work is still to come rather than drawing an empty shelf', async () => {
    api.getContributor.and.resolveTo({ ok: true, value: contributor() });

    const page = await open();

    expect(text(page)).toContain('Nothing to read here yet');
  });
});
