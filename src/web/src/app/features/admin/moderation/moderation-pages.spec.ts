import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../../models/account.models';
import { ModerationItem, ModerationItemDetail, ModerationQueue } from '../../../models/moderation.models';
import { ModerationApiService } from '../../../services/moderation-api.service';
import { ModerationQueueComponent } from './queue/moderation-queue.component';

const SOUP: ModerationItem = {
  id: 'i1',
  kind: 'recipe-submission',
  subjectService: 'recipes',
  subjectId: 'r1',
  subjectVersion: 3,
  title: 'Courgette soup',
  authorAccountId: 'a1',
  submittedAt: '2026-12-10T09:00:00Z',
  queuedAt: '2026-12-10T09:00:00Z',
  state: 'pending',
  decision: null,
  reason: null,
  decidedByAccountId: null,
  decidedAt: null,
  version: 1,
};

const REFUSED: ModerationItem = {
  ...SOUP,
  id: 'i2',
  title: 'Someone else’s recipe',
  state: 'rejected',
  decision: 'rejected',
  reason: 'It is someone else’s recipe.',
  decidedByAccountId: 'm1',
  decidedAt: '2026-12-11T09:00:00Z',
  version: 2,
};

const QUEUE: ModerationQueue = { items: [SOUP, REFUSED], nextCursor: 'bmV4dA', waitingCount: 1 };

const DETAIL: ModerationItemDetail = { item: SOUP, decisions: [], review: null, madeIt: null };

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

describe('the moderation queue (RP.3.2)', () => {
  let api: jasmine.SpyObj<ModerationApiService>;
  let harness: RouterTestingHarness;

  const page = () => harness.routeNativeElement as HTMLElement;
  const everywhere = () => `${page().textContent ?? ''} ${document.body.textContent ?? ''}`.replace(/\s+/g, ' ');
  const text = () => page().textContent?.replace(/\s+/g, ' ') ?? '';
  const render = async () => {
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    await settle();
    harness.detectChanges();
  };
  const open = async () => {
    await harness.navigateByUrl('/admin/moderation');
    await render();
  };
  /** A drawer moves itself to `<body>`, so its buttons are looked for there as well. */
  const button = (label: string) =>
    [...document.querySelectorAll<HTMLButtonElement>('button')].find(
      (candidate) => candidate.textContent?.trim() === label,
    )!;
  const press = async (label: string) => {
    button(label).click();
    await render();
  };

  beforeEach(async () => {
    api = jasmine.createSpyObj<ModerationApiService>('ModerationApiService', ['list', 'get', 'decide']);
    api.list.and.resolveTo(ok(QUEUE));
    api.get.and.resolveTo(ok(DETAIL));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'admin/moderation', component: ModerationQueueComponent }]),
        { provide: ModerationApiService, useValue: api },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  it('shows what is waiting, oldest first, with the kind, the state and the count the server gave', async () => {
    await open();

    expect(api.list).toHaveBeenCalledWith('pending', null, null);
    expect([...page().querySelectorAll<HTMLElement>('.entry-title')].map((entry) => entry.textContent?.trim())).toEqual(
      ['Courgette soup', 'Someone else’s recipe'],
    );
    expect(text()).toContain('1 waiting');
    expect(text()).toContain('Recipe');
    expect(text()).toContain('Refused');
    expect(text()).toContain('Showing the first 2 items.');
  });

  it('narrows by state and by kind, each as its own read', async () => {
    await open();

    await press('Approved');
    expect(api.list).toHaveBeenCalledWith('approved', null, null);

    const kinds = page().querySelector<HTMLSelectElement>('select')!;
    kinds.value = 'report';
    kinds.dispatchEvent(new Event('change'));
    await render();

    expect(api.list).toHaveBeenCalledWith('approved', 'report', null);
  });

  it('pages on with the cursor the server gave', async () => {
    await open();
    api.list.and.resolveTo(ok({ items: [], nextCursor: null, waitingCount: 1 }));

    await press('Load more');

    expect(api.list).toHaveBeenCalledWith('pending', null, 'bmV4dA');
  });

  it('reviews an item in a drawer, which reads its decisions beside what the list holds', async () => {
    await open();

    await press('Review');

    expect(api.get).toHaveBeenCalledWith('i1');
    expect(everywhere()).toContain('Courgette soup');
    expect(everywhere()).toContain('Approve');
    expect(everywhere()).toContain('Ask for changes');

    // The queue holds no part of the thing itself: the service that owns it answers for its content (PC-259).
    expect(everywhere()).toContain('are the recipes service’s');
  });

  it('draws a review’s words, because approving words nobody could read would be a rubber stamp', async () => {
    api.get.and.resolveTo(
      ok({
        item: { ...SOUP, kind: 'review', subjectService: 'community', title: 'Good with less sugar.' },
        decisions: [],
        review: {
          stars: 4,
          body: 'Good with less sugar, and I left out the cream.',
          bodyState: 'pending',
          recipeId: 'r1',
          recipeTitle: 'Courgette soup',
          recipeSlug: 'courgette-soup',
        },
        madeIt: null,
      }),
    );

    await open();
    await press('Review');

    expect(everywhere()).toContain('Good with less sugar, and I left out the cream.');

    // Community owns the review, so it reads one in full and calls nobody: what PC-259 forbids is reading another
    // service's content.
    expect(everywhere()).not.toContain('are the recipes service’s');
  });

  it('draws a check-in’s note and its photographs, because a photograph nobody saw cannot be judged', async () => {
    api.get.and.resolveTo(
      ok({
        item: { ...SOUP, kind: 'made-it', subjectService: 'community', title: 'Doubled the garlic.' },
        decisions: [],
        review: null,
        madeIt: {
          note: 'Doubled the garlic and it was perfect.',
          contentState: 'pending',
          madeOn: '2026-12-02',
          recipeId: 'r1',
          recipeTitle: 'Courgette soup',
          recipeSlug: 'courgette-soup',
          photos: [
            {
              assetId: 'a1',
              width: 1600,
              height: 1200,
              altText: 'A bowl of green soup',
              rightsHolder: null,
              attribution: null,
              sources: [
                {
                  format: 'jpeg',
                  mediaType: 'image/jpeg',
                  srcset: '/api/v1/media/renditions/abc 640w',
                  renditions: [
                    { id: 'abc', url: '/api/v1/media/renditions/abc', width: 640, height: 480, byteSize: 90000 },
                  ],
                },
              ],
            },
          ],
        },
      }),
    );

    await open();
    await press('Review');

    expect(everywhere()).toContain('Doubled the garlic and it was perfect.');

    // The picture itself, with the intrinsic size that holds its space and the uploader's own words.
    const img = document.querySelector<HTMLImageElement>('.subject-photos img')!;
    expect(img.getAttribute('width')).toBe('1600');
    expect(img.getAttribute('alt')).toBe('A bowl of green soup');
    expect(everywhere()).not.toContain('are the recipes service’s');
  });

  it('records a decision at the version it read, and says what it did', async () => {
    await open();
    await press('Review');

    const reason = document.querySelector<HTMLTextAreaElement>('#moderation-reason')!;
    reason.value = 'The method stops halfway.';
    reason.dispatchEvent(new Event('input'));
    await render();

    const changes = [...document.querySelectorAll<HTMLInputElement>('input[name="moderation-decision"]')][2];
    changes.click();
    await render();

    api.decide.and.resolveTo(
      ok({
        item: {
          ...SOUP,
          state: 'changes-requested',
          decision: 'changes-requested',
          reason: 'The method stops halfway.',
          version: 2,
        },
        decisions: [],
        review: null,
        madeIt: null,
      }),
    );

    await press('Ask for changes');

    expect(api.decide).toHaveBeenCalledWith('i1', 1, 'changes-requested', 'The method stops halfway.');
    expect(text()).toContain('Changes asked for: Courgette soup.');
  });

  it('keeps a refusal’s words when the drawer is closed, because nothing else holds them', async () => {
    await open();
    await press('Review');

    const why = document.querySelector<HTMLTextAreaElement>('#moderation-reason')!;
    why.value = 'The method stops halfway.';
    why.dispatchEvent(new Event('input'));
    await render();

    // Escape, the scrim and Close all shut the drawer. A refusal's reason is the one thing in it the server cannot
    // answer again, so it comes back with the item (`.claude/rules/frontend.md`: unsaved edits survive).
    await press('Close');
    expect(document.querySelector('#moderation-reason')).toBeNull();

    await press('Review');
    expect(document.querySelector<HTMLTextAreaElement>('#moderation-reason')!.value).toBe('The method stops halfway.');
  });

  it('says on the reason field that a refusal the server would not take needs words', async () => {
    await open();
    await press('Review');

    const refuse = [...document.querySelectorAll<HTMLInputElement>('input[name="moderation-decision"]')][1];
    refuse.click();
    await render();

    api.decide.and.resolveTo(
      refused(
        400,
        'community.moderation-item.decision.invalid',
        'Say why, in your own words: the author is shown it.',
        {
          reason: ['Say why it was refused.'],
        },
      ),
    );

    await press('Refuse');

    expect(everywhere()).toContain('Say why it was refused.');
  });

  it('says in words that the queue is a moderator’s, and offers no retry, when the server refuses', async () => {
    api.list.and.resolveTo(refused(403, 'forbidden', 'Forbidden'));

    await open();

    expect(text()).toContain('This page is for moderators.');
    expect(button('Try again')).toBeUndefined();
  });

  it('says nothing is waiting when the queue is empty', async () => {
    api.list.and.resolveTo(ok({ items: [], nextCursor: null, waitingCount: 0 }));

    await open();

    expect(text()).toContain('Nothing is waiting');
  });
});
