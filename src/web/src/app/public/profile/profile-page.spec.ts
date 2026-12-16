import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER } from '../../models/account.models';
import { MadeItPicture } from '../../models/made-it.models';
import { PublicProfile } from '../../models/profile.models';
import { ProfilesApiService } from '../../services/profiles-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { ProfilePageComponent } from './profile-page.component';
import { profilePageResolver } from './profile-page.resolver';

function picture(assetId = 'p1'): MadeItPicture {
  return {
    assetId,
    width: 1200,
    height: 1200,
    altText: 'Sam in a kitchen',
    rightsHolder: null,
    attribution: null,
    sources: [
      {
        format: 'jpeg',
        mediaType: 'image/jpeg',
        srcset: '/api/v1/media/renditions/abc 640w',
        renditions: [{ id: 'abc', url: '/api/v1/media/renditions/abc', width: 640, height: 640, byteSize: 90000 }],
      },
    ],
  };
}

function profile(over: Partial<PublicProfile> = {}): PublicProfile {
  return {
    handle: 'sam-cooks',
    displayName: 'Sam',
    bio: 'Weeknight cook, bread on Sundays.',
    picture: picture(),
    publishedAt: '2026-03-02T12:00:00Z',
    figures: { recipeCount: 2, reviewCount: 1, madeItCount: 1 },
    recipes: {
      recipes: [
        {
          recipeId: 'r1',
          title: 'Sam’s soup',
          slug: 'sams-soup',
          publishedAt: '2026-04-01T12:00:00Z',
          rating: 4.5,
          ratingCount: 12,
        },
      ],
      nextCursor: null,
    },
    reviews: {
      reviews: [
        {
          id: 'v1',
          recipeId: 'r2',
          recipeTitle: 'Chana masala',
          recipeSlug: 'chana-masala',
          stars: 5,
          body: 'Made it twice this week.',
          publishedAt: '2026-05-01T12:00:00Z',
        },
      ],
      nextCursor: null,
    },
    madeIts: {
      madeIts: [
        {
          id: 'm1',
          recipeId: 'r2',
          recipeTitle: 'Chana masala',
          recipeSlug: 'chana-masala',
          madeOn: '2026-05-01',
          note: 'Doubled the garlic.',
          publishedAt: '2026-05-01T12:00:00Z',
          photos: [picture('a2')],
        },
      ],
      nextCursor: null,
    },
    ...over,
  };
}

const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

/** Nobody is signed in: a public page's personal panels say nothing, and the recipe box asks nothing. */
const signedOut: SessionState = { status: 'signed-out' };

describe('A cook’s public profile (RP.3.9)', () => {
  let api: jasmine.SpyObj<ProfilesApiService>;
  let harness: RouterTestingHarness;

  beforeEach(() => {
    api = jasmine.createSpyObj<ProfilesApiService>('ProfilesApiService', [
      'getProfile',
      'getRecipes',
      'getReviews',
      'getMadeIts',
    ]);
  });

  afterEach(() => harness?.fixture.destroy());

  async function open(handle = 'sam-cooks'): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([
          {
            path: 'profiles/:handle',
            resolve: { profile: profilePageResolver },
            component: ProfilePageComponent,
          },
          { path: 'recipes/:slug', children: [] },
        ]),
        { provide: ProfilesApiService, useValue: api },
        { provide: SessionService, useValue: { session: () => signedOut, ensureChecked: () => Promise.resolve() } },
      ],
    });

    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(`/profiles/${handle}`);
    harness.fixture.detectChanges();
    return harness.routeNativeElement!;
  }

  async function settle(): Promise<void> {
    for (let round = 0; round < 8; round++) {
      await harness.fixture.whenStable();
      await Promise.resolve();
      harness.fixture.detectChanges();
    }
  }

  it('draws the name, the sentence and every section the server answered', async () => {
    api.getProfile.and.resolveTo({ ok: true, value: profile() });

    const el = await open();

    expect(text(el.querySelector('h1'))).toBe('Sam');
    expect(text(el)).toContain('Weeknight cook, bread on Sundays.');
    expect(text(el)).toContain('@sam-cooks');
    expect(text(el)).toContain('Sharing recipes on PantryCooks since March 2026');

    // The server's own figures, said in words rather than as bare numbers.
    expect(text(el)).toContain('2 recipes');
    expect(text(el)).toContain('1 review');
    expect(text(el)).toContain('1 check-in');

    // Each section's first page is in the render: the page reads with JavaScript off.
    expect(text(el)).toContain('Sam’s soup');
    expect(text(el)).toContain('Made it twice this week.');
    expect(text(el)).toContain('Doubled the garlic.');

    // And the two areas later prompts fill say what they are waiting for.
    expect(text(el)).toContain('No public collections yet');
    expect(text(el)).toContain('No badges yet');
  });

  it('says what each empty section means rather than drawing an empty shelf', async () => {
    api.getProfile.and.resolveTo({
      ok: true,
      value: profile({
        figures: { recipeCount: 0, reviewCount: 0, madeItCount: 0 },
        recipes: { recipes: [], nextCursor: null },
        reviews: { reviews: [], nextCursor: null },
        madeIts: { madeIts: [], nextCursor: null },
      }),
    });

    const el = await open();

    expect(text(el)).toContain('No published recipes yet');
    expect(text(el)).toContain('No reviews yet');
    expect(text(el)).toContain('Nothing shown yet');
  });

  it('answers a handle with no public profile as a page that does not exist, and says nothing about why', async () => {
    api.getProfile.and.resolveTo({
      ok: false,
      problem: {
        status: 404,
        code: 'community.profile.not_found',
        title: 'There is no such profile.',
        fieldErrors: {},
        retry: 'none',
      },
    });

    const el = await open('nobody');

    expect(text(el.querySelector('h1'))).toBe('There is no such cook here');

    // Waiting, refused and never taken all answer alike: the page cannot say which, and does not try.
    expect(text(el)).not.toContain('moderator');
    expect(text(el)).not.toContain('refused');
  });

  it('says a profile could not be loaded and offers to try again', async () => {
    api.getProfile.and.resolveTo({ ok: false, problem: NO_ANSWER });

    const el = await open();

    expect(text(el.querySelector('h1'))).toBe('This profile could not be loaded');
    expect(text(el)).toContain('Try again');
  });

  it('reads the next page of a section in the browser and keeps what is on screen', async () => {
    api.getProfile.and.resolveTo({
      ok: true,
      value: profile({
        recipes: { recipes: profile().recipes.recipes, nextCursor: 'cursor-1' },
      }),
    });

    api.getRecipes.and.resolveTo({
      ok: true,
      value: {
        recipes: [
          {
            recipeId: 'r9',
            title: 'A later soup',
            slug: 'a-later-soup',
            publishedAt: '2026-03-01T12:00:00Z',
            rating: null,
            ratingCount: 0,
          },
        ],
        nextCursor: null,
      },
    });

    const el = await open();

    const more = Array.from(el.querySelectorAll('button')).find((button) => text(button).includes('Show more recipes'));
    expect(more).toBeDefined();

    more!.click();
    await settle();

    expect(api.getRecipes).toHaveBeenCalledWith('sam-cooks', 'cursor-1');
    expect(text(el)).toContain('Sam’s soup');
    expect(text(el)).toContain('A later soup');
  });

  it('says a later page failed and keeps the cards it has', async () => {
    api.getProfile.and.resolveTo({
      ok: true,
      value: profile({ recipes: { recipes: profile().recipes.recipes, nextCursor: 'cursor-1' } }),
    });
    api.getRecipes.and.resolveTo({ ok: false, problem: NO_ANSWER });

    const el = await open();

    Array.from(el.querySelectorAll('button'))
      .find((button) => text(button).includes('Show more recipes'))!
      .click();
    await settle();

    expect(text(el)).toContain('couldn’t load more recipes');
    expect(text(el)).toContain('Sam’s soup');
  });

  it('writes the page’s head and its ProfilePage data from what the server answered', async () => {
    api.getProfile.and.resolveTo({ ok: true, value: profile() });

    await open();

    const document = harness.fixture.nativeElement.ownerDocument as Document;
    expect(document.title).toBe('Sam · PantryCooks');

    const canonical = document.querySelector('link[rel="canonical"]')?.getAttribute('href');
    expect(canonical).toContain('/profiles/sam-cooks');

    const data = JSON.parse(document.querySelector('script[type="application/ld+json"]')?.textContent ?? '{}');
    expect(data['@type']).toBe('ProfilePage');
    expect(data['mainEntity']['@type']).toBe('Person');
    expect(data['mainEntity']['name']).toBe('Sam');

    // Only what the page itself shows: the name, the sentence and the picture a moderator passed. A crawler is told
    // exactly what a reader is told, and no more — no address, no account id, and nothing of their recipes or
    // reviews, each of which has a page of its own.
    expect(data['mainEntity']['description']).toBe('Weeknight cook, bread on Sundays.');
    expect(Object.keys(data['mainEntity']).sort()).toEqual(['@id', '@type', 'description', 'image', 'name', 'url']);
    expect(Object.keys(data).sort()).toEqual([
      '@context',
      '@id',
      '@type',
      'dateCreated',
      'isPartOf',
      'mainEntity',
      'url',
    ]);
  });
});
