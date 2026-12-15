import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCardGridComponent,
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcListShellComponent,
  PcListShellState,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcStatusPillComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../models/account.models';
import { AuthorModerationItem, SubmissionAllowance, SubmissionSummary } from '../../models/submission.models';
import { SubmissionsApiService } from '../../services/submissions-api.service';
import { DECISION_WORDS, STATUS_WORDS, statusTone, submissionRefusal } from './submission-words';

/**
 * A cook's own recipes (CM-01, RP.3.5), a library: the head with "Write a recipe", then every recipe this account
 * has written — drafts, those with the moderators, those published and those refused — newest change first.
 *
 * Two services answer it and the page shows one thing. Recipes says where each recipe stands
 * (`/api/v1/me/submissions`); Community says what a moderator decided and, for a refusal or a request for changes,
 * why (`/api/v1/me/moderation/decisions`), because the words stay in the service where they were written (PC-305).
 * A reason that has not arrived is simply absent: the row still says the state the owning service holds.
 */
@Component({
  selector: 'pc-submissions',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe,
    RouterLink,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCardGridComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcStatusPillComponent,
  ],
  templateUrl: './submissions.component.html',
  styleUrl: './submissions.component.scss',
})
export class SubmissionsComponent {
  private readonly api = inject(SubmissionsApiService);

  protected readonly statusWords = STATUS_WORDS;
  protected readonly decisionWords = DECISION_WORDS;
  protected readonly statusTone = statusTone;

  protected readonly items = signal<readonly SubmissionSummary[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly allowance = signal<SubmissionAllowance | null>(null);
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);
  protected readonly loadingMore = signal(false);

  /** What a moderator decided about each recipe, by its id: Community's half of the answer. */
  protected readonly decisions = signal<ReadonlyMap<string, AuthorModerationItem>>(new Map());

  protected readonly errorMessage = computed(() =>
    submissionRefusal(this.problem(), 'Your recipes could not be loaded.'),
  );

  /** Whether another recipe may be started, as the server's own figures say. */
  protected readonly canStart = computed(() => {
    const left = this.allowance();
    return left === null || left.draftsOpen < left.draftLimit;
  });

  /** Said when no more may be started, in the server's figures and nobody else's. */
  protected readonly draftLimitSaid = computed(() => {
    const left = this.allowance();
    return left === null || left.draftsOpen < left.draftLimit
      ? ''
      : `You have ${left.draftsOpen} recipes started and not sent, which is as many as PantryCooks keeps at once. ` +
          'Finish or send one before starting another.';
  });

  constructor() {
    void this.load();
  }

  /** The reason a moderator gave about this recipe, or '' when there is none to show. */
  protected reasonFor(recipeId: string): string {
    return this.decisions().get(recipeId)?.reason ?? '';
  }

  /** What was decided about this recipe, or '' while nothing has been. */
  protected decisionFor(recipeId: string): string {
    const decided = this.decisions().get(recipeId)?.decision;
    return decided ? this.decisionWords[decided] : '';
  }

  protected async load(): Promise<void> {
    this.listState.set('loading');
    this.problem.set(null);

    const page = await this.api.list();
    if (!page.ok) {
      this.problem.set(page.problem);
      this.listState.set('error');
      return;
    }

    this.items.set(page.value.items);
    this.nextCursor.set(page.value.nextCursor);
    this.allowance.set(page.value.allowance);
    this.listState.set(page.value.items.length === 0 ? 'empty' : 'ready');

    // The words, from the service that holds them. A page that cannot reach Community still shows every recipe and
    // its state: the reason is the part that is missing, not the list (`.claude/rules/frontend.md`, degraded state).
    void this.loadDecisions();
  }

  protected async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor || this.loadingMore()) return;

    this.loadingMore.set(true);
    const page = await this.api.list(cursor);
    this.loadingMore.set(false);

    if (!page.ok) {
      this.problem.set(page.problem);
      return;
    }

    this.items.update((items) => [...items, ...page.value.items]);
    this.nextCursor.set(page.value.nextCursor);
    this.allowance.set(page.value.allowance);
    void this.loadDecisions();
  }

  private async loadDecisions(): Promise<void> {
    const decided = await this.api.decisions();
    if (!decided.ok) return;

    // Newest first, so the first row about a recipe is the decision in force on it.
    const byRecipe = new Map<string, AuthorModerationItem>();
    for (const item of decided.value.items) {
      if (!byRecipe.has(item.subjectId)) byRecipe.set(item.subjectId, item);
    }

    this.decisions.set(byRecipe);
  }
}
