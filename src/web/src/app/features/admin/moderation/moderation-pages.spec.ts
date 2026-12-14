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

const DETAIL: ModerationItemDetail = { item: SOUP, decisions: [] };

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
      }),
    );

    await press('Ask for changes');

    expect(api.decide).toHaveBeenCalledWith('i1', 1, 'changes-requested', 'The method stops halfway.');
    expect(text()).toContain('Changes asked for: Courgette soup.');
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
