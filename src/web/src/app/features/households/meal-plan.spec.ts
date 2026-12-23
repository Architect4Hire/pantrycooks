import { TestBed } from '@angular/core/testing';
import { Observable, Subject } from 'rxjs';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome } from '../../models/account.models';
import {
  BuiltFromPlan,
  MealMarker,
  MealPlanWeek,
  PlannedDay,
  PlannedRecipe,
  decodeBuiltFromPlan,
  decodeMealPlanWeek,
  decodePlanned,
  mondayOf,
  todayHere,
} from '../../models/meal-plan.models';
import { HouseholdChange, HouseholdLiveService } from '../../core/household/household-live';
import { HouseholdsApiService } from '../../services/households-api.service';
import { MealPlansApiService } from '../../services/meal-plans-api.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';
import { MealPlanComponent } from './meal-plan.component';

const MEAL_NAMES = { breakfast: 'Breakfast', lunch: 'Lunch', dinner: 'Dinner', snack: 'Snack' } as const;
const DAY_NAMES = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
const SHORT_DAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];

const TIKKA: PlannedRecipe = {
  id: 'slot-1',
  recipeId: 'r1',
  title: 'Chicken tikka masala',
  slug: 'chicken-tikka-masala',
  servings: 4,
  addedBy: 'Sam',
};

/** The Monday of the week the test is running in: the page asks for it, so a spec works it out the same way. */
const MONDAY = mondayOf(new Date());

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

/** A week as the server answers it: seven days, four meals each, with whatever a spec plans or marks on Monday. */
function week(
  planned: Record<string, readonly PlannedRecipe[]> = {},
  marks: Record<string, MealMarker | undefined> = {},
): MealPlanWeek {
  const days = [dayAt(0, planned, marks), ...[1, 2, 3, 4, 5, 6].map((offset) => dayAt(offset))];
  return {
    weekStart: MONDAY,
    weekEnd: days[6].date,
    label: 'A week in December',
    previousWeekStart: days[0].date,
    nextWeekStart: days[6].date,
    planned: Object.values(planned).reduce((count, recipes) => count + recipes.length, 0),
    marked: Object.values(marks).filter((mark) => mark !== undefined).length,
    maxPerMeal: 6,
    days,
  };
}

const ok = <T>(value: T): Promise<Outcome<T>> => Promise.resolve({ ok: true, value });

/** The household's live connection, as the page sees it (RP.5.7): a spec pushes a notice instead of a socket. */
class FakeLive {
  readonly notices = new Subject<HouseholdChange>();
  watched: string[] = [];

  watch(slug: string): Observable<HouseholdChange> {
    this.watched.push(slug);
    return this.notices;
  }
}

describe('meal plan models (MP-01, RP.5.8)', () => {
  it('decode what the server answers and refuse what is not one', () => {
    expect(decodeMealPlanWeek(week({ dinner: [TIKKA] }))).toEqual(week({ dinner: [TIKKA] }));
    expect(decodePlanned({ slot: TIKKA, week: week({ dinner: [TIKKA] }), warnings: [] })?.slot.title).toBe(
      'Chicken tikka masala',
    );

    // What planning cost, where it cost something: a mark it cleared (MP-13, RP.5.9).
    expect(
      decodePlanned({
        slot: TIKKA,
        week: week({ dinner: [TIKKA] }),
        warnings: [{ path: 'meal', message: 'Monday’s dinner was marked “Eating out”.' }],
      })?.warnings[0].path,
    ).toBe('meal');
    expect(decodePlanned({ slot: TIKKA, week: week({ dinner: [TIKKA] }) })).toBeNull();
    expect(decodePlanned({ slot: TIKKA, week: week(), warnings: [{ path: 'meal' }] })).toBeNull();

    // What a build answers (MP-02, RP.5.10): the figures and the list it put them on.
    const list = {
      id: 'list-1',
      name: 'Shopping list',
      toBuy: 2,
      ticked: 0,
      maxLines: 500,
      lines: [],
      recipes: [],
      items: [],
      store: null,
      aisles: [],
    };
    expect(decodeBuiltFromPlan({ added: 2, alreadyThere: 1, recipes: 1, warnings: [], list })?.added).toBe(2);
    expect(decodeBuiltFromPlan({ added: 2, alreadyThere: 1, recipes: 1, warnings: [] })).toBeNull();
    expect(decodeBuiltFromPlan({ added: -1, alreadyThere: 0, recipes: 1, warnings: [], list })).toBeNull();
    expect(decodeBuiltFromPlan({ added: 0, alreadyThere: 0, recipes: 0, warnings: undefined, list })).toBeNull();

    // A marked meal, and a mark nobody knows (MP-13, RP.5.9).
    const marked = decodeMealPlanWeek(week({}, { dinner: 'eating-out' }));
    expect(marked?.days[0].meals[2].marker).toBe('eating-out');
    expect(marked?.days[0].meals[2].markerName).toBe('Eating out');
    expect(marked?.marked).toBe(1);
    expect(decodeMealPlanWeek(week({}, { dinner: 'fasting' as unknown as 'skipped' }))).toBeNull();

    // A week of any length but seven, a meal nobody eats, a count that is not one: not the server's answer.
    expect(decodeMealPlanWeek({ ...week(), days: week().days.slice(0, 6) })).toBeNull();
    expect(
      decodeMealPlanWeek({
        ...week(),
        days: [
          { ...dayAt(0), meals: [{ meal: 'elevenses', name: 'Elevenses', recipes: [] }] },
          ...week().days.slice(1),
        ],
      }),
    ).toBeNull();
    expect(decodeMealPlanWeek({ ...week(), planned: -1 })).toBeNull();
    expect(decodeMealPlanWeek({ ...week(), label: undefined })).toBeNull();
    expect(decodePlanned({ week: week() })).toBeNull();

    // A planned recipe with no slug could not be linked to, and a servings count that is not whole is not one.
    expect(
      decodeMealPlanWeek(week({ dinner: [{ ...TIKKA, slug: undefined } as unknown as PlannedRecipe] })),
    ).toBeNull();
    expect(decodeMealPlanWeek(week({ dinner: [{ ...TIKKA, servings: 2.5 }] }))).toBeNull();
    expect(decodeMealPlanWeek(week({ dinner: [{ ...TIKKA, servings: null, addedBy: null }] }))?.planned).toBe(1);
  });

  it('works out the Monday of a week and today, in the browser’s own days', () => {
    // A Monday is its own week's start; so is the Sunday after it, which belongs to the same week.
    expect(mondayOf(new Date(2026, 11, 28))).toBe('2026-12-28');
    expect(mondayOf(new Date(2027, 0, 3))).toBe('2026-12-28');
    expect(mondayOf(new Date(2027, 0, 4))).toBe('2027-01-04');
    expect(todayHere(new Date(2027, 0, 4))).toBe('2027-01-04');
  });
});

describe('MealPlanComponent (MP-01, RP.5.8)', () => {
  let api: jasmine.SpyObj<MealPlansApiService>;
  let lists: jasmine.SpyObj<ShoppingListsApiService>;
  let live: FakeLive;
  let harness: RouterTestingHarness;

  async function open(answer: MealPlanWeek = week({ dinner: [TIKKA] })): Promise<HTMLElement> {
    api.week.and.returnValue(ok(answer));
    harness = await RouterTestingHarness.create(`/households/felkins/meal-plans/${MONDAY}`);
    await settle();
    return harness.routeNativeElement!;
  }

  async function settle(): Promise<void> {
    for (let i = 0; i < 3; i++) {
      await harness.fixture.whenStable();
      harness.detectChanges();
    }
  }

  const said = (el: Element): string => (el.textContent ?? '').replace(/\s+/g, ' ');
  const cards = (el: HTMLElement): HTMLElement[] => [...el.querySelectorAll<HTMLElement>('pc-topic-card')];
  /** The drawer moves itself to the document while it is open, so it is not under the routed element. */
  const drawer = (): HTMLElement => document.querySelector<HTMLElement>('[role="dialog"]')!;

  beforeEach(() => {
    api = jasmine.createSpyObj<MealPlansApiService>('MealPlansApiService', [
      'week',
      'plan',
      'move',
      'remove',
      'mark',
      'buildList',
    ]);
    lists = jasmine.createSpyObj<ShoppingListsApiService>('ShoppingListsApiService', ['lists']);
    lists.lists.and.returnValue(ok([{ id: 'list-1', name: 'Shopping list', toBuy: 0, ticked: 0 }]));
    live = new FakeLive();
    const households = jasmine.createSpyObj<HouseholdsApiService>('HouseholdsApiService', ['get']);
    households.get.and.resolveTo({
      ok: true,
      value: {
        slug: 'felkins',
        name: 'The Felkins',
        kind: 'shared',
        role: 'member',
        version: 1,
        maxMembers: 12,
        members: [],
        invitations: [],
      },
    });
    TestBed.configureTestingModule({
      providers: [
        { provide: MealPlansApiService, useValue: api },
        { provide: ShoppingListsApiService, useValue: lists },
        { provide: HouseholdsApiService, useValue: households },
        { provide: HouseholdLiveService, useValue: live },
        provideRouter([
          { path: 'households/:slug/meal-plan', component: MealPlanComponent },
          { path: 'households/:slug/meal-plans/:weekStart', component: MealPlanComponent },
        ]),
      ],
    });
  });

  it('draws the week the server answered: seven days, four meals each, in the server’s own words', async () => {
    const el = await open();

    expect(said(el)).toContain('For The Felkins.');
    expect(said(el)).toContain('A week in December');
    expect(said(el)).toContain('1 meal planned this week.');

    // The day's name heads its card at level 3, under the list shell's own heading, and its date is the server's
    // label: nothing here formats a date.
    expect(cards(el).map((card) => said(card.querySelector('h3')!))).toEqual(DAY_NAMES);
    expect(el.querySelectorAll('pc-topic-card h2').length).toBe(0);

    // Today is marked by its own word and by `aria-current`, never by featuring one card of a list.
    expect(el.querySelectorAll('.pc-card--featured').length).toBe(0);
    expect(el.querySelectorAll('li[aria-current="date"]').length).toBe(
      week().days.some((day) => day.date === todayHere(new Date())) ? 1 : 0,
    );
    expect(said(cards(el)[0])).toContain(week().days[0].dateLabel);

    // Every meal is drawn, planned or not, so the shape of the day is there to plan into.
    expect(said(cards(el)[0])).toContain('BreakfastNothing planned');
    expect(said(cards(el)[0])).toContain('DinnerChicken tikka masala');
    expect(said(cards(el)[0])).toContain('Serves 4 · Sam');
    expect(said(cards(el)[1])).toContain('DinnerNothing planned');

    // The recipe is linked by the slug the server answered.
    expect(el.querySelector<HTMLAnchorElement>('a[href="/recipes/chicken-tikka-masala"]')).not.toBeNull();
    expect(api.week).toHaveBeenCalledWith('felkins', MONDAY);
  });

  it('takes a planned recipe out and reads the week again', async () => {
    const el = await open();
    api.remove.and.returnValue(ok(true));
    api.week.and.returnValue(ok(week()));

    el.querySelector<HTMLButtonElement>('[aria-label="Take Chicken tikka masala out of Monday Dinner"]')!.click();
    await settle();

    expect(api.remove).toHaveBeenCalledWith('felkins', MONDAY, 'slot-1');
    expect(said(el)).toContain('Chicken tikka masala is off Monday’s dinner.');
    expect(said(el)).toContain('Nothing planned this week yet.');
  });

  it('moves a planned recipe to the day and meal the cook chose, and says where it went', async () => {
    const el = await open();
    const after = week();
    const wednesday = dayAt(2, { lunch: [TIKKA] });
    const moved: MealPlanWeek = {
      ...after,
      planned: 1,
      days: after.days.map((day) => (day.date === wednesday.date ? wednesday : day)),
    };
    api.move.and.returnValue(ok({ slot: TIKKA, week: moved, warnings: [] }));

    el.querySelector<HTMLButtonElement>('[aria-label="Move Chicken tikka masala from Monday Dinner"]')!.click();
    await settle();

    const day = drawer().querySelector<HTMLSelectElement>('#move-day')!;
    const meal = drawer().querySelector<HTMLSelectElement>('#move-meal')!;
    expect(day.value).toBe(MONDAY);
    expect(meal.value).toBe('dinner');
    expect([...day.options].length).toBe(7);

    day.value = moved.days[2].date;
    day.dispatchEvent(new Event('change'));
    meal.value = 'lunch';
    meal.dispatchEvent(new Event('change'));
    await settle();

    drawer()
      .querySelector<HTMLFormElement>('#move-planned')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();

    expect(api.move).toHaveBeenCalledWith('felkins', MONDAY, 'slot-1', moved.days[2].date, 'lunch');
    expect(said(el)).toContain('Chicken tikka masala is now Wednesday’s lunch.');
  });

  it('reads the week again when somebody else in the household changes the plan, and says who', async () => {
    const el = await open();
    expect(live.watched).toEqual(['felkins']);

    api.week.and.returnValue(ok(week({ dinner: [TIKKA], lunch: [{ ...TIKKA, id: 'slot-2' }] })));
    live.notices.next({ change: 'plan', listId: null, by: 'Sam' });
    await new Promise((wake) => setTimeout(wake, 400));
    await settle();

    expect(said(el)).toContain('Sam changed the plan.');
    expect(said(el)).toContain('2 meals planned this week.');
  });

  it('ignores a notice about anything but the plan', async () => {
    await open();
    api.week.calls.reset();

    live.notices.next({ change: 'list', listId: 'list-1', by: 'Sam' });
    live.notices.next({ change: 'stores', listId: null, by: 'Sam' });
    await new Promise((wake) => setTimeout(wake, 400));
    await settle();

    expect(api.week).not.toHaveBeenCalled();
  });

  it('says why the week could not be read, and offers to try again', async () => {
    api.week.and.resolveTo({
      ok: false,
      problem: { status: 503, code: 'household.unavailable', title: 'Not just now.', fieldErrors: {}, retry: 'later' },
    });
    harness = await RouterTestingHarness.create(`/households/felkins/meal-plans/${MONDAY}`);
    await settle();
    const el = harness.routeNativeElement!;

    expect(said(el)).toContain('Not just now.');
    expect(el.querySelector('pc-list-shell [role="alert"]')).not.toBeNull();

    api.week.and.returnValue(ok(week()));
    [...el.querySelectorAll<HTMLButtonElement>('button')].find((b) => said(b).includes('Try again'))!.click();
    await settle();

    expect(said(el)).toContain('Nothing planned this week yet.');
  });

  it('says a meal is one the household is not cooking, and draws the server’s answer (MP-13, RP.5.9)', async () => {
    const el = await open(week());
    api.mark.and.returnValue(ok(week({}, { dinner: 'eating-out' })));

    // One menu per meal with nothing planned in it, each named for the meal it is about and showing its answer.
    expect(cards(el)[0].querySelectorAll('pc-menu-select').length).toBe(4);
    const trigger = cards(el)[0].querySelectorAll<HTMLElement>('pc-menu-select')[2].querySelector('button')!;
    expect(said(trigger)).toContain('Nothing planned');
    expect(trigger.getAttribute('aria-label')).toBe('What is happening for Monday’s dinner, current: Nothing planned');

    // Choosing "Eating out" for Monday's dinner.
    const dinnerMenu = cards(el)[0].querySelectorAll<HTMLElement>('pc-menu-select')[2];
    dinnerMenu.querySelector('button')!.click();
    await settle();
    [...dinnerMenu.querySelectorAll<HTMLElement>('[role="menuitemradio"]')]
      .find((item) => said(item).includes('Eating out'))!
      .click();
    await settle();

    expect(api.mark).toHaveBeenCalledWith('felkins', MONDAY, MONDAY, 'dinner', 'eating-out');
    expect(said(el)).toContain('Monday’s dinner: eating out.');
    expect(said(cards(el)[0])).toContain('Eating out');
    expect(said(el)).toContain('1 you are not cooking');
  });

  it('says who marked a meal, and the mark a move took off (MP-13, RP.5.9)', async () => {
    // Monday's dinner holds the tikka; Wednesday's lunch is marked, and moving it there takes that mark off.
    const el = await open(week({ dinner: [TIKKA] }));
    api.move.and.returnValue(
      ok({
        slot: TIKKA,
        week: week({ dinner: [TIKKA] }),
        warnings: [
          { path: 'meal', message: 'Wednesday’s lunch was marked “Skipped”. Planning this took that mark off.' },
        ],
      }),
    );

    el.querySelector<HTMLButtonElement>('[aria-label="Move Chicken tikka masala from Monday Dinner"]')!.click();
    await settle();
    drawer()
      .querySelector<HTMLFormElement>('#move-planned')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();

    expect(said(el)).toContain('took that mark off');
  });

  it('says who marked a meal', async () => {
    const el = await open(week({}, { dinner: 'skipped' }));

    expect(said(cards(el)[0])).toContain('Skipped');
    expect(said(cards(el)[0])).toContain('Sam');
  });

  it('does not draw a mark answered after the cook has gone to another week', async () => {
    const el = await open(week());

    // The mark is left unanswered while the cook walks to the next week.
    let answer: (value: Outcome<MealPlanWeek>) => void = () => undefined;
    api.mark.and.returnValue(new Promise<Outcome<MealPlanWeek>>((resolve) => (answer = resolve)));

    const dinnerMenu = cards(el)[0].querySelectorAll<HTMLElement>('pc-menu-select')[2];
    dinnerMenu.querySelector('button')!.click();
    await settle();
    [...dinnerMenu.querySelectorAll<HTMLElement>('[role="menuitemradio"]')]
      .find((item) => said(item).includes('Eating out'))!
      .click();

    const next = week().nextWeekStart!;
    api.week.and.returnValue(ok({ ...week(), weekStart: next, label: 'The week after' }));
    await harness.navigateByUrl(`/households/felkins/meal-plans/${next}`);
    await settle();

    // The answer for the week they left lands last, and is dropped rather than drawn under the new week's heading.
    answer({ ok: true, value: week({}, { dinner: 'eating-out' }) });
    await settle();

    expect(said(harness.routeNativeElement!)).toContain('The week after');
    expect(said(harness.routeNativeElement!)).not.toContain('Eating out');
  });

  it('says so rather than dropping a second choice made while the first is still saving', async () => {
    const el = await open(week());
    let answer: (value: Outcome<MealPlanWeek>) => void = () => undefined;
    api.mark.and.returnValue(new Promise<Outcome<MealPlanWeek>>((resolve) => (answer = resolve)));

    const dinnerMenu = cards(el)[0].querySelectorAll<HTMLElement>('pc-menu-select')[2];
    const choose = async (words: string): Promise<void> => {
      dinnerMenu.querySelector('button')!.click();
      await settle();
      [...dinnerMenu.querySelectorAll<HTMLElement>('[role="menuitemradio"]')]
        .find((item) => said(item).includes(words))!
        .click();
      await settle();
    };

    await choose('Eating out');
    await choose('Skipped');

    expect(api.mark).toHaveBeenCalledTimes(1);
    expect(said(el)).toContain('still saving');

    answer({ ok: true, value: week({}, { dinner: 'eating-out' }) });
    await settle();
    expect(said(el)).toContain('Monday’s dinner: eating out.');
  });

  it('offers no mark on a meal a recipe is planned for, and says what the server refused', async () => {
    const el = await open();

    // Monday's dinner holds the tikka, so it has no marker menu: taking the recipe out comes first.
    expect(cards(el)[0].querySelectorAll('pc-menu-select').length).toBe(3);

    // And when somebody plans one into a meal this page still thinks is empty, the server's refusal is said.
    api.mark.and.resolveTo({
      ok: false,
      problem: {
        status: 422,
        code: 'household.meal_plan.meal_planned.unprocessable',
        title: 'Something is planned for that meal.',
        fieldErrors: {},
        retry: 'reread',
      },
    });
    api.week.and.returnValue(ok(week({ lunch: [TIKKA] })));

    const lunchMenu = cards(el)[0].querySelectorAll<HTMLElement>('pc-menu-select')[1];
    lunchMenu.querySelector('button')!.click();
    await settle();
    [...lunchMenu.querySelectorAll<HTMLElement>('[role="menuitemradio"]')]
      .find((item) => said(item).includes('Skipped'))!
      .click();
    await settle();

    expect(said(el)).toContain('Something is planned for that meal.');
    // And the week is read again, so the page shows what is actually there.
    expect(api.week).toHaveBeenCalledTimes(2);
  });

  it('builds the week into a list and says what it came to (MP-02, RP.5.10)', async () => {
    const el = await open();
    api.buildList.and.returnValue(
      ok({
        added: 7,
        alreadyThere: 2,
        recipes: 3,
        warnings: [],
        list: {
          id: 'list-1',
          name: 'Shopping list',
          toBuy: 9,
          ticked: 0,
          maxLines: 500,
          lines: [],
          recipes: [],
          items: [],
          store: null,
          aisles: [],
        },
      }),
    );

    [...el.querySelectorAll<HTMLButtonElement>('button')].find((b) => said(b) === 'Build the shopping list')!.click();
    await settle();

    drawer()
      .querySelector<HTMLFormElement>('#build-list')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();

    expect(api.buildList).toHaveBeenCalledWith('felkins', MONDAY, 'list-1', jasmine.any(String));
    // The server's own figures, in words, and the drawer closed.
    expect(said(el)).toContain('Added 7 things from 3 recipes; the rest was on the list already.');
    expect(document.querySelector('[role="dialog"]')).toBeNull();
  });

  it('presses the build once, with a fresh key each time the drawer opens', async () => {
    const el = await open();
    const list = {
      id: 'list-1',
      name: 'Shopping list',
      toBuy: 2,
      ticked: 0,
      maxLines: 500,
      lines: [],
      recipes: [],
      items: [],
      store: null,
      aisles: [],
    };
    let answer: (value: Outcome<BuiltFromPlan>) => void = () => undefined;
    api.buildList.and.returnValue(new Promise<Outcome<BuiltFromPlan>>((resolve) => (answer = resolve)));

    const press = (): void =>
      [...el.querySelectorAll<HTMLButtonElement>('button')].find((b) => said(b) === 'Build the shopping list')!.click();

    press();
    await settle();
    const submit = (): void => {
      drawer()
        .querySelector<HTMLFormElement>('#build-list')!
        .dispatchEvent(new Event('submit', { cancelable: true }));
    };

    submit();
    await settle();
    // A second submit while the first is on its way is not a second build.
    submit();
    await settle();
    expect(api.buildList).toHaveBeenCalledTimes(1);
    expect(drawer().querySelector('button[type="submit"]')!.getAttribute('aria-disabled')).toBe('true');

    answer({ ok: true, value: { added: 2, alreadyThere: 0, recipes: 1, warnings: [], list } });
    await settle();

    // The next press is its own press, with its own key: pressing again later is a new build, not a retry.
    api.buildList.and.returnValue(ok({ added: 0, alreadyThere: 2, recipes: 1, warnings: [], list }));
    press();
    await settle();
    submit();
    await settle();

    const keys = api.buildList.calls.allArgs().map((args) => args[3]);
    expect(keys.length).toBe(2);
    expect(keys[0]).not.toBe(keys[1]);
    expect(said(el)).toContain('Everything this week asks for is on the list already.');
  });

  it('says the recipe a build could not read, and keeps the drawer open when it is refused', async () => {
    const el = await open();
    api.buildList.and.returnValue(
      ok({
        added: 2,
        alreadyThere: 0,
        recipes: 1,
        warnings: [{ path: 'listId', message: '“Sheet-pan gnocchi” couldn’t be read just now.' }],
        list: {
          id: 'list-1',
          name: 'Shopping list',
          toBuy: 2,
          ticked: 0,
          maxLines: 500,
          lines: [],
          recipes: [],
          items: [],
          store: null,
          aisles: [],
        },
      }),
    );

    [...el.querySelectorAll<HTMLButtonElement>('button')].find((b) => said(b) === 'Build the shopping list')!.click();
    await settle();
    drawer()
      .querySelector<HTMLFormElement>('#build-list')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();

    expect(said(el)).toContain('couldn’t be read just now');

    // And a refusal stays in the drawer, where the cook can try again or choose another list.
    api.buildList.and.resolveTo({
      ok: false,
      problem: {
        status: 422,
        code: 'household.shopping_list.full.unprocessable',
        title: 'That is more than the list holds.',
        fieldErrors: {},
        retry: 'none',
      },
    });
    [...el.querySelectorAll<HTMLButtonElement>('button')].find((b) => said(b) === 'Build the shopping list')!.click();
    await settle();
    drawer()
      .querySelector<HTMLFormElement>('#build-list')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();

    expect(said(drawer())).toContain('That is more than the list holds.');
    expect(document.querySelector('[role="dialog"]')).not.toBeNull();
  });

  it('keeps a way to another week when this one could not be read', async () => {
    api.week.and.resolveTo({
      ok: false,
      problem: { status: 503, code: 'household.unavailable', title: 'Not just now.', fieldErrors: {}, retry: 'later' },
    });
    harness = await RouterTestingHarness.create(`/households/felkins/meal-plans/${week().days[6].date}`);
    await settle();
    const el = harness.routeNativeElement!;

    // The week navigation is drawn even though no week was read, so a week that will not load is not a dead end.
    expect(el.querySelector('nav[aria-label="Which week"]')).not.toBeNull();
    expect([...el.querySelectorAll('nav button')].map(said)).toContain('This week');
  });

  it('says the week may be behind the household’s own plan when it could not be read again', async () => {
    const el = await open();
    api.remove.and.returnValue(ok(true));
    api.week.and.resolveTo({
      ok: false,
      problem: { status: 503, code: 'household.unavailable', title: 'Not just now.', fieldErrors: {}, retry: 'later' },
    });

    el.querySelector<HTMLButtonElement>('[aria-label="Take Chicken tikka masala out of Monday Dinner"]')!.click();
    await settle();

    // The removal was made, and what is on screen is the week before it: said, not left to be trusted.
    expect(said(el)).toContain('may be behind it');
    expect(said(el)).toContain('Chicken tikka masala');

    api.week.and.returnValue(ok(week()));
    [...el.querySelectorAll<HTMLButtonElement>('button')].find((b) => said(b).includes('Read it again'))!.click();
    await settle();

    expect(said(el)).not.toContain('may be behind it');
    expect(said(el)).toContain('Nothing planned this week yet.');
  });

  it('opens the Monday the cook is in when the address names no week', async () => {
    api.week.and.returnValue(ok(week()));
    harness = await RouterTestingHarness.create('/households/felkins/meal-plan');
    await settle();

    expect(TestBed.inject(Router).url).toBe(`/households/felkins/meal-plans/${MONDAY}`);
    expect(api.week).toHaveBeenCalledWith('felkins', MONDAY);
  });
});
