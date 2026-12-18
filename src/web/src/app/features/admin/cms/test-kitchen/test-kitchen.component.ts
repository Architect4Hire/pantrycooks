import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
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
  PcFormSectionComponent,
  PcListShellComponent,
  PcListShellState,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSearchFieldComponent,
  PcStatusPillComponent,
  PcToolbarComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../../models/account.models';
import {
  RECIPE_TEST_STATES,
  RecipeTest,
  RecipeTestState,
  RecipeTestSubject,
} from '../../../../models/recipe-test.models';
import { RecipeTestsApiService } from '../../../../services/recipe-tests-api.service';
import { deskRefusal } from '../cms-words';
import { TEST_STATE_WORDS, testRefusal, testStateTone } from '../test-kitchen-words';

/**
 * The test kitchen (ED-01, RP.4.2), a library: the verdicts this kitchen has recorded, a page at a time, newest
 * change first. Finding a recipe by the address on its page, and recording what the kitchen found, open a drawer — a
 * verdict is not part of this page's own form (`.claude/rules/frontend.md`, "Page shapes").
 *
 * **Whether this caller may write is the server's answer.** Each verdict arrives with `editable`, worked out from the
 * caller's own roles: the four editorial roles read this page, and the test kitchen alone records and withdraws. The
 * page draws that and decides nothing.
 *
 * The date is the server's too. A verdict's own page does not exist, because a verdict is a fact about a recipe's
 * page rather than a thing with a page of its own.
 */
@Component({
  selector: 'pc-test-kitchen',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe,
    RouterLink,
    PcBackLinkComponent,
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
    PcFormSectionComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSearchFieldComponent,
    PcStatusPillComponent,
    PcToolbarComponent,
  ],
  templateUrl: './test-kitchen.component.html',
  styleUrl: './test-kitchen.component.scss',
})
export class TestKitchenComponent {
  private readonly api = inject(RecipeTestsApiService);

  protected readonly states = RECIPE_TEST_STATES;
  protected readonly stateWords = TEST_STATE_WORDS;
  protected readonly stateTone = testStateTone;

  protected readonly state = signal<RecipeTestState | null>(null);
  protected readonly tests = signal<readonly RecipeTest[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);

  protected readonly loadingMore = signal(false);
  protected readonly moreProblem = signal<Problem | null>(null);
  /** Said once a page has arrived: how many are shown, and whether there are more. */
  protected readonly summary = signal('');
  /** What the page just did, said once in its one place for it. */
  protected readonly notice = signal('');

  /** What is typed into "Find a recipe", and what the last search found. */
  protected readonly slug = signal('');
  protected readonly finding = signal(false);
  protected readonly findProblem = signal<Problem | null>(null);

  /** The recipe open in the drawer, with the verdict it carries, or null when the drawer is shut. */
  protected readonly open = signal<RecipeTestSubject | null>(null);
  protected readonly notes = signal('');
  protected readonly working = signal(false);
  protected readonly writeProblem = signal<Problem | null>(null);

  /**
   * What has been typed about a recipe and not yet recorded, by recipe id. Kept so that closing the drawer — by
   * Escape, by the scrim or by Close — destroys nothing the server cannot answer again
   * (`.claude/rules/frontend.md`: unsaved edits survive a recoverable error).
   */
  private readonly typed = new Map<string, string>();

  protected readonly errorMessage = computed(() =>
    deskRefusal(this.problem(), 'The test kitchen could not be loaded.'),
  );
  protected readonly moreMessage = computed(() => deskRefusal(this.moreProblem(), 'The next page could not be read.'));
  protected readonly findMessage = computed(() => testRefusal(this.findProblem()));
  protected readonly writeMessage = computed(() => testRefusal(this.writeProblem()));
  protected readonly fieldError = computed(() => (field: string) => this.writeProblem()?.fieldErrors[field]?.[0] ?? '');

  /** The verdict in the drawer, which is the recipe's own or none. */
  protected readonly openTest = computed(() => this.open()?.test ?? null);

  /**
   * A mark the recipe carries with no verdict of this desk's behind it: one RP.1.7's interim route left, or the
   * development library's. Said, so a tester is not told a recipe is untested that every reader sees a badge on.
   */
  protected readonly unrecordedMark = computed(() => {
    const open = this.open();
    return open !== null && open.test === null && open.markedAt !== null ? open.markedAt : null;
  });

  /**
   * Whether this caller may write, which is the server's answer and never this page's: it travels on the recipe the
   * drawer was opened on, so a recipe nothing has been said about answers it too.
   */
  protected readonly mayWrite = computed(() => this.open()?.editable ?? false);

  /** Newest request wins: an answer to a filter the page has since changed is dropped. */
  private generation = 0;

  constructor() {
    void this.load();
  }

  protected show(state: RecipeTestState | null): void {
    if (this.state() === state) return;
    this.state.set(state);
    void this.load();
  }

  /** Finds the recipe the typed address names and opens the drawer on it. */
  protected async find(): Promise<void> {
    const slug = this.slug().trim();
    if (slug === '' || this.finding()) return;

    this.finding.set(true);
    this.findProblem.set(null);
    this.notice.set('');

    const found = await this.api.findRecipe(slug);
    this.finding.set(false);

    if (!found.ok) {
      this.findProblem.set(found.problem);
      return;
    }

    this.openOn(found.value);
  }

  /** Opens the drawer on a verdict already on the list, without asking Recipes again. */
  protected openVerdict(test: RecipeTest): void {
    this.openOn({
      recipeId: test.recipeId,
      title: test.recipeTitle,
      slug: test.recipeSlug,
      status: '',
      test,
      editable: test.editable,
      markedAt: test.testedAt,
    });
  }

  private openOn(subject: RecipeTestSubject): void {
    this.writeProblem.set(null);
    this.notice.set('');
    this.notes.set(this.typed.get(subject.recipeId) ?? subject.test?.notes ?? '');
    this.open.set(subject);
  }

  protected closeDrawer(): void {
    const open = this.open();

    if (open !== null) {
      const notes = this.notes();
      if (notes.trim() !== (open.test?.notes ?? '')) {
        this.typed.set(open.recipeId, notes);
      } else {
        this.typed.delete(open.recipeId);
      }
    }

    this.open.set(null);
    this.writeProblem.set(null);
  }

  /** Records the kitchen's verdict from the version it was read at — 0 for a recipe it has never recorded. */
  protected async record(): Promise<void> {
    const open = this.open();
    if (!open || this.working()) return;

    this.working.set(true);
    this.writeProblem.set(null);

    const notes = this.notes().trim();
    const recorded = await this.api.record(open.recipeId, open.test?.version ?? 0, notes === '' ? null : notes);

    this.working.set(false);

    if (!recorded.ok) {
      await this.refuse(recorded.problem, open);
      return;
    }

    this.typed.delete(open.recipeId);
    this.open.set(null);
    this.notice.set(`Recorded: ${recorded.value.recipeTitle} is tested.`);
    void this.reload();
  }

  /** Takes the verdict back. */
  protected async withdraw(): Promise<void> {
    const open = this.open();
    const carried = this.openTest();
    if (!open || !carried || this.working()) return;

    this.working.set(true);
    this.writeProblem.set(null);

    const withdrawn = await this.api.withdraw(open.recipeId, carried.version);

    this.working.set(false);

    if (!withdrawn.ok) {
      await this.refuse(withdrawn.problem, open);
      return;
    }

    this.typed.delete(open.recipeId);
    this.open.set(null);
    this.notice.set(`Withdrawn: ${withdrawn.value.recipeTitle} no longer carries the mark.`);
    void this.reload();
  }

  /**
   * Says why a write was refused and, where the server says to read the record again, does so — so a stale version is
   * a sentence *and* a way forward rather than a dead end (`.claude/rules/api-contract.md`, the `retry` advice).
   */
  private async refuse(problem: Problem, open: RecipeTestSubject): Promise<void> {
    this.writeProblem.set(problem);

    if (problem.retry === 'reread') {
      const again = await this.api.findRecipe(open.slug);
      if (again.ok && this.open()?.recipeId === open.recipeId) {
        this.open.set(again.value);
        this.notes.set(again.value.test?.notes ?? '');
      }

      void this.reload();
    }
  }

  /** Reads the page again without emptying it: the verdict that just changed stays on screen. */
  private reload(): Promise<void> {
    return this.load(true);
  }

  protected async load(quiet = false): Promise<void> {
    const generation = ++this.generation;
    if (!quiet || this.tests().length === 0) this.listState.set('loading');
    this.problem.set(null);
    this.moreProblem.set(null);

    const page = await this.api.list(this.state(), null);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.problem.set(page.problem);
      this.listState.set('error');
      return;
    }

    this.tests.set(page.value.tests);
    this.nextCursor.set(page.value.nextCursor);
    this.listState.set(page.value.tests.length === 0 ? 'empty' : 'ready');
    this.summarise();
  }

  protected async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor || this.loadingMore()) return;
    const generation = this.generation;

    this.loadingMore.set(true);
    this.moreProblem.set(null);
    const page = await this.api.list(this.state(), cursor);
    this.loadingMore.set(false);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.moreProblem.set(page.problem);
      return;
    }

    this.tests.update((tests) => [...tests, ...page.value.tests]);
    this.nextCursor.set(page.value.nextCursor);
    this.summarise();
  }

  private summarise(): void {
    const count = this.tests().length;
    const noun = count === 1 ? 'recipe' : 'recipes';
    this.summary.set(this.nextCursor() ? `Showing the first ${count} ${noun}.` : `Showing ${count} ${noun}.`);
  }
}
