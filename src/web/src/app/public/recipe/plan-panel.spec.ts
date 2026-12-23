import { Component, PLATFORM_ID, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { LastHousehold } from '../../core/household/last-household';
import { Outcome } from '../../models/account.models';
import {
  MealMarker,
  MealPlanWeek,
  PlannedDay,
  PlannedRecipe,
  mondayOf,
  todayHere,
} from '../../models/meal-plan.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { MealPlansApiService } from '../../services/meal-plans-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { PlanPanelComponent } from './plan-panel.component';

const MEAL_NAMES = { breakfast: 'Breakfast', lunch: 'Lunch', dinner: 'Dinner', snack: 'Snack' } as const;
const DAY_NAMES = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
const SHORT_DAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];

const MONDAY = mondayOf(new Date());
const TODAY = todayHere(new Date());

const PANCAKES: PlannedRecipe = {
  id: 'slot-1',
  recipeId: 'r1',
  title: 'Pancakes',
  slug: 'pancakes',
  servings: 6,
  addedBy: 'Robert',
};

function dayAt(
  offset: number,
  planned: Record<string, readonly PlannedRecipe[]> = {},
  marks: Record<string, MealMarker | undefined> = {},
): PlannedDay {
  const date = new Date(`${MONDAY}T00:00:00`);
  date.setDate(date.getDate() + offset);
  return {
    date: todayHere(date),
    day: SHORT_DAYS[offset],
    dayName: DAY_NAMES[offset],
    dateLabel: `${date.getDate()} December`,
    meals: (['breakfast', 'lunch', 'dinner', 'snack'] as const).map((meal) => ({
      meal,
      name: MEAL_NAMES[meal],
      recipes: planned[meal] ?? [],
      marker: marks[meal] ?? null,
      markerName: marks[meal] ? (marks[meal] === 'eating-out' ? 'Eating out' : 'Skipped') : null,
      markedBy: marks[meal] ? 'Sam' : null,
    })),
  };
}

function week(
  planned: Record<string, readonly PlannedRecipe[]> = {},
  marks: Record<string, MealMarker | undefined> = {},
): MealPlanWeek {
  const days = [dayAt(0, planned, marks), ...[1, 2, 3, 4, 5, 6].map((offset) => dayAt(offset))];
  return {
    weekStart: MONDAY,
    weekEnd: days[6].date,
    label: 'A week in December',
    previousWeekStart: null,
    nextWeekStart: days[6].date,
    planned: Object.values(planned).reduce((count, recipes) => count + recipes.length, 0),
    marked: Object.values(marks).filter((mark) => mark !== undefined).length,
    maxPerMeal: 6,
    days,
  };
}

const ok = <T>(value: T): Promise<Outcome<T>> => Promise.resolve({ ok: true, value });

@Component({
  imports: [PlanPanelComponent],
  template: `<pc-plan-panel recipeId="r1" title="Pancakes" [servings]="servings()" [units]="units()" />`,
})
class Host {
  readonly servings = signal<number | null>(6);
  readonly units = signal<'us' | 'metric' | null>('metric');
}

describe('PlanPanelComponent (MP-01, RP.5.8)', () => {
  let session: ReturnType<typeof signal<SessionState>>;
  let households: jasmine.SpyObj<HouseholdsApiService>;
  let plans: jasmine.SpyObj<MealPlansApiService>;
  let remembered: string | null;
  let fixture: ComponentFixture<Host>;

  async function render(status: SessionState['status'] = 'signed-in', platform = 'browser'): Promise<HTMLElement> {
    session = signal<SessionState>(
      status === 'signed-in' ? { status, displayName: 'Robert' } : ({ status } as SessionState),
    );
    TestBed.configureTestingModule({
      imports: [Host],
      providers: [
        { provide: PLATFORM_ID, useValue: platform },
        { provide: SessionService, useValue: { session, ensureChecked: () => Promise.resolve() } },
        { provide: HouseholdsApiService, useValue: households },
        { provide: MealPlansApiService, useValue: plans },
        { provide: LastHousehold, useValue: { get: () => remembered, set: () => undefined } },
      ],
    });
    fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await settle();
    return fixture.nativeElement as HTMLElement;
  }

  async function settle(): Promise<void> {
    for (let i = 0; i < 8; i++) {
      await fixture.whenStable();
      fixture.detectChanges();
    }
  }

  const said = (el: Element): string => (el.textContent ?? '').replace(/\s+/g, ' ');
  const button = (words: string): HTMLButtonElement =>
    [...document.querySelectorAll<HTMLButtonElement>('button')].find(
      (item) => (item.textContent ?? '').replace(/\s+/g, ' ').trim() === words,
    )!;
  const drawer = (): HTMLElement => document.querySelector<HTMLElement>('[role="dialog"]')!;

  beforeEach(() => {
    remembered = null;
    households = jasmine.createSpyObj<HouseholdsApiService>('HouseholdsApiService', ['list']);
    plans = jasmine.createSpyObj<MealPlansApiService>('MealPlansApiService', ['week', 'plan', 'move', 'remove']);
    households.list.and.returnValue(
      ok({
        households: [
          { slug: 'mine', name: 'My kitchen', kind: 'personal', role: 'owner', memberCount: 1 },
          { slug: 'felkins', name: 'The Felkins', kind: 'shared', role: 'member', memberCount: 3 },
        ],
        mayAddMore: true,
      }),
    );
    plans.week.and.returnValue(ok(week({ dinner: [PANCAKES] })));
  });

  it('asks a visitor to sign in and reads nothing', async () => {
    const el = await render('signed-out');

    expect(said(el)).toContain('Sign in to plan this recipe into your week.');
    expect(households.list).not.toHaveBeenCalled();
    expect(plans.week).not.toHaveBeenCalled();
  });

  it('reads nothing on the server, signed in or not', async () => {
    await render('signed-in', 'server');

    expect(households.list).not.toHaveBeenCalled();
  });

  it('draws this week’s dinners from the server’s own words, one row a day', async () => {
    const el = await render();

    // The week the cook is standing in, asked for by its Monday.
    expect(plans.week).toHaveBeenCalledWith('mine', MONDAY);
    expect(said(el)).toContain('A week in December');

    const rows = [...el.querySelectorAll('pc-plan-day')];
    expect(rows.length).toBe(7);
    expect(said(rows[0])).toContain('Monday');
    expect(said(rows.find((row) => said(row).includes('Pancakes'))!)).toContain('Pancakes');
    expect(said(rows[1])).toContain('Nothing planned');
    expect(said(el)).toContain('This recipe is in one day of this week already.');
    expect(el.querySelector(`a[href="/app/households/mine/meal-plans/${MONDAY}"]`)).not.toBeNull();

    // Today's row is marked by the page, from the browser's own clock.
    expect(rows.filter((row) => row.getAttribute('data-today') !== null).length).toBe(
      week().days.some((day) => day.date === TODAY) ? 1 : 0,
    );
  });

  it('reads a dinner the household is not cooking as what it is (MP-13, RP.5.9)', async () => {
    plans.week.and.returnValue(ok(week({}, { dinner: 'eating-out' })));
    const el = await render();

    const monday = [...el.querySelectorAll('pc-plan-day')][0];
    expect(said(monday)).toContain('Eating out');
    expect(said(monday)).not.toContain('Nothing planned');
    // The server's word, and the row is still drawn as a day with no meal cooking in it.
    expect(said(monday)).toContain(todayHere(new Date()) === MONDAY ? 'Today' : 'Not cooking');
  });

  it('starts on the household this browser last put a recipe in', async () => {
    remembered = 'felkins/list-3';
    const el = await render();

    expect(said(el)).toContain('The Felkins');
    expect(el.querySelector(`a[href="/app/households/felkins/meal-plans/${MONDAY}"]`)).not.toBeNull();
  });

  it('plans the recipe into the day and meal chosen, at the servings and units on screen', async () => {
    const el = await render();
    plans.plan.and.returnValue(
      ok({ slot: PANCAKES, week: week({ dinner: [PANCAKES], lunch: [PANCAKES] }), warnings: [] }),
    );

    button('Add to plan').click();
    await settle();

    const day = drawer().querySelector<HTMLSelectElement>('#plan-day')!;
    const meal = drawer().querySelector<HTMLSelectElement>('#plan-meal')!;
    expect([...day.options].length).toBe(7);
    expect(meal.value).toBe('dinner');

    const wednesday = week().days[2].date;
    day.value = wednesday;
    day.dispatchEvent(new Event('change'));
    meal.value = 'lunch';
    meal.dispatchEvent(new Event('change'));
    await settle();

    drawer()
      .querySelector<HTMLFormElement>('#add-to-plan')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();

    expect(plans.plan).toHaveBeenCalledWith(
      'mine',
      MONDAY,
      { date: wednesday, meal: 'lunch', recipeId: 'r1', servings: 6, units: 'metric' },
      jasmine.any(String),
    );
    expect(said(el)).toContain('Planned for Wednesday’s lunch.');
    expect(document.querySelector('[role="dialog"]')).toBeNull();
  });

  it('stays on the household whose week it has when another’s could not be read', async () => {
    const el = await render();

    button('Add to plan').click();
    await settle();
    plans.week.and.resolveTo({
      ok: false,
      problem: { status: 503, code: 'household.unavailable', title: 'Not just now.', fieldErrors: {}, retry: 'later' },
    });

    const household = drawer().querySelector<HTMLSelectElement>('#plan-household')!;
    household.value = 'felkins';
    household.dispatchEvent(new Event('change'));
    await settle();

    // The card stays on the household whose week it actually has, and nothing may be planned until the cook chooses
    // again: planning now would put a meal in a week nobody was looking at.
    expect(said(drawer())).toContain('Not just now.');
    expect(said(el)).toContain('My kitchen');
    expect(drawer().querySelector('button[type="submit"]')!.getAttribute('aria-disabled')).toBe('true');

    drawer()
      .querySelector<HTMLFormElement>('#add-to-plan')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    expect(plans.plan).not.toHaveBeenCalled();
  });

  it('says the mark that planning took off (MP-13, RP.5.9)', async () => {
    const el = await render();
    plans.plan.and.returnValue(
      ok({
        slot: PANCAKES,
        week: week({ dinner: [PANCAKES] }),
        warnings: [
          { path: 'meal', message: 'Monday’s dinner was marked “Eating out”. Planning this took that mark off.' },
        ],
      }),
    );

    button('Add to plan').click();
    await settle();
    drawer()
      .querySelector<HTMLFormElement>('#add-to-plan')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();

    expect(said(el)).toContain('took that mark off');
  });

  it('says what the server refused and keeps the drawer open', async () => {
    await render();
    plans.plan.and.resolveTo({
      ok: false,
      problem: {
        status: 422,
        code: 'household.meal_plan.meal_full.unprocessable',
        title: 'That meal holds 6 recipes already.',
        fieldErrors: {},
        retry: 'none',
      },
    });

    button('Add to plan').click();
    await settle();
    drawer()
      .querySelector<HTMLFormElement>('#add-to-plan')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();

    expect(said(drawer())).toContain('That meal holds 6 recipes already.');
    expect(document.querySelector('[role="dialog"]')).not.toBeNull();
  });

  it('says so when one household’s week could not be read, and leaves the rest', async () => {
    plans.week.and.callFake((slug) =>
      slug === 'mine'
        ? ok(week())
        : Promise.resolve({
            ok: false as const,
            problem: {
              status: 503,
              code: 'household.unavailable',
              title: 'Not just now.',
              fieldErrors: {},
              retry: 'later' as const,
            },
          }),
    );
    const el = await render();

    expect(said(el)).toContain('A week in December');
    button('Add to plan').click();
    await settle();
    expect(said(drawer())).toContain('couldn’t be read just now');
  });

  it('says the plan could not be opened when no household’s week could be read', async () => {
    plans.week.and.resolveTo({
      ok: false,
      problem: { status: 503, code: 'household.unavailable', title: 'No.', fieldErrors: {}, retry: 'later' },
    });

    const el = await render();

    expect(said(el)).toContain('Your meal plan couldn’t be opened.');
    expect(button('Try again')).not.toBeUndefined();
  });
});
