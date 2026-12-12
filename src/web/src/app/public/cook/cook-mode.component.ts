import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcDrawerComponent,
  PcNoticeComponent,
  PcProgressComponent,
  PcSwitchComponent,
  PcTimerButtonComponent,
} from '@pantry-cooks/ui';
import { map } from 'rxjs';

import { CheckOff } from '../../core/cooking/check-off';
import { CookingPlatform } from '../../core/cooking/cooking-platform';
import { ScreenWakeLock } from '../../core/cooking/screen-wake-lock';
import { StepTimers, TimerTarget } from '../../core/cooking/step-timers';
import { injectPublicOrigin } from '../../core/public-origin';
import { canonicalUrl } from '../../core/seo/canonical';
import { PageHead } from '../../core/seo/page-head';
import { SITE_NAME } from '../../core/seo/structured-data';
import { Recipe, RecipeLine, RecipeStep } from '../../models/recipe.models';
import { IngredientChecklistComponent } from '../../shared/cooking/ingredient-checklist.component';
import { TimersTrayComponent } from '../../shared/cooking/timers-tray.component';
import { RecipePage } from '../recipe/recipe-page.resolver';
import { RecipePictureComponent } from '../recipe/recipe-picture.component';
import { recipePath } from '../recipe/recipe-structured-data';
import { notConvertedWords, servingsWords, timerLength } from '../recipe/recipe-words';

/** One step of the method, with the group heading it sits under. */
interface CookStep {
  readonly step: RecipeStep;
  readonly heading: string | null;
}

/** What keeps its own keys: fields a cook types into. */
const TEXT_ENTRY =
  'input:not([type="checkbox"]):not([type="radio"]):not([type="button"]):not([type="submit"]), textarea, select, [contenteditable="true"]';

/** How far a finger must travel sideways, in pixels, before a swipe turns the step. */
const SWIPE_DISTANCE = 50;

/**
 * Cook mode (RP.2.3, CK-03): a **flow**, one step of the method to a screen, in large type, with the ingredients
 * the step uses beside it and its timer in reach — full-screen (the frame's `focus`: no header, footer or ads) and
 * tomato, cook mode's tone.
 *
 * - **Every control works without touch.** Previous and Next are buttons; ← and → (and PageUp, PageDown) move between
 *   steps, Home and End go to the ends, and Escape goes back to the recipe. A sideways swipe turns the step too.
 * - **A step change is said once**: focus moves to the step's heading, which reads "Step 3 of 8". No live region
 *   repeats it.
 * - **The step is in the address** (`?step=3`, replacing the entry rather than adding one), with the count and the
 *   system the recipe page was showing, so a reload keeps the cook's place and the amounts they were cooking from.
 * - **The screen stays on** while it is open ({@link ScreenWakeLock}), and the cook can turn that off; a browser that
 *   cannot hold it is said to.
 * - **Checks and timers are the tab's**, shared with the recipe page (RP.2.4, RP.2.5).
 *
 * Read through the recipe page's resolver, so a recipe that is not public is a 404 here too. Not for search engines:
 * `noindex`, with the recipe page as its canonical.
 */
@Component({
  selector: 'pc-cook-mode',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcBackLinkComponent,
    PcButtonComponent,
    PcDrawerComponent,
    PcNoticeComponent,
    PcProgressComponent,
    PcSwitchComponent,
    PcTimerButtonComponent,
    IngredientChecklistComponent,
    TimersTrayComponent,
    RecipePictureComponent,
  ],
  providers: [PageHead, ScreenWakeLock],
  host: { '(document:keydown)': 'onKeydown($event)' },
  templateUrl: './cook-mode.component.html',
  styleUrl: './cook-mode.component.scss',
})
export class CookModeComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly head = inject(PageHead);
  private readonly origin = injectPublicOrigin();
  private readonly checkOff = inject(CheckOff);
  private readonly platform = inject(CookingPlatform);
  protected readonly timers = inject(StepTimers);
  protected readonly wakeLock = inject(ScreenWakeLock);
  protected readonly timerLength = timerLength;

  protected readonly page = toSignal(this.route.data.pipe(map((data) => data['page'] as RecipePage)), {
    requireSync: true,
  });
  protected readonly recipe = computed(() => {
    const page = this.page();
    return page.kind === 'ready' ? page.recipe : null;
  });

  /** The page's one headline: the recipe, or why there is none. */
  protected readonly headline = computed(() => {
    const page = this.page();
    return page.kind === 'ready'
      ? page.recipe.title
      : page.kind === 'not-found'
        ? 'We can’t find that recipe'
        : 'This recipe can’t be shown right now';
  });

  /** Every step in order, through every group. */
  protected readonly steps = computed<readonly CookStep[]>(() =>
    (this.recipe()?.stepGroups ?? []).flatMap((group) => group.steps.map((step) => ({ step, heading: group.heading }))),
  );
  protected readonly total = computed(() => this.steps().length);

  /** The step on screen, from 0. */
  protected readonly index = signal(this.initialIndex());
  protected readonly current = computed<CookStep | null>(() => this.steps()[this.index()] ?? null);
  protected readonly isFirst = computed(() => this.index() === 0);
  protected readonly isLast = computed(() => this.index() >= this.total() - 1);
  protected readonly where = computed(() => `Step ${this.index() + 1} of ${this.total()}`);
  protected readonly percent = computed(() =>
    this.total() === 0 ? 0 : Math.round(((this.index() + 1) / this.total()) * 100),
  );

  /** Every line of the recipe by its id, as the read asked for it (scaled, converted). */
  private readonly linesById = computed(() => {
    const lines = new Map<string, RecipeLine>();
    for (const group of this.recipe()?.ingredientGroups ?? []) for (const line of group.lines) lines.set(line.id, line);
    return lines;
  });
  /** The lines this step uses, in the recipe's order. */
  protected readonly stepLines = computed(() => {
    const ids = this.current()?.step.ingredientLineIds ?? [];
    const lines = this.linesById();
    return ids.map((id) => lines.get(id)).filter((line): line is RecipeLine => line !== undefined);
  });

  /** What a line left as written says, in this read's terms, as the recipe page says it. */
  protected readonly leftAloneWords = computed(() => {
    const recipe = this.recipe();
    if (!recipe) return '';
    if (recipe.scaling && recipe.scaling.servings !== recipe.scaling.recipeServings) {
      return `not scaled: adjust it for ${servingsWords(recipe.scaling.servings)}`;
    }
    return recipe.units.asked && recipe.units.asked !== recipe.units.written
      ? notConvertedWords(recipe.units.asked)
      : '';
  });

  /** The count and system the recipe page was showing, carried back to it. */
  protected readonly recipeParams = computed(() => ({
    servings: this.route.snapshot.queryParamMap.get('servings'),
    units: this.route.snapshot.queryParamMap.get('units'),
  }));

  /** The drawer with every ingredient. */
  protected readonly allOpen = signal(false);
  /** Whether the browser has told us what it can do: the screen line waits for it rather than guess on the server. */
  protected readonly detected = computed(() => this.platform.capabilities() !== null);

  private readonly heading = viewChild<ElementRef<HTMLElement>>('stepHeading');
  private swipeStart: { x: number; y: number } | null = null;
  /** Set after the first render: what the tab holds is read only from then on, so hydration finds the server's page. */
  private rendered = false;

  constructor() {
    this.route.data.pipe(takeUntilDestroyed()).subscribe((data) => {
      const page = data['page'] as RecipePage;
      this.showHead(page);
      // Another recipe in the same page (an in-app link): its checks, once the page is in the browser.
      if (this.rendered && page.kind === 'ready') this.checkOff.load(page.recipe.id);
    });
    inject(DestroyRef).onDestroy(() => this.head.clear());

    afterNextRender(() => {
      this.rendered = true;
      const recipe = this.recipe();
      if (recipe) this.checkOff.load(recipe.id);
      this.timers.restore();
      this.platform.detect();
      void this.wakeLock.acquire();
    });
  }

  protected previous(): void {
    this.go(this.index() - 1);
  }

  protected next(): void {
    this.go(this.index() + 1);
  }

  /** Back to the recipe, at the count and in the system it was showing. */
  protected exit(): void {
    const recipe = this.recipe();
    if (recipe) void this.router.navigate(['/recipes', recipe.slug], { queryParams: this.recipeParams() });
  }

  protected onKeydown(event: KeyboardEvent): void {
    // A key a control has already handled — Escape closing the drawer — is not also a move.
    if (event.defaultPrevented || !this.recipe() || this.allOpen() || event.altKey || event.ctrlKey || event.metaKey)
      return;
    // Only typing keeps its keys: a ticked checkbox or the switch leaves the arrows to the steps. A key pressed with
    // nothing focused is the document's own, which is no element.
    const target = event.target;
    if (target instanceof Element && target.closest(TEXT_ENTRY)) return;

    const moves: Record<string, () => void> = {
      ArrowRight: () => this.next(),
      PageDown: () => this.next(),
      ArrowLeft: () => this.previous(),
      PageUp: () => this.previous(),
      Home: () => this.go(0),
      End: () => this.go(this.total() - 1),
      Escape: () => this.exit(),
    };
    const move = moves[event.key];
    if (!move) return;
    event.preventDefault();
    move();
  }

  /** A swipe is a finger or a pen on the step, never a mouse selecting its text or a drag that began on a control. */
  protected onPointerDown(event: PointerEvent): void {
    const onControl = event.target instanceof Element && event.target.closest('button, a, input, label, select');
    this.swipeStart = event.pointerType === 'mouse' || onControl ? null : { x: event.clientX, y: event.clientY };
  }

  protected onPointerCancel(): void {
    this.swipeStart = null;
  }

  protected onPointerUp(event: PointerEvent): void {
    const start = this.swipeStart;
    this.swipeStart = null;
    if (!start) return;
    const dx = event.clientX - start.x;
    const dy = event.clientY - start.y;
    if (Math.abs(dx) < SWIPE_DISTANCE || Math.abs(dx) <= Math.abs(dy)) return;
    if (dx < 0) this.next();
    else this.previous();
  }

  protected timerTarget(recipe: Recipe, step: RecipeStep): TimerTarget {
    return {
      recipeId: recipe.id,
      recipeTitle: recipe.title,
      recipeSlug: recipe.slug,
      stepId: step.id,
      stepNumber: step.number,
      seconds: step.timerSeconds ?? 0,
    };
  }

  /** Moves to step `index` (from 0), says so, and keeps it in the address. Past either end does nothing. */
  private go(index: number): void {
    if (index < 0 || index >= this.total() || index === this.index()) return;
    this.index.set(index);
    this.heading()?.nativeElement.focus();
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { step: index === 0 ? null : index + 1 },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  }

  /** The step the address names (`?step=3`), within the method; the first otherwise. */
  private initialIndex(): number {
    const asked = Number(this.route.snapshot.queryParamMap.get('step'));
    const page = this.route.snapshot.data['page'] as RecipePage | undefined;
    const total =
      page?.kind === 'ready' ? page.recipe.stepGroups.reduce((count, group) => count + group.steps.length, 0) : 0;
    return Number.isInteger(asked) && asked >= 1 && asked <= total ? asked - 1 : 0;
  }

  private showHead(page: RecipePage): void {
    this.head.show(
      page.kind === 'ready'
        ? {
            title: `Cook: ${page.recipe.title} · ${SITE_NAME}`,
            noindex: true,
            canonical: canonicalUrl(recipePath(page.recipe.slug), this.origin),
          }
        : { title: `Recipe not found · ${SITE_NAME}`, noindex: true },
      SITE_NAME,
    );
  }
}
