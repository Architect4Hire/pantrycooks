import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  PLATFORM_ID,
  afterNextRender,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  PcButtonComponent,
  PcDrawerComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcPlanDayComponent,
  PcRuledListComponent,
  PcSkeletonComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { LastHousehold } from '../../core/household/last-household';
import { pressKey } from '../../core/household/press-key';
import { Problem } from '../../models/account.models';
import { HouseholdSummary } from '../../models/household.models';
import { Meal, MealPlanWeek, PlannedDay, mondayOf, todayHere } from '../../models/meal-plan.models';
import { MeasuringSystem } from '../../models/recipe.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { MealPlansApiService } from '../../services/meal-plans-api.service';
import { SessionService } from '../../services/session.service';
import { SIGN_IN_HREF } from './kitchen-panel.component';

type PanelState = 'idle' | 'loading' | 'failed' | 'ready';

/** One household the drawer may plan into. */
interface HouseholdChoice {
  readonly household: HouseholdSummary;
  readonly week: MealPlanWeek;
}

/**
 * The recipe page's meal-plan card (MP-01, RP.5.8): the household's dinners this week, and a drawer that plans this
 * recipe into a day and a meal, at the serving count and in the units the page is showing.
 *
 * **Nothing personal on the server.** The server draws the signed-out card for everyone
 * (`.claude/rules/seo-ssr.md`); the household and its week are read in the browser, after render. The week is the one
 * the cook is standing in, which only the browser knows, and every word in it — the day, its name, the date — is the
 * server's.
 */
@Component({
  selector: 'pc-plan-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    PcButtonComponent,
    PcDrawerComponent,
    PcFieldComponent,
    PcNoticeComponent,
    PcPlanDayComponent,
    PcRuledListComponent,
    PcSkeletonComponent,
    PcTopicCardComponent,
  ],
  templateUrl: './plan-panel.component.html',
  styleUrl: './plan-panel.component.scss',
})
export class PlanPanelComponent {
  readonly recipeId = input.required<string>();
  readonly title = input.required<string>();
  /** The serving count on screen when it is not the recipe's own; null otherwise. */
  readonly servings = input<number | null>(null);
  /** The measuring system on screen when it is not the recipe's own; null otherwise. */
  readonly units = input<MeasuringSystem | null>(null);

  private readonly sessions = inject(SessionService);
  private readonly households = inject(HouseholdsApiService);
  private readonly plans = inject(MealPlansApiService);
  /** Which household this browser last put a recipe in, so the card starts there. Read, never written: the shopping
   * list panel owns what it means (RP.5.2). */
  private readonly last = inject(LastHousehold);

  protected readonly signInHref = SIGN_IN_HREF;

  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly state = signal<PanelState>('idle');

  /** Signed out until the session says otherwise, whatever was read before: a session that ends takes the plan with it. */
  protected readonly mode = computed(() =>
    this.sessions.session().status !== 'signed-in' ? 'signed-out' : this.state() === 'idle' ? 'loading' : this.state(),
  );

  /** Every household the cook is in whose week could be read. */
  protected readonly choices = signal<readonly HouseholdChoice[]>([]);
  /** Some household's week could not be read, so the choice is short of it; said rather than hidden. */
  protected readonly partial = signal(false);
  protected readonly chosen = signal<string | null>(null);
  protected readonly notice = signal('');

  protected readonly choice = computed(
    () => this.choices().find((one) => one.household.slug === this.chosen()) ?? null,
  );
  protected readonly week = computed(() => this.choice()?.week ?? null);
  protected readonly planHref = computed(() => {
    const slug = this.chosen();
    const week = this.week();
    return slug && week
      ? `/app/households/${encodeURIComponent(slug)}/meal-plans/${encodeURIComponent(week.weekStart)}`
      : null;
  });

  /**
   * This week's dinners, one row a day, as the mockup's card reads them. A dinner the household is not cooking says so
   * in the server's own words — "Eating out", "Skipped" (MP-13, RP.5.9) — rather than reading as nothing planned.
   */
  protected readonly dinners = computed<
    readonly { readonly day: PlannedDay; readonly titles: string; readonly marked: boolean }[]
  >(() =>
    (this.week()?.days ?? []).map((day) => {
      const dinner = day.meals.find((meal) => meal.meal === 'dinner');
      const titles = (dinner?.recipes ?? []).map((recipe) => recipe.title).join(', ');
      return { day, titles: titles || (dinner?.markerName ?? ''), marked: titles === '' && dinner?.marker != null };
    }),
  );

  /** How many days of the week this recipe is planned into: the server's own answer, counted off the week. */
  protected readonly alreadyPlanned = computed(
    () =>
      (this.week()?.days ?? []).filter((day) =>
        day.meals.some((meal) => meal.recipes.some((recipe) => recipe.recipeId === this.recipeId())),
      ).length,
  );

  protected readonly today = signal(todayHere(new Date()));

  // ---- The drawer ---------------------------------------------------------------------------------------------------

  protected readonly open = signal(false);
  protected readonly day = signal('');
  protected readonly meal = signal<Meal>('dinner');
  protected readonly planning = signal(false);
  protected readonly switching = signal(false);
  protected readonly problem = signal<Problem | null>(null);
  /** The press's own key, made when the drawer opens: a second press plans nothing more. */
  private key = '';

  constructor() {
    // Only in the browser: the server has no session, so it draws the signed-out card for everyone.
    afterNextRender(() => void this.sessions.ensureChecked());
    effect(() => {
      if (this.browser && this.sessions.session().status === 'signed-in' && untracked(() => this.state() === 'idle')) {
        void this.load();
      }
    });
  }

  protected async load(): Promise<void> {
    this.state.set('loading');
    this.today.set(todayHere(new Date()));
    const mine = await this.households.list();
    if (!mine.ok) {
      this.state.set('failed');
      return;
    }

    // Each household's week, side by side; one whose week cannot be read is left out of the choice.
    const weekStart = mondayOf(new Date());
    const read = await Promise.all(
      mine.value.households.map(async (household) => {
        const week = await this.plans.week(household.slug, weekStart);
        return week.ok ? { household, week: week.value } : null;
      }),
    );

    const choices = read.filter((one) => one !== null);
    this.choices.set(choices);
    this.partial.set(choices.length < read.length);

    if (choices.length === 0) {
      this.state.set('failed');
      return;
    }

    // The household this browser last put a recipe in, and otherwise the first — which is the account's own.
    const remembered = this.last.get()?.split('/')[0];
    this.chosen.set((choices.find((one) => one.household.slug === remembered) ?? choices[0]).household.slug);
    this.state.set('ready');
  }

  /** Closing while the request is in flight would leave the cook with no answer to it. */
  protected closeDrawer(): void {
    if (!this.planning()) this.open.set(false);
  }

  protected startPlanning(): void {
    const week = this.week();
    if (!week) return;

    // Today where the cook is standing, when it is in the week on screen; otherwise the week's own Monday.
    const today = this.today();
    this.day.set(week.days.some((day) => day.date === today) ? today : week.weekStart);
    this.meal.set('dinner');
    this.problem.set(null);
    this.notice.set('');
    this.key = pressKey();
    this.open.set(true);
  }

  protected async choose(slug: string): Promise<void> {
    if (slug === this.chosen()) return;

    // What would be sent has changed, so a press after this is a new one.
    const was = this.chosen();
    this.key = pressKey();
    this.switching.set(true);
    this.problem.set(null);
    this.chosen.set(slug);

    // Its week again, so a household chosen in the drawer is planned into as it now reads.
    const week = await this.plans.week(slug, mondayOf(new Date()));
    this.switching.set(false);
    if (this.chosen() !== slug) return;

    if (!week.ok) {
      // Back to the household whose week is actually on screen: a drawer naming one household and showing another's
      // days would plan a meal into a week nobody was looking at.
      this.chosen.set(was);
      this.problem.set(week.problem);
      return;
    }

    this.choices.update((all) => all.map((one) => (one.household.slug === slug ? { ...one, week: week.value } : one)));
    const day = this.day();
    if (!week.value.days.some((row) => row.date === day)) this.day.set(week.value.weekStart);
  }

  /** Whether the drawer may plan at all: not while a household is being switched to, and not while one was refused. */
  protected readonly ready = computed(() => this.week() !== null && !this.switching() && this.problem() === null);

  protected async plan(): Promise<void> {
    const slug = this.chosen();
    const week = this.week();
    // A household whose week was refused leaves its problem on screen, and nothing may be planned until the cook
    // chooses again: the week on screen belongs to another household.
    if (!slug || !week || this.planning() || !this.ready()) return;

    this.planning.set(true);
    this.problem.set(null);
    const planned = await this.plans.plan(
      slug,
      week.weekStart,
      {
        date: this.day(),
        meal: this.meal(),
        recipeId: this.recipeId(),
        servings: this.servings(),
        units: this.units(),
      },
      this.key,
    );
    this.planning.set(false);

    if (!planned.ok) {
      this.problem.set(planned.problem);
      return;
    }

    this.choices.update((all) =>
      all.map((one) => (one.household.slug === slug ? { ...one, week: planned.value.week } : one)),
    );
    this.open.set(false);

    const day = planned.value.week.days.find((row) => row.date === this.day());
    const meal = day?.meals.find((row) => row.meal === this.meal());
    this.notice.set(
      [
        day && meal ? `Planned for ${day.dayName}’s ${meal.name.toLowerCase()}.` : 'Planned for this week.',
        // What planning it cost, in the server's own words: a mark the household had on that meal (MP-13, RP.5.9).
        ...planned.value.warnings.map((warning) => warning.message),
      ].join(' '),
    );
  }
}
