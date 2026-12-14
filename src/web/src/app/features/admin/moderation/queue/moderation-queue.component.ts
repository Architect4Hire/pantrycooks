import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcBadgeComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCardGridComponent,
  PcChipComponent,
  PcChipGroupComponent,
  PcDrawerComponent,
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcFieldComponent,
  PcListShellComponent,
  PcListShellState,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSelectFieldComponent,
  PcStatusPillComponent,
  PcToolbarComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../../models/account.models';
import {
  MODERATION_KINDS,
  ModerationDecision,
  ModerationItem,
  ModerationItemDetail,
  ModerationKind,
  ModerationStateFilter,
} from '../../../../models/moderation.models';
import { ModerationApiService } from '../../../../services/moderation-api.service';
import {
  DECISION_SENTENCES,
  DECISION_WORDS,
  KIND_WORDS,
  STATE_WORDS,
  kindTone,
  moderationRefusal,
  needsReason,
  stateTone,
} from '../moderation-words';

const STATES: readonly { readonly value: ModerationStateFilter; readonly label: string }[] = [
  { value: 'pending', label: 'Waiting' },
  { value: 'approved', label: 'Approved' },
  { value: 'rejected', label: 'Refused' },
  { value: 'changes-requested', label: 'Changes asked for' },
  { value: 'all', label: 'All' },
];

const DECISIONS: readonly ModerationDecision[] = ['approved', 'rejected', 'changes-requested'];

/**
 * The moderation queue (RP.3.2, AD-02), a library: the head, a toolbar to choose a state and a kind, and the items
 * a page at a time, oldest first, with "Load more". Reviewing one opens a drawer — the decision is not part of this
 * page's own form (`.claude/rules/frontend.md`, "Page shapes").
 *
 * Nothing user-generated is public until a person has passed it here. Who may see the queue is the server's: the
 * routes answer only the `Moderator` role, and a refusal is said on the page rather than guessed from anything the
 * browser holds. The queue holds no part of the thing being judged: the service that owns it answers for its content,
 * and reading a submitted recipe in place arrives with the submission form (PC-259).
 */
@Component({
  selector: 'pc-moderation-queue',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe,
    RouterLink,
    PcBackLinkComponent,
    PcBadgeComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCardGridComponent,
    PcChipComponent,
    PcChipGroupComponent,
    PcDrawerComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcFieldComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSelectFieldComponent,
    PcStatusPillComponent,
    PcToolbarComponent,
  ],
  templateUrl: './moderation-queue.component.html',
  styleUrl: './moderation-queue.component.scss',
})
export class ModerationQueueComponent {
  private readonly api = inject(ModerationApiService);

  protected readonly states = STATES;
  protected readonly decisions = DECISIONS;
  protected readonly kinds = MODERATION_KINDS;
  protected readonly kindWords = KIND_WORDS;
  protected readonly stateWords = STATE_WORDS;
  protected readonly decisionWords = DECISION_WORDS;
  protected readonly decisionSentences = DECISION_SENTENCES;
  protected readonly kindTone = kindTone;
  protected readonly stateTone = stateTone;
  protected readonly needsReason = needsReason;

  protected readonly state = signal<ModerationStateFilter>('pending');
  protected readonly kind = signal<ModerationKind | null>(null);
  protected readonly items = signal<readonly ModerationItem[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly waitingCount = signal(0);
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);

  protected readonly loadingMore = signal(false);
  protected readonly moreProblem = signal<Problem | null>(null);
  /** Said once a page has arrived: how many are shown, and whether there are more. */
  protected readonly summary = signal('');

  /** The item being reviewed in the drawer, or null when it is shut. */
  protected readonly reviewing = signal<ModerationItemDetail | null>(null);
  protected readonly decision = signal<ModerationDecision>('approved');
  protected readonly reason = signal('');
  protected readonly deciding = signal(false);
  protected readonly decisionProblem = signal<Problem | null>(null);
  /** What the page just did, said once in its one place for it. */
  protected readonly notice = signal('');

  protected readonly filtered = computed(() => this.state() !== 'pending' || this.kind() !== null);
  protected readonly errorMessage = computed(() =>
    moderationRefusal(this.problem(), 'The moderation queue could not be loaded.'),
  );

  /** The reason's field error, or '' — the server's words where it has refused on that field. */
  protected readonly reasonError = computed(() => this.decisionProblem()?.fieldErrors['reason']?.[0] ?? '');
  protected readonly decisionMessage = computed(() =>
    moderationRefusal(this.decisionProblem(), 'The decision could not be recorded.'),
  );

  /** Newest request wins: an answer to a filter the moderator has since changed is dropped. */
  private generation = 0;

  constructor() {
    void this.load();
  }

  protected showState(state: ModerationStateFilter): void {
    if (this.state() === state) return;
    this.state.set(state);
    void this.load();
  }

  protected showKind(kind: string): void {
    this.kind.set(kind === '' ? null : (kind as ModerationKind));
    void this.load();
  }

  protected clearFilters(): void {
    this.state.set('pending');
    this.kind.set(null);
    void this.load();
  }

  protected review(item: ModerationItem): void {
    this.decision.set('approved');
    this.reason.set('');
    this.decisionProblem.set(null);
    this.notice.set('');

    // Opened with what the list already holds, so the drawer draws at once; the history arrives beside it.
    this.reviewing.set({ item, decisions: [] });
    void this.loadDetail(item.id);
  }

  protected closeReview(): void {
    this.reviewing.set(null);
    this.decisionProblem.set(null);
  }

  protected async decide(): Promise<void> {
    const reviewing = this.reviewing();
    if (!reviewing || this.deciding()) return;

    const reason = this.reason().trim();
    this.deciding.set(true);
    this.decisionProblem.set(null);

    const decided = await this.api.decide(
      reviewing.item.id,
      reviewing.item.version,
      this.decision(),
      reason === '' ? null : reason,
    );

    this.deciding.set(false);

    if (!decided.ok) {
      this.decisionProblem.set(decided.problem);
      return;
    }

    const item = decided.value.item;
    this.reviewing.set(null);
    this.notice.set(`${this.stateWords[item.state]}: ${item.title}.`);

    // The row says what the server now holds, and the waiting count is read again with the page.
    this.items.update((items) => items.map((row) => (row.id === item.id ? item : row)));
    void this.load();
  }

  protected async load(): Promise<void> {
    const generation = ++this.generation;
    this.listState.set('loading');
    this.problem.set(null);
    this.moreProblem.set(null);

    const page = await this.api.list(this.state(), this.kind(), null);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.problem.set(page.problem);
      this.listState.set('error');
      return;
    }

    this.items.set(page.value.items);
    this.nextCursor.set(page.value.nextCursor);
    this.waitingCount.set(page.value.waitingCount);
    this.listState.set(page.value.items.length === 0 ? 'empty' : 'ready');
    this.summarise();
  }

  protected async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor || this.loadingMore()) return;
    const generation = this.generation;

    this.loadingMore.set(true);
    this.moreProblem.set(null);
    const page = await this.api.list(this.state(), this.kind(), cursor);
    this.loadingMore.set(false);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.moreProblem.set(page.problem);
      return;
    }

    this.items.update((items) => [...items, ...page.value.items]);
    this.nextCursor.set(page.value.nextCursor);
    this.waitingCount.set(page.value.waitingCount);
    this.summarise();
  }

  private async loadDetail(id: string): Promise<void> {
    const detail = await this.api.get(id);
    if (detail.ok && this.reviewing()?.item.id === id) this.reviewing.set(detail.value);
  }

  private summarise(): void {
    const count = this.items().length;
    const noun = count === 1 ? 'item' : 'items';
    this.summary.set(this.nextCursor() ? `Showing the first ${count} ${noun}.` : `Showing ${count} ${noun}.`);
  }
}
