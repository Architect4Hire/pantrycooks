import {
  ChangeDetectionStrategy,
  ChangeDetectorRef,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { distinctUntilChanged, map, switchMap } from 'rxjs';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardGridComponent,
  PcDrawerComponent,
  PcFieldComponent,
  PcIconComponent,
  PcListShellComponent,
  PcListShellState,
  PcMenuSelectComponent,
  PcMenuSelectOption,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcRuledListComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../models/account.models';
import {
  Meal,
  MealMarker,
  MealPlanWeek,
  PlannedDay,
  PlannedMeal,
  PlannedRecipe,
  mondayOf,
  todayHere,
} from '../../models/meal-plan.models';
import { HouseholdChange, HouseholdLiveService } from '../../core/household/household-live';
import { pressKey } from '../../core/household/press-key';
import { ShoppingListSummary } from '../../models/shopping-list.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { MealPlansApiService } from '../../services/meal-plans-api.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';

/**
 * How long notices are gathered before the page reads again (RP.5.7): a cook planning three dinners in a row is one
 * change to look at, not three reads.
 */
const COALESCE_MS = 300;

/** How long after this page's own successful write a notice is taken to be its own echo, and so says nothing. */
const OWN_ECHO_MS = 1_000;

/** The menu's value for a meal nobody has marked: the server is sent `null` for it. */
const NOTHING = '';

/** A planned recipe being moved, with where it is going. */
interface Move {
  readonly slot: PlannedRecipe;
  readonly from: PlannedDay;
  readonly meal: Meal;
}

/**
 * A household's weekly meal plan (MP-01, RP.5.8), a **library of days**: seven cards, each with breakfast, lunch,
 * dinner and snack, and what is planned in each. Everybody in the household plans, moves and takes out; nobody outside
 * it is told the week exists.
 *
 * **A recipe is planned from its own page**, wherever that page is — the recipe, a search card, the recipe box — and
 * this is where the week is read. A planned meal moves by a control rather than by dragging, so a pointer and a
 * keyboard take exactly the same path (WCAG 2.2, "Dragging Movements").
 *
 * **The week is the page's to name and the server's to draw.** This is the only part that knows what day it is where
 * the cook is standing, so it works out which Monday to ask for; every word on screen — the day, its name, the date and
 * the week's own label — comes down written, because a browser formatting a date would read it in its own zone.
 *
 * It is **live** (SL-06, RP.5.7): a change anybody in the household makes reaches this page over the household's own
 * connection, which carries no content, so the page reads the week again and draws the server's answer.
 */
@Component({
  selector: 'pc-meal-plan',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    RouterLink,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardGridComponent,
    PcDrawerComponent,
    PcFieldComponent,
    PcIconComponent,
    PcListShellComponent,
    PcMenuSelectComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcRuledListComponent,
    PcTopicCardComponent,
  ],
  templateUrl: './meal-plan.component.html',
  styleUrl: './meal-plan.component.scss',
})
export class MealPlanComponent {
  private readonly plans = inject(MealPlansApiService);
  private readonly lists = inject(ShoppingListsApiService);
  private readonly households = inject(HouseholdsApiService);
  private readonly liveUpdates = inject(HouseholdLiveService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly changes = inject(ChangeDetectorRef);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** The household in the address. A move to another household's plan reuses this page, so it is read again then. */
  protected slug = '';
  /** The week in the address, or null until the page has worked out which Monday the cook is in. */
  private weekStart: string | null = null;

  protected readonly week = signal<MealPlanWeek | null>(null);
  protected readonly householdName = signal('');
  protected readonly state = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);
  protected readonly notice = signal('');
  /** What somebody else in the household has just done, said quietly beside the week (RP.5.7). */
  protected readonly live = signal('');
  /** What a move or a removal came to, when it was refused. */
  protected readonly refused = signal('');
  /** The week was changed and could not be read again, so what is drawn may be behind the household's own plan. */
  protected readonly stale = signal(false);
  /** Planned recipes with a change on its way, so a second press waits for the first. */
  protected readonly pending = signal<ReadonlySet<string>>(new Set());

  protected readonly moving = signal<Move | null>(null);
  protected readonly moveDate = signal('');
  protected readonly moveMeal = signal<Meal>('dinner');
  protected readonly moveBusy = signal(false);
  protected readonly moveProblem = signal<Problem | null>(null);

  /**
   * What a meal with nothing planned in it may be said to be (MP-13, RP.5.9): cooking (nothing marked), eating out, or
   * skipped. `NOTHING` is the menu's own value for "no mark", which the server takes as `marker: null`.
   */
  protected readonly markerOptions: readonly PcMenuSelectOption[] = [
    { value: NOTHING, label: 'Nothing planned' },
    { value: 'eating-out', label: 'Eating out' },
    { value: 'skipped', label: 'Skipped' },
  ];

  /** Meals with a mark on its way, by the cell it is about, so a second press waits for the first. */
  protected readonly marking = signal<ReadonlySet<string>>(new Set());

  // ---- The week's shopping list (MP-02, RP.5.10) ---------------------------------------------------------------

  /** The household's lists, for the drawer that builds the week into one. */
  protected readonly listChoices = signal<readonly ShoppingListSummary[]>([]);
  protected readonly building = signal(false);
  protected readonly buildOpen = signal(false);
  protected readonly buildList = signal('');
  protected readonly buildProblem = signal<Problem | null>(null);
  /** The press's own key, made when the drawer opens: a retry adds nothing more. */
  private buildKey = '';

  protected readonly buildHref = computed(() => {
    const listId = this.buildList();
    return listId ? `/households/${encodeURIComponent(this.slug)}/shopping-lists/${encodeURIComponent(listId)}` : null;
  });

  /** Today where the cook is standing: what this page marks, and nothing the server decides. */
  protected readonly today = signal(todayHere(new Date()));

  protected readonly thisWeek = computed(() => mondayOf(new Date()));

  protected readonly summary = computed(() => {
    const week = this.week();
    if (!week) return '';

    const planned =
      week.planned === 0
        ? 'Nothing planned this week yet'
        : week.planned === 1
          ? '1 meal planned this week'
          : `${week.planned} meals planned this week`;
    const marked = week.marked === 1 ? '1 you are not cooking' : `${week.marked} you are not cooking`;
    return week.marked === 0 ? `${planned}.` : `${planned}, ${marked}.`;
  });

  protected readonly moveHeading = computed(() => {
    const move = this.moving();
    return move ? `Move ${move.slot.title}` : '';
  });

  /** A change gathered but not yet read, and when this page last wrote something of its own. */
  private coalescing: ReturnType<typeof setTimeout> | null = null;
  private waiting = false;
  private wroteAt = 0;
  private said = '';
  /** Which read this page is waiting on: an older answer that lands later is dropped rather than drawn (PC-454). */
  private reads = 0;

  constructor() {
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      const household = params.get('slug') ?? '';
      // The week is kept while the next one is read, so the two buttons that walk the weeks are not unmounted under
      // the finger that pressed one; the list shell draws its skeletons over it meanwhile. Another household's plan is
      // another plan, so that is cleared.
      if (household !== this.slug) this.week.set(null);
      this.slug = household;
      this.weekStart = params.get('weekStart');
      this.householdName.set('');
      this.live.set('');
      this.today.set(todayHere(new Date()));
      void this.load();
    });

    // The household's live changes (RP.5.7), for whichever household the address names.
    this.route.paramMap
      .pipe(
        map((params) => params.get('slug') ?? ''),
        distinctUntilChanged(),
        switchMap((slug) => this.liveUpdates.watch(slug)),
        takeUntilDestroyed(),
      )
      .subscribe((change) => this.changedElsewhere(change));

    inject(DestroyRef).onDestroy(() => {
      if (this.coalescing !== null) clearTimeout(this.coalescing);
      this.coalescing = null;
    });
  }

  protected async load(): Promise<void> {
    this.state.set('loading');
    this.problem.set(null);
    this.refused.set('');

    // No week named: the Monday the cook is in, at its own address, so a reload and a link both say which week.
    if (this.weekStart === null) {
      await this.router.navigate(['/households', this.slug, 'meal-plans', this.thisWeek()], { replaceUrl: true });
      return;
    }

    const mine = ++this.reads;

    // The household's name for the head, and its lists for the build drawer, read beside the week; a week that cannot
    // be named, or whose lists could not be read, is still a week.
    const slug = this.slug;
    void this.households
      .get(slug)
      .then((answer) => answer.ok && slug === this.slug && this.householdName.set(answer.value.name));
    void this.lists.lists(slug).then((answer) => answer.ok && slug === this.slug && this.listChoices.set(answer.value));

    const read = await this.plans.week(this.slug, this.weekStart);
    if (mine !== this.reads) return;

    if (!read.ok) {
      this.problem.set(read.problem);
      this.state.set('error');
      return;
    }

    this.show(read.value);
  }

  /** Another week, at its own address. The buttons stay where they are, so the one pressed keeps the focus. */
  protected openWeek(weekStart: string | null): void {
    if (!weekStart || this.state() === 'loading') return;

    this.notice.set('');
    void this.router.navigate(['/households', this.slug, 'meal-plans', weekStart]);
  }

  protected isPending(slot: PlannedRecipe): boolean {
    return this.pending().has(slot.id);
  }

  /** A slug in a link, as the recipe page's own links encode theirs. */
  protected encoded(slug: string): string {
    return encodeURIComponent(slug);
  }

  /** What a day's card is headed, and whether it is today. */
  protected isToday(day: PlannedDay): boolean {
    return day.date === this.today();
  }

  protected openMove(day: PlannedDay, slot: PlannedRecipe, meal: Meal): void {
    if (this.isPending(slot)) return;

    this.moveProblem.set(null);
    this.moveDate.set(day.date);
    this.moveMeal.set(meal);
    this.moving.set({ slot, from: day, meal });
  }

  protected closeMove(): void {
    if (!this.moveBusy()) this.moving.set(null);
  }

  protected async saveMove(): Promise<void> {
    const move = this.moving();
    const week = this.week();
    if (!move || !week || this.moveBusy()) return;

    this.moveBusy.set(true);
    this.moveProblem.set(null);
    this.wrote();
    const mine = ++this.reads;
    const moved = await this.plans.move(this.slug, week.weekStart, move.slot.id, this.moveDate(), this.moveMeal());
    this.moveBusy.set(false);

    if (!moved.ok) {
      this.moveProblem.set(moved.problem);
      return;
    }

    // An answer for a week the cook has since left is not drawn over the one they are looking at (PC-454).
    if (!this.drawable(mine, moved.value.week)) return;

    this.show(moved.value.week);
    this.moving.set(null);
    const day = moved.value.week.days.find((row) => row.date === this.moveDate());
    const meal = day?.meals.find((row) => row.meal === this.moveMeal());
    this.notice.set(
      [
        day && meal
          ? `${move.slot.title} is now ${day.dayName}’s ${meal.name.toLowerCase()}.`
          : 'The plan was changed.',
        // What the move cost, in the server's own words: a mark on the meal it moved into (MP-13, RP.5.9).
        ...moved.value.warnings.map((warning) => warning.message),
      ].join(' '),
    );

    // The row the drawer was opened from has been drawn again in another day, so the button the drawer would hand
    // focus back to is gone: focus follows the recipe to where it landed.
    this.changes.detectChanges();
    this.host.nativeElement
      .querySelector<HTMLButtonElement>(`[data-slot="${CSS.escape(move.slot.id)}"] [data-move]`)
      ?.focus();
  }

  protected async remove(day: PlannedDay, slot: PlannedRecipe, meal: string): Promise<void> {
    const week = this.week();
    if (!week || this.isPending(slot)) return;

    this.hold(slot.id, true);
    this.refused.set('');
    this.wrote();
    const gone = await this.plans.remove(this.slug, week.weekStart, slot.id);
    this.hold(slot.id, false);

    if (!gone.ok) {
      // Somebody else may have taken it out first, which is what the cook wanted anyway; anything else is said.
      this.refused.set(gone.problem.title);
      await this.readWeek();
      return;
    }

    this.notice.set(`${slot.title} is off ${day.dayName}’s ${meal.toLowerCase()}.`);
    await this.readWeek();
  }

  /**
   * Whether an answer that has just landed is still the page's to draw: the newest read it asked for, and for the week
   * it is on. A write answered after the cook has gone to another week is dropped rather than drawn under its heading.
   */
  private drawable(mine: number, week: MealPlanWeek): boolean {
    return mine === this.reads && week.weekStart === (this.weekStart ?? week.weekStart);
  }

  /** Opens the drawer that builds the week into a list, on the list it was last built into, or the first. */
  protected openBuild(): void {
    const lists = this.listChoices();
    if (lists.length === 0) return;

    this.buildProblem.set(null);
    this.buildList.set(lists.some((list) => list.id === this.buildList()) ? this.buildList() : lists[0].id);
    this.buildKey = pressKey();
    this.buildOpen.set(true);
  }

  protected closeBuild(): void {
    if (!this.building()) this.buildOpen.set(false);
  }

  protected chooseBuildList(listId: string): void {
    // What would be sent has changed, so a press after this is a new one.
    this.buildList.set(listId);
    this.buildKey = pressKey();
  }

  /**
   * Builds the week's plan into the chosen list (MP-02, RP.5.10). The server decides what goes on it and says what it
   * came to; this page says the figures and nothing of its own.
   */
  protected async build(): Promise<void> {
    const week = this.week();
    const listId = this.buildList();
    if (!week || !listId || this.building()) return;

    this.building.set(true);
    this.buildProblem.set(null);
    const built = await this.plans.buildList(this.slug, week.weekStart, listId, this.buildKey);
    this.building.set(false);

    if (!built.ok) {
      this.buildProblem.set(built.problem);
      return;
    }

    this.buildOpen.set(false);
    this.notice.set(
      [
        this.builtWords(built.value.added, built.value.alreadyThere, built.value.recipes),
        ...built.value.warnings.map((warning) => warning.message),
      ].join(' '),
    );

    // The counts on the drawer's own choice of list come from the answer, so the next press reads true.
    this.listChoices.update((all) =>
      all.map((list) =>
        list.id === listId ? { ...list, toBuy: built.value.list.toBuy, ticked: built.value.list.ticked } : list,
      ),
    );
  }

  /** What a build came to, in words, from the server's own figures. */
  private builtWords(added: number, alreadyThere: number, recipes: number): string {
    if (recipes === 0) return 'Nothing is planned this week, so nothing went on the list.';
    if (added === 0) {
      return alreadyThere === 0 ? 'There was nothing to add.' : 'Everything this week asks for is on the list already.';
    }

    const things = added === 1 ? '1 thing' : `${added} things`;
    const from = recipes === 1 ? '1 recipe' : `${recipes} recipes`;
    return alreadyThere === 0
      ? `Added ${things} from ${from}.`
      : `Added ${things} from ${from}; the rest was on the list already.`;
  }

  /** Which menu answer a meal is showing: its mark, or "Nothing planned". */
  protected markerOf(meal: PlannedMeal): string {
    return meal.marker ?? NOTHING;
  }

  protected isMarking(day: PlannedDay, meal: PlannedMeal): boolean {
    return this.marking().has(`${day.date}/${meal.meal}`);
  }

  /**
   * Says a meal is one the household is not cooking, or that it is cooking it after all (MP-13, RP.5.9). The server
   * answers the week as it now reads, which is what the page draws: nothing is assumed here and corrected later.
   */
  protected async mark(day: PlannedDay, meal: PlannedMeal, chosen: string): Promise<void> {
    const week = this.week();
    if (!week) return;

    // A second choice while the first is still on its way is said rather than dropped: the menu is showing the answer
    // the server has not been given yet, and a cook who hears nothing presses again.
    if (this.isMarking(day, meal)) {
      this.notice.set(`Just a moment — ${day.dayName}’s ${meal.name.toLowerCase()} is still saving.`);
      return;
    }

    const marker = chosen === NOTHING ? null : (chosen as MealMarker);
    const cell = `${day.date}/${meal.meal}`;
    this.holdMeal(cell, true);
    this.refused.set('');
    this.wrote();
    const mine = ++this.reads;
    const marked = await this.plans.mark(this.slug, week.weekStart, day.date, meal.meal, marker);
    this.holdMeal(cell, false);

    if (!marked.ok) {
      // A recipe planned into it since the page read the week, a week gone: said above the days, and the week is read
      // again so the menu shows what is actually there.
      this.refused.set(marked.problem.title);
      await this.readWeek();
      return;
    }

    if (!this.drawable(mine, marked.value)) return;

    this.show(marked.value);
    this.notice.set(
      marker === null
        ? `${day.dayName}’s ${meal.name.toLowerCase()} is open again.`
        : `${day.dayName}’s ${meal.name.toLowerCase()}: ${this.wordsFor(marker).toLowerCase()}.`,
    );
  }

  /** The server's own word for a mark, taken from the week it answered rather than kept here. */
  private wordsFor(marker: MealMarker): string {
    return this.markerOptions.find((option) => option.value === marker)?.label ?? marker;
  }

  private holdMeal(cell: string, held: boolean): void {
    this.marking.update((all) => {
      const next = new Set(all);
      if (held) next.add(cell);
      else next.delete(cell);
      return next;
    });
  }

  private hold(slotId: string, held: boolean): void {
    this.pending.update((all) => {
      const next = new Set(all);
      if (held) next.add(slotId);
      else next.delete(slotId);
      return next;
    });
  }

  private show(week: MealPlanWeek): void {
    this.week.set(week);
    this.state.set('ready');
    this.problem.set(null);
    this.stale.set(false);
  }

  /**
   * Reads the week again and draws it, dropping an answer that is no longer the newest this page asked for. A read
   * that failed keeps what is on screen and **says** it may be behind the household's own plan: a page that quietly
   * draws what it drew before a change is a page a cook trusts for nothing.
   */
  protected async readWeek(): Promise<void> {
    const week = this.week();
    if (!week) return;

    // Today may have moved on since the page was opened; the week it is in has not, which is what the page is drawing.
    this.today.set(todayHere(new Date()));

    const mine = ++this.reads;
    const read = await this.plans.week(this.slug, week.weekStart);
    if (mine !== this.reads) return;
    if (read.ok) this.show(read.value);
    else this.stale.set(true);
  }

  /**
   * Somebody else in the household changed the plan (RP.5.7). The notice carries no content and does not say which
   * week, so the page reads the week it has open — a page open on another week has nothing to correct.
   */
  private changedElsewhere(change: HouseholdChange): void {
    if (change.change !== 'plan' && change.change !== 'reconnect') return;

    this.waiting = true;
    this.said = change.change === 'reconnect' ? '' : `${change.by ?? 'Somebody in the household'} changed the plan.`;

    if (this.coalescing !== null) return;
    this.coalescing = setTimeout(() => {
      this.coalescing = null;
      if (!this.waiting) return;
      this.waiting = false;
      const said = Date.now() - this.wroteAt > OWN_ECHO_MS ? this.said : '';
      void this.readWeek().then(() => {
        if (said) this.live.set(said);
      });
    }, COALESCE_MS);
  }

  /**
   * A write of this page's own, remembered by the moment it was sent (RP.5.7): the notice it causes comes back on the
   * household's connection too, and a page does not tell its own cook that somebody changed the plan. Only the
   * sentence is held back — the read still happens, so a change somebody else made at that moment is never lost.
   */
  private wrote(): void {
    this.wroteAt = Date.now();
  }
}
