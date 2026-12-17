import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER } from '../../models/account.models';
import { MyReview, RecipeReviews } from '../../models/review.models';
import { ReviewsApiService } from '../../services/reviews-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { RecipeReviewsComponent } from './recipe-reviews.component';
import { YourRatingPanelComponent } from './your-rating-panel.component';

function reviews(over: Partial<RecipeReviews> = {}): RecipeReviews {
  return {
    recipeId: 'r1',
    rating: { average: 4.5, ratingCount: 12, reviewCount: 2 },
    reviews: [
      // One writer has a public profile and one has not: a byline is read from the profile its owner chose to
      // publish (CM-08, RP.3.9).
      {
        id: 'v1',
        stars: 5,
        body: 'Made it twice this week.',
        publishedAt: '2026-12-02T12:00:00Z',
        author: { handle: 'sam-cooks', displayName: 'Sam' },
      },
      { id: 'v2', stars: 4, body: 'Good with less sugar.', publishedAt: '2026-12-01T12:00:00Z', author: null },
    ],
    nextCursor: null,
    ...over,
  };
}

function mine(over: Partial<MyReview> = {}): MyReview {
  return {
    recipeId: 'r1',
    stars: 4,
    body: null,
    bodyState: 'none',
    reason: null,
    publishedBody: null,
    updatedAt: '2026-12-02T12:00:00Z',
    rating: { average: 4.5, ratingCount: 12, reviewCount: 2 },
    ...over,
  };
}

const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

describe('The recipe page’s reviews (RP.3.7)', () => {
  let api: jasmine.SpyObj<ReviewsApiService>;
  let harness: RouterTestingHarness;

  beforeEach(() => {
    api = jasmine.createSpyObj<ReviewsApiService>('ReviewsApiService', ['getReviews', 'getMyReview', 'writeMyReview']);
  });

  afterEach(() => harness?.fixture.destroy());

  async function settle(): Promise<void> {
    for (let round = 0; round < 8; round++) {
      await harness.fixture.whenStable();
      await Promise.resolve();
      harness.fixture.detectChanges();
    }
  }

  describe('what other cooks said', () => {
    @Component({
      imports: [RecipeReviewsComponent],
      template: '<pc-recipe-reviews recipeId="r1" [read]="read()" />',
    })
    class Host {
      readonly read = signal<RecipeReviews | null>(reviews());
    }

    async function open(read: RecipeReviews | null = reviews()): Promise<HTMLElement> {
      TestBed.configureTestingModule({
        providers: [
          provideRouter([{ path: 'recipes/soup', component: Host }]),
          { provide: ReviewsApiService, useValue: api },
        ],
      });

      harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/recipes/soup');
      harness.routeDebugElement!.componentInstance.read.set(read);
      harness.fixture.detectChanges();
      return harness.routeNativeElement!;
    }

    it('draws the server’s figures and the published words', async () => {
      const el = await open();

      // The figure is the server's, read as a sentence; the page works nothing out.
      expect(text(el)).toContain('4.5 out of 5, from 12 ratings');
      expect(text(el)).toContain('Made it twice this week.');
      expect(el.querySelectorAll('li').length).toBe(2);
    });

    it('names a writer with a public profile and links to it, and nobody else', async () => {
      const el = await open();

      // A byline is read from the profile its owner chose to publish (CM-08, RP.3.9, which closes PC-329): one of
      // these two writers has one, and the other is as nameless as every review was before profiles existed.
      const bylines = Array.from(el.querySelectorAll('.by'));
      expect(bylines.length).toBe(1);
      expect(text(bylines[0])).toContain('Sam');
      expect(bylines[0].querySelector('a')?.getAttribute('href')).toBe('/profiles/sam-cooks');

      // The avatar beside the name is decorative: the name is already in the text beside it.
      expect(bylines[0].querySelector('pc-avatar')?.getAttribute('aria-hidden')).toBe('true');
    });

    it('says a recipe has no ratings rather than drawing nought stars', async () => {
      const el = await open(reviews({ rating: { average: null, ratingCount: 0, reviewCount: 0 }, reviews: [] }));

      expect(text(el)).toContain('No ratings yet');
      expect(text(el)).toContain('Nobody has written about this recipe yet.');
      expect(el.querySelector('pc-rating')).toBeNull();
    });

    it('says the reviews could not be loaded, and the rest of the page is still a page', async () => {
      const el = await open(null);

      expect(text(el)).toContain('couldn’t load the reviews');
      expect(el.querySelectorAll('li').length).toBe(0);
    });

    it('reads the next page in the browser when a cook asks for more', async () => {
      api.getReviews.and.resolveTo({
        ok: true,
        value: reviews({
          reviews: [{ id: 'v3', stars: 3, body: 'A bit salty.', publishedAt: '2026-11-30T12:00:00Z', author: null }],
          nextCursor: null,
        }),
      });

      const el = await open(reviews({ nextCursor: 'cursor-1' }));
      const more = el.querySelector<HTMLButtonElement>('button[pcButton]')!;

      expect(text(more)).toBe('Show more reviews');
      more.click();
      await settle();

      expect(api.getReviews).toHaveBeenCalledOnceWith('r1', 'cursor-1');
      expect(text(el)).toContain('A bit salty.');
      expect(el.querySelectorAll('li').length).toBe(3);
      expect(el.querySelector('button[pcButton]')).toBeNull();
    });

    it('says so when more reviews could not be read, and keeps the ones it has', async () => {
      api.getReviews.and.resolveTo({ ok: false, problem: NO_ANSWER });

      const el = await open(reviews({ nextCursor: 'cursor-1' }));
      el.querySelector<HTMLButtonElement>('button[pcButton]')!.click();
      await settle();

      expect(text(el.querySelector('pc-notice[tone="error"]'))).toContain('couldn’t load more reviews');
      expect(el.querySelectorAll('li').length).toBe(2);
    });
  });

  describe('what a signed-in reader is shown (CM-13, RP.3.10)', () => {
    @Component({
      imports: [RecipeReviewsComponent],
      template: '<pc-recipe-reviews recipeId="r1" [read]="read()" />',
    })
    class Host {
      readonly read = signal<RecipeReviews | null>(reviews());
    }

    async function open(
      status: SessionState['status'],
      read: RecipeReviews | null = reviews({ nextCursor: 'cursor-1' }),
    ): Promise<HTMLElement> {
      const session = signal<SessionState>(
        status === 'signed-in' ? { status: 'signed-in', displayName: 'Rob' } : { status },
      );

      TestBed.configureTestingModule({
        providers: [
          provideRouter([{ path: 'recipes/soup', component: Host }]),
          { provide: ReviewsApiService, useValue: api },
          { provide: SessionService, useValue: { session, ensureChecked: () => Promise.resolve() } },
        ],
      });

      harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/recipes/soup');
      harness.routeDebugElement!.componentInstance.read.set(read);
      harness.fixture.detectChanges();
      await settle();
      return harness.routeNativeElement!;
    }

    it('reads its first page again for a signed-in visitor, because a block is theirs alone', async () => {
      // The server renders this page without a session, so it cannot leave out a cook this reader has blocked
      // (`.claude/rules/gateway.md`). The browser asks again and shows that answer instead.
      api.getReviews.and.resolveTo({
        ok: true,
        value: reviews({ reviews: [reviews().reviews[1]], nextCursor: null }),
      });

      const el = await open('signed-in');

      expect(api.getReviews).toHaveBeenCalledOnceWith('r1');
      expect(text(el)).not.toContain('Made it twice this week.');
      expect(el.querySelectorAll('li').length).toBe(1);

      // The server's cursor goes with its page: the browser's answer says whether there is more.
      expect(el.querySelector('button[pcButton]')).toBeNull();
    });

    it('asks nothing for a signed-out visitor, whose page is the public one', async () => {
      const el = await open('signed-out');

      expect(api.getReviews).not.toHaveBeenCalled();
      expect(el.querySelectorAll('li').length).toBe(2);
    });

    it('keeps what a cook has already read past', async () => {
      // "Show more" first, then the re-read lands. Replacing page one under pages already read would show a row
      // twice, so the later answer is dropped.
      type Answer = Awaited<ReturnType<typeof api.getReviews>>;
      let resolveReread: ((value: Answer) => void) | null = null;

      api.getReviews.and.callFake((_recipeId: string, cursor: string | null = null) =>
        cursor === null
          ? new Promise<Answer>((resolve) => (resolveReread = resolve))
          : Promise.resolve<Answer>({
              ok: true,
              value: reviews({
                reviews: [
                  { id: 'v3', stars: 3, body: 'A bit salty.', publishedAt: '2026-11-30T12:00:00Z', author: null },
                ],
                nextCursor: null,
              }),
            }),
      );

      const el = await open('signed-in');
      el.querySelector<HTMLButtonElement>('button[pcButton]')!.click();
      await settle();

      expect(el.querySelectorAll('li').length).toBe(3);

      resolveReread!({ ok: true, value: reviews({ reviews: [], nextCursor: null }) });
      await settle();

      expect(el.querySelectorAll('li').length).toBe(3);
    });
  });

  describe('your rating', () => {
    let session: ReturnType<typeof signal<SessionState>>;

    @Component({
      imports: [YourRatingPanelComponent],
      template: '<pc-your-rating-panel recipeId="r1" />',
    })
    class Host {}

    async function open(status: SessionState['status'] = 'signed-in'): Promise<HTMLElement> {
      session = signal<SessionState>(status === 'signed-in' ? { status: 'signed-in', displayName: 'Rob' } : { status });

      TestBed.configureTestingModule({
        providers: [
          provideRouter([{ path: 'recipes/soup', component: Host }]),
          { provide: ReviewsApiService, useValue: api },
          { provide: SessionService, useValue: { session, ensureChecked: () => Promise.resolve() } },
        ],
      });

      harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/recipes/soup');
      await settle();
      return harness.routeNativeElement!;
    }

    it('asks a visitor to sign in, and asks the server nothing about anyone', async () => {
      const el = await open('signed-out');

      expect(text(el)).toContain('Sign in to rate this recipe');
      expect(el.querySelector<HTMLAnchorElement>('a[pcButton]')!.getAttribute('href')).toBe('/app/account/sign-in');
      expect(api.getMyReview).not.toHaveBeenCalled();
    });

    it('reads a signed-in cook’s own rating and offers it back to them', async () => {
      api.getMyReview.and.resolveTo({ ok: true, value: mine({ stars: 4, body: 'Lovely.', bodyState: 'published' }) });

      const el = await open();

      expect(api.getMyReview).toHaveBeenCalledOnceWith('r1');
      expect(el.querySelector<HTMLTextAreaElement>('textarea')!.value).toBe('Lovely.');
      expect(text(el)).toContain('Your review is on this page.');
    });

    it('saves the stars and says the words are with the moderators', async () => {
      api.getMyReview.and.resolveTo({ ok: true, value: mine({ stars: null }) });
      api.writeMyReview.and.resolveTo({ ok: true, value: mine({ stars: 5, body: 'Great.', bodyState: 'pending' }) });

      const el = await open();
      el.querySelectorAll<HTMLInputElement>('input[type="radio"]')[4].click();
      el.querySelector<HTMLTextAreaElement>('textarea')!.value = 'Great.';
      el.querySelector<HTMLTextAreaElement>('textarea')!.dispatchEvent(new Event('input'));
      harness.fixture.detectChanges();

      const save = Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]')).at(-1)!;
      save.click();
      await settle();

      expect(api.writeMyReview).toHaveBeenCalledOnceWith('r1', 5, 'Great.');
      expect(text(el)).toContain('Your words are with the moderators. Your stars are already counted.');
    });

    it('shows the moderator’s own words when a review was not published', async () => {
      api.getMyReview.and.resolveTo({
        ok: true,
        value: mine({ bodyState: 'rejected', body: 'Buy my book', reason: 'Reviews are not for advertising.' }),
      });

      const el = await open();

      expect(text(el)).toContain('Reviews are not for advertising.');
      expect(text(el)).toContain('Your stars still count.');
    });

    it('says what went wrong when the save was refused, and keeps what was typed', async () => {
      api.getMyReview.and.resolveTo({ ok: true, value: mine({ stars: null }) });
      api.writeMyReview.and.resolveTo({
        ok: false,
        problem: {
          ...NO_ANSWER,
          code: 'community.review.too_many.unprocessable',
          title: 'You have written 20 reviews today.',
        },
      });

      const el = await open();
      el.querySelectorAll<HTMLInputElement>('input[type="radio"]')[2].click();
      harness.fixture.detectChanges();

      Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]')).at(-1)!.click();
      await settle();

      expect(text(el.querySelector('pc-notice[tone="error"]'))).toContain('You have written 20 reviews today.');
    });

    it('offers no save until a cook has chosen stars', async () => {
      api.getMyReview.and.resolveTo({ ok: true, value: mine({ stars: null }) });

      const el = await open();
      const save = Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]')).at(-1)!;

      expect(save.disabled).toBeTrue();
    });
  });
});
