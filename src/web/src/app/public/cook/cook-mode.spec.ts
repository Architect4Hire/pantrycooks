import { Component } from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { CheckOff } from '../../core/cooking/check-off';
import { StepTimers } from '../../core/cooking/step-timers';
import { Recipe, decodeRecipe } from '../../models/recipe.models';
import { RecipePage } from '../recipe/recipe-page.resolver';
import { CookModeComponent } from './cook-mode.component';

/** A published recipe as Recipes answers it: two groups of steps, one with a timer, each naming its lines. */
function recipe(overrides: Record<string, unknown> = {}): Recipe {
  const decoded = decodeRecipe({
    id: 'r1',
    slug: 'weeknight-chicken-traybake',
    redirectedFromSlug: null,
    title: 'Weeknight Chicken Traybake',
    summary: null,
    times: null,
    yield: { text: null, servings: 4, batch: null },
    difficulty: null,
    taxonomy: {},
    source: 'editorial',
    testKitchen: { tested: false, testedAt: null },
    heroPicture: null,
    gallery: [],
    ingredientGroups: [
      {
        id: 'g1',
        heading: null,
        lines: [
          { id: 'l1', text: '8 chicken thighs', structure: null },
          { id: 'l2', text: '2 tbsp olive oil', structure: null },
          { id: 'l3', text: '1 lemon', structure: null },
        ],
      },
    ],
    stepGroups: [
      {
        id: 's1',
        heading: 'Roast',
        steps: [
          { id: 'st1', number: 1, text: 'Heat the oven.', picture: null, timerSeconds: null, ingredientLineIds: [] },
          {
            id: 'st2',
            number: 2,
            text: 'Roast the chicken in the oil.',
            picture: null,
            timerSeconds: 2700,
            ingredientLineIds: ['l1', 'l2'],
          },
        ],
      },
      {
        id: 's2',
        heading: 'Finish',
        steps: [
          {
            id: 'st3',
            number: 3,
            text: 'Squeeze over the lemon.',
            picture: null,
            timerSeconds: 90,
            ingredientLineIds: ['l3'],
          },
        ],
      },
    ],
    publishedAt: null,
    updatedAt: '2026-12-01T10:00:00Z',
    tags: { diets: [], allergens: [] },
    ...overrides,
  });
  if (!decoded) throw new Error('The fixture no longer decodes.');
  return decoded;
}

@Component({ selector: 'pc-recipe-stand-in', template: 'The recipe page' })
class RecipeStandInComponent {}

class FakeWakeLock {
  requests = 0;
  request(): Promise<unknown> {
    this.requests++;
    return Promise.resolve({ released: false, release: () => Promise.resolve(), addEventListener: () => undefined });
  }
}

describe('CookModeComponent (RP.2.3)', () => {
  let page: RecipePage;
  let harness: RouterTestingHarness;
  let wakeLock: FakeWakeLock;

  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

  async function open(at = '/recipes/weeknight-chicken-traybake/cook'): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'recipes/:slug/cook', component: CookModeComponent, resolve: { page: () => page } },
          { path: 'recipes/:slug', component: RecipeStandInComponent },
        ]),
      ],
    });
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(at);
    harness.fixture.detectChanges();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();
    return harness.routeNativeElement!;
  }

  const key = (name: string) => {
    document.dispatchEvent(new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true }));
    harness.fixture.detectChanges();
  };
  const heading = (el: HTMLElement) => text(el.querySelector('#cook-step-heading'));
  const url = () => TestBed.inject(Router).url;
  const settle = async () => {
    for (let i = 0; i < 5; i++) await Promise.resolve();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();
  };

  beforeEach(() => {
    sessionStorage.clear();
    page = {
      kind: 'ready',
      recipe: recipe(),
      readAt: '2026-12-11T15:30:00Z',
      reviews: null,
      madeIts: null,
      affiliates: [],
      ads: [],
    };
    wakeLock = new FakeWakeLock();
    Object.defineProperty(navigator, 'wakeLock', { configurable: true, value: wakeLock });
  });

  afterEach(() => {
    harness?.fixture.destroy();
    delete (navigator as unknown as { wakeLock?: unknown }).wakeLock;
    sessionStorage.clear();
  });

  it('opens on the first step, one to a screen, with the recipe as its one headline and the steps as buttons', async () => {
    const el = await open();

    expect(el.querySelectorAll('h1').length).toBe(1);
    expect(text(el.querySelector('h1'))).toBe('Weeknight Chicken Traybake');
    expect(heading(el)).toBe('Step 1 of 3');
    expect(text(el.querySelector('.group'))).toBe('Roast');
    expect(text(el.querySelector('.cook-step .text'))).toBe('Heat the oven.');
    expect(text(el.querySelector('.for-step .none'))).toBe('No ingredients are named for this step.');

    const previous = el.querySelector<HTMLButtonElement>('nav.moves button')!;
    expect(previous.getAttribute('aria-disabled')).toBe('true');
    expect(el.querySelector('pc-progress')).not.toBeNull();
  });

  it('moves with the arrow keys, PageUp and PageDown, Home and End, focuses each step and says where it is', async () => {
    const el = await open();

    key('ArrowRight');
    expect(heading(el)).toBe('Step 2 of 3');
    // Said once: focus on the heading, which reads where the cook is, and no live region repeating it.
    expect(document.activeElement).toBe(el.querySelector('#cook-step-heading'));
    expect(el.querySelector('.announce, [aria-live="polite"]:not(pc-toast-region *)')).toBeNull();

    key('PageDown');
    expect(heading(el)).toBe('Step 3 of 3');
    key('ArrowRight'); // past the last: nothing
    expect(heading(el)).toBe('Step 3 of 3');

    key('Home');
    expect(heading(el)).toBe('Step 1 of 3');
    key('End');
    expect(heading(el)).toBe('Step 3 of 3');
    key('PageUp');
    key('ArrowLeft');
    expect(heading(el)).toBe('Step 1 of 3');
  });

  it('keeps the step in the address, replacing it, and opens on the step the address names', async () => {
    const el = await open();
    el.querySelector<HTMLButtonElement>('nav.moves button:last-child')!.click();
    harness.fixture.detectChanges();
    await settle();
    expect(url()).toBe('/recipes/weeknight-chicken-traybake/cook?step=2');

    harness.fixture.destroy();
    TestBed.resetTestingModule();
    const reopened = await open('/recipes/weeknight-chicken-traybake/cook?step=3');
    expect(heading(reopened)).toBe('Step 3 of 3');

    harness.fixture.destroy();
    TestBed.resetTestingModule();
    const outOfRange = await open('/recipes/weeknight-chicken-traybake/cook?step=12');
    expect(heading(outOfRange)).toBe('Step 1 of 3');
  });

  it('turns the step with a sideways swipe, and not with a scroll', async () => {
    const el = await open();
    const area = el.querySelector<HTMLElement>('.cook-step')!;
    const swipe = (fromX: number, toX: number, fromY = 100, toY = 100) => {
      area.dispatchEvent(
        new PointerEvent('pointerdown', { clientX: fromX, clientY: fromY, pointerType: 'touch', bubbles: true }),
      );
      area.dispatchEvent(new PointerEvent('pointerup', { clientX: toX, clientY: toY, bubbles: true }));
      harness.fixture.detectChanges();
    };

    swipe(300, 100);
    expect(heading(el)).toBe('Step 2 of 3');
    swipe(100, 300);
    expect(heading(el)).toBe('Step 1 of 3');
    swipe(200, 220, 100, 400); // mostly down: a scroll
    swipe(200, 230); // too short
    expect(heading(el)).toBe('Step 1 of 3');
  });

  it('never turns the step for a mouse selecting text, or a drag that began on a control', async () => {
    const el = await open('/recipes/weeknight-chicken-traybake/cook?step=2');
    const area = el.querySelector<HTMLElement>('.cook-step')!;
    const drag = (from: Element, pointerType: string) => {
      from.dispatchEvent(new PointerEvent('pointerdown', { clientX: 300, clientY: 100, pointerType, bubbles: true }));
      area.dispatchEvent(new PointerEvent('pointerup', { clientX: 50, clientY: 100, pointerType, bubbles: true }));
      harness.fixture.detectChanges();
    };

    drag(area, 'mouse');
    drag(el.querySelector('.cook-step pc-timer-button button')!, 'touch');
    expect(heading(el)).toBe('Step 2 of 3');
  });

  it('keeps the arrows for the steps after a tick, and Escape for the drawer while it is open', async () => {
    const el = await open('/recipes/weeknight-chicken-traybake/cook?step=2');
    const box = el.querySelector<HTMLInputElement>('.for-step input[type="checkbox"]')!;
    box.focus();
    box.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true }));
    harness.fixture.detectChanges();
    expect(heading(el)).toBe('Step 3 of 3');

    Array.from(el.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => text(b) === 'All ingredients')!
      .click();
    harness.fixture.detectChanges();
    // Escape pressed inside the drawer: the drawer takes it first and closes, and the key bubbles on to the page,
    // which must not also leave cook mode.
    const inside = document.activeElement ?? document.body;
    expect(inside.closest('pc-drawer, [role="dialog"]')).not.toBeNull();
    inside.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    harness.fixture.detectChanges();
    await settle();
    expect(url()).toContain('/cook');
  });

  it('shows the step’s own ingredients to tick off, shared with the recipe page, and every one in a drawer', async () => {
    const el = await open('/recipes/weeknight-chicken-traybake/cook?step=2');

    const rows = Array.from(el.querySelectorAll('.for-step pc-check-row')).map(text);
    expect(rows).toEqual(['8 chicken thighs', '2 tbsp olive oil']);

    el.querySelector<HTMLInputElement>('.for-step input[type="checkbox"]')!.click();
    harness.fixture.detectChanges();
    expect(TestBed.inject(CheckOff).isChecked('r1', 'l1')).toBeTrue();

    Array.from(el.querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => text(b) === 'All ingredients')!
      .click();
    harness.fixture.detectChanges();
    // The drawer moves its panel to <body> while it is open.
    const doc = TestBed.inject(DOCUMENT);
    const all = Array.from(doc.body.querySelectorAll('pc-check-row')).filter((row) =>
      row.querySelector('input')?.id.startsWith('all-'),
    );
    expect(all.map((row) => text(row.querySelector('.text')))).toEqual([
      '8 chicken thighs',
      '2 tbsp olive oil',
      '1 lemon',
    ]);
    // The same check, on the same line, in both lists.
    expect(doc.querySelector<HTMLInputElement>('#all-l1')!.checked).toBeTrue();
  });

  it('starts the step’s timer in the tab’s timers, named by its length in words when it is not whole minutes', async () => {
    const el = await open('/recipes/weeknight-chicken-traybake/cook?step=3');
    const button = el.querySelector<HTMLButtonElement>('.cook-step pc-timer-button button')!;
    expect(text(button)).toBe('Start 1 min 30 sec timer');

    button.click();
    harness.fixture.detectChanges();
    expect(TestBed.inject(StepTimers).view('r1', 'st3').state).toBe('running');
    expect(text(el.querySelector('pc-timers-tray h2'))).toBe('Timers');
    TestBed.inject(StepTimers).reset('r1:st3');
  });

  it('keeps the screen on once it has loaded, and offers to stop', async () => {
    const el = await open();
    await settle();

    expect(wakeLock.requests).toBe(1);
    expect(text(el.querySelector('pc-switch'))).toContain('Keep screen on');
  });

  it('says so where the browser cannot keep the screen on', async () => {
    Object.defineProperty(navigator, 'wakeLock', { configurable: true, value: undefined });
    const el = await open();
    await settle();

    expect(el.querySelector('pc-switch')).toBeNull();
    expect(text(el.querySelector('.bar .note'))).toBe(
      'Your browser can’t keep the screen on, so turn up your screen’s timeout while you cook.',
    );
  });

  it('goes back to the recipe on Escape and at the end, at the count and in the system it was showing', async () => {
    const el = await open('/recipes/weeknight-chicken-traybake/cook?servings=6&units=metric&step=3');
    const done = Array.from(el.querySelectorAll('a')).find((a) => text(a) === 'Done')!;
    expect(done.getAttribute('href')).toBe('/recipes/weeknight-chicken-traybake?servings=6&units=metric');

    key('Escape');
    await settle();
    expect(url()).toBe('/recipes/weeknight-chicken-traybake?servings=6&units=metric');
  });

  it('keeps itself out of the index, pointing at the recipe page', async () => {
    await open();
    const doc = TestBed.inject(DOCUMENT);
    expect(doc.head.querySelector('meta[name="robots"]')!.getAttribute('content')).toBe('noindex');
    expect(doc.head.querySelector('link[rel="canonical"]')!.getAttribute('href')).toContain(
      '/recipes/weeknight-chicken-traybake',
    );
    expect(doc.title).toContain('Cook: Weeknight Chicken Traybake');
  });

  it('says a recipe that is not public cannot be found', async () => {
    page = { kind: 'not-found' };
    const el = await open('/recipes/a-draft/cook');
    expect(text(el.querySelector('h1'))).toBe('We can’t find that recipe');
    expect(el.querySelector('nav.moves')).toBeNull();
  });
});
