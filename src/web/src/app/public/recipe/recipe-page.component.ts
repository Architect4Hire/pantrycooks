import { DOCUMENT, DatePipe, formatDate } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  afterNextRender,
  computed,
  inject,
  linkedSignal,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcBadgeComponent,
  PcButtonComponent,
  PcCardGridComponent,
  PcFactComponent,
  PcFactsComponent,
  PcIconComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcRuledListComponent,
  PcSegmentedComponent,
  PcSegmentedOption,
  PcServingsStepperComponent,
  PcSheetComponent,
  PcTimerButtonComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';
import { map } from 'rxjs';

import { injectPublicOrigin } from '../../core/public-origin';
import { CheckOff } from '../../core/cooking/check-off';
import { CookingPlatform } from '../../core/cooking/cooking-platform';
import { StepTimers, TimerTarget } from '../../core/cooking/step-timers';
import { AdSlot } from '../../models/ad.models';
import { AllergenState, DietState, MeasuringSystem, Recipe, RecipeStep } from '../../models/recipe.models';
import { AdSlotComponent } from '../../shared/ad-slot/ad-slot.component';
import { AffiliateLinksComponent } from '../../shared/affiliate-links/affiliate-links.component';
import { IngredientChecklistComponent } from '../../shared/cooking/ingredient-checklist.component';
import { TimersTrayComponent } from '../../shared/cooking/timers-tray.component';
import { PreferencesApiService } from '../../services/preferences-api.service';
import { MAX_SERVINGS, MIN_SERVINGS, RecipesApiService, unitsParam } from '../../services/recipes-api.service';
import { SessionService } from '../../services/session.service';
import { KitchenPanelComponent } from './kitchen-panel.component';
import { PlanPanelComponent } from './plan-panel.component';
import { RecipeBoxPanelComponent } from './recipe-box-panel.component';
import { ShoppingListPanelComponent } from './shopping-list-panel.component';
import { MadeItPanelComponent } from './made-it-panel.component';
import { RecipeMadeItsComponent } from './recipe-made-its.component';
import { RecipeReviewsComponent } from './recipe-reviews.component';
import { YourRatingPanelComponent } from './your-rating-panel.component';
import { RecipeHead } from './recipe-head';
import { RecipePage } from './recipe-page.resolver';
import { RecipePictureComponent } from './recipe-picture.component';
import { canonicalUrl } from '../../core/seo/canonical';
import { PageHead } from '../../core/seo/page-head';
import { SITE_NAME } from '../../core/seo/structured-data';
import { recipePath } from './recipe-structured-data';
import {
  ALLERGEN_STATE_WORDS,
  DIET_STATE_WORDS,
  DIFFICULTY_WORDS,
  SOURCE_WORDS,
  conversionWords,
  notConvertedWords,
  creditWords,
  minutesWords,
  scaledAmountWords,
  scaledNoteWords,
  servingsWords,
  tagRows,
  taxonomyRows,
  timerLength,
  timerWords,
} from './recipe-words';

const ALLERGEN_ORDER: readonly AllergenState[] = ['contains', 'not-confirmed', 'does-not-contain'];
const DIET_ORDER: readonly DietState[] = ['suitable', 'not-confirmed', 'not-suitable'];

/**
 * The public recipe page (RP.1.10, RC-12): a **detail page**, server-rendered, readable with JavaScript off, as the
 * mockup's `index.html` lays it out — the head with the recipe's picture and badges, its facts, the pantry panel, the
 * ingredients beside the method, its diet and allergen labels and what it is, with the plan and the list in a rail.
 *
 * Everything on it is the server's: the step numbers, the total time, the tag states, the headings to draw. The page
 * writes words around them and computes nothing (`.claude/rules/frontend.md`). What is personal — the pantry, the
 * plan, the list — is a signed-out prompt until each feature's prompt ships, and is never in the server's HTML.
 *
 * On paper (RP.1.11, CK-09) it is a recipe card: the title, the facts, the ingredients, the method, the allergen
 * labels with their caveat, and the address it came from. Only what the template marks `on-paper` prints, so anything
 * a later prompt adds — an ad, the reviews — stays off paper unless it asks to be on it. "Print or save as PDF" opens
 * the browser's own print dialog, whose PDF destination is the saved copy; nothing makes a PDF on the server.
 *
 * The servings stepper (RP.2.1, CK-01) sits at the top of the ingredients, as the mockup has it, for a recipe that says
 * how many it serves. A press reads the recipe again scaled to the new count and shows the server's amounts — the page
 * multiplies and rounds nothing — keeping the amounts on screen until they arrive, and putting the count back if the
 * read fails. The count is in the address (`?servings=6`), which the server renders scaled too.
 *
 * Beside it, a US / Metric toggle (RP.2.2, CK-02) starts on the system the recipe is written in, reads it again in the
 * other, and keeps the choice in the address (`?units=metric`). A signed-in cook whose account prefers the other system
 * sees it switched once the page has loaded, unless the address already chose.
 *
 * The recipe is read by {@link recipePageResolver} before the page renders, which also sets the response's status:
 * a 301 for a retired slug, a 404 for a recipe that is not public, a 503 when Recipes did not answer. One page head
 * serves all three, its heading saying which.
 */
@Component({
  selector: 'pc-recipe-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe,
    RouterLink,
    PcBackLinkComponent,
    PcBadgeComponent,
    PcButtonComponent,
    PcCardGridComponent,
    PcFactComponent,
    PcFactsComponent,
    PcIconComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcRuledListComponent,
    PcSegmentedComponent,
    PcServingsStepperComponent,
    PcSheetComponent,
    PcTimerButtonComponent,
    PcTopicCardComponent,
    AdSlotComponent,
    AffiliateLinksComponent,
    IngredientChecklistComponent,
    TimersTrayComponent,
    KitchenPanelComponent,
    PlanPanelComponent,
    RecipeBoxPanelComponent,
    ShoppingListPanelComponent,
    MadeItPanelComponent,
    RecipeMadeItsComponent,
    RecipeReviewsComponent,
    YourRatingPanelComponent,
    RecipePictureComponent,
  ],
  providers: [PageHead, RecipeHead],
  templateUrl: './recipe-page.component.html',
  styleUrl: './recipe-page.component.scss',
})
export class RecipePageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly head = inject(RecipeHead);
  private readonly document = inject(DOCUMENT);
  private readonly origin = injectPublicOrigin();
  private readonly router = inject(Router);
  private readonly recipes = inject(RecipesApiService);
  private readonly session = inject(SessionService);
  private readonly preferences = inject(PreferencesApiService);
  private readonly checkOff = inject(CheckOff);
  private readonly platform = inject(CookingPlatform);
  protected readonly timers = inject(StepTimers);
  protected readonly timerLength = timerLength;

  protected readonly page = toSignal(this.route.data.pipe(map((data) => data['page'] as RecipePage)), {
    requireSync: true,
  });
  protected readonly recipe = computed(() => {
    const page = this.page();
    return page.kind === 'ready' ? page.recipe : null;
  });

  protected readonly heading = computed(() => {
    const page = this.page();
    return page.kind === 'ready'
      ? page.recipe.title
      : page.kind === 'not-found'
        ? 'We can’t find that recipe'
        : 'This recipe can’t be shown right now';
  });
  protected readonly lede = computed(() => this.recipe()?.summary ?? '');

  /**
   * The recipe whose ingredient lines are on screen: the one the page was opened with, then each scaled read that
   * answered (RP.2.1). Everything else on the page — the head, the method, the structured data — is the recipe as
   * written, whatever the count.
   */
  protected readonly shown = linkedSignal<Recipe | null>(() => this.recipe());
  /** How many the recipe serves as written; null for one that does not say, which shows no stepper. */
  protected readonly baseServings = computed(() => this.recipe()?.yield?.servings ?? null);
  /** The count on the stepper: the one asked for, ahead of the amounts while they are on their way. */
  protected readonly servings = linkedSignal(() => this.shown()?.scaling?.servings ?? this.baseServings());
  /** The count the amounts on screen are for. */
  protected readonly shownServings = computed(() => this.shown()?.scaling?.servings ?? this.baseServings());
  /** The system the recipe is written in: what the toggle starts on. */
  protected readonly writtenSystem = computed<MeasuringSystem>(() => this.recipe()?.units.written ?? 'us');
  /** The system the amounts on screen are in. */
  protected readonly shownSystem = computed<MeasuringSystem>(() => this.shown()?.units.asked ?? this.writtenSystem());
  /** The system on the toggle: the one asked for, ahead of the amounts while they are on their way. */
  protected readonly system = linkedSignal<MeasuringSystem>(() => this.shownSystem());
  /** Every ingredient line as it is on screen, in order: what the shopping list panel offers (RP.5.2). */
  protected readonly shownLines = computed(() =>
    (this.shown()?.ingredientGroups ?? []).flatMap((group) => group.lines),
  );
  /** Whether the amounts on screen were converted into the other system. */
  protected readonly converted = computed(() => this.shownSystem() !== this.writtenSystem());
  protected readonly systems: readonly PcSegmentedOption[] = [
    { value: 'us', label: 'US' },
    { value: 'metric', label: 'Metric' },
  ];
  /** Whether the amounts on screen are for another count than the recipe's own. */
  protected readonly scaled = computed(() => {
    const shown = this.shownServings();
    return shown !== null && shown !== this.baseServings();
  });
  /** A scaled read is on its way: the amounts on screen are the last ones the server gave. */
  protected readonly scaling = signal(false);
  /** The last scaled read failed: said once, beside the stepper, until the next press. */
  protected readonly scalingFailed = signal(false);
  protected readonly minServings = MIN_SERVINGS;
  protected readonly maxServings = MAX_SERVINGS;
  protected readonly scaledAmountWords = scaledAmountWords;
  protected readonly scaledNoteWords = scaledNoteWords;
  protected readonly servingsWords = servingsWords;
  protected readonly conversionWords = conversionWords;
  protected readonly notConvertedWords = notConvertedWords;
  /** What a line left as written says, in this read's terms. */
  protected readonly leftAloneWords = computed(() =>
    this.scaled()
      ? `not scaled: adjust it for ${servingsWords(this.shownServings() ?? 1)}`
      : this.converted()
        ? notConvertedWords(this.shownSystem())
        : '',
  );
  /** How many lines are ticked off: "Clear checks" shows once there is one (RP.2.5). */
  protected readonly checkedCount = computed(() => {
    const recipe = this.recipe();
    return recipe ? this.checkOff.count(recipe.id) : 0;
  });
  /** Cook mode at the count and in the system on screen (RP.2.3). */
  protected readonly cookParams = computed(() => ({
    servings: this.scaled() ? this.shownServings() : null,
    units: this.converted() ? this.shownSystem() : null,
  }));
  /** Set after the first render: what the tab holds is read only from then on. */
  private rendered = false;
  /** Which press the latest read answers, so an answer that arrives after a later press is dropped. */
  private press = 0;

  protected readonly tested = computed(() => this.recipe()?.tested ?? false);

  /**
   * The badge's words: "Tested" with the date our kitchen marked it, where there is one (ED-01, RP.4.2). The date is
   * in the badge's own text rather than beside it, so the mark is never a colour and a glyph alone, and null where
   * the recipe carries no mark, so the head draws no badge.
   */
  protected readonly testedWords = computed(() => {
    const recipe = this.recipe();
    if (!recipe?.tested) return null;

    const marked = recipe.testedAt === null ? null : formatDate(recipe.testedAt, 'longDate', 'en-US', 'UTC');
    return marked === null ? 'Tested' : `Tested · ${marked}`;
  });

  /** What our kitchen found, where it has cooked this recipe. Its own words; the server says whether to show them. */
  protected readonly testerNotes = computed(() => this.recipe()?.testerNotes ?? null);
  protected readonly allergenRows = computed(() =>
    tagRows(this.recipe()?.allergens ?? [], ALLERGEN_ORDER, ALLERGEN_STATE_WORDS),
  );
  protected readonly dietRows = computed(() => tagRows(this.recipe()?.diets ?? [], DIET_ORDER, DIET_STATE_WORDS));
  protected readonly taxonomyRows = computed(() => {
    const recipe = this.recipe();
    return recipe ? taxonomyRows(recipe.taxonomy) : [];
  });
  protected readonly hasIngredients = computed(
    () => this.recipe()?.ingredientGroups.some((group) => group.lines.length > 0) ?? false,
  );
  protected readonly hasSteps = computed(
    () => this.recipe()?.stepGroups.some((group) => group.steps.length > 0) ?? false,
  );
  /**
   * Where a printed copy says it came from: the page's canonical address, the same one its `<link rel="canonical">`
   * names, written out because a link on paper cannot be followed (PC-168).
   */
  protected readonly source = computed(() => {
    const recipe = this.recipe();
    return recipe ? `${SITE_NAME} · ${canonicalUrl(recipePath(recipe.slug), this.origin)}` : '';
  });
  /** When the labels this copy prints were worked out: the moment the page read the recipe (PC-167). */
  /** The recipe's ratings and published reviews as the page was rendered with them, or null (CM-03, RP.3.7). */
  protected readonly reviews = computed(() => {
    const page = this.page();
    return page.kind === 'ready' ? page.reviews : null;
  });

  /** The recipe's made-it figures and the first page of its gallery, or null (CM-04, RP.3.8). */
  protected readonly madeIts = computed(() => {
    const page = this.page();
    return page.kind === 'ready' ? page.madeIts : null;
  });

  /** The affiliate links for what the recipe uses (GR-09, RP.4.6); none draws no card. */
  protected readonly affiliates = computed(() => {
    const page = this.page();
    return page.kind === 'ready' ? page.affiliates : [];
  });

  /** The ad slot for one place in this page, or none: the server says which there are (MN-01, RP.4.7). */
  protected ad(key: string): AdSlot | null {
    const page = this.page();
    return page.kind === 'ready' ? (page.ads.find((slot) => slot.key === key) ?? null) : null;
  }

  protected readonly readAt = computed(() => {
    const page = this.page();
    return page.kind === 'ready' ? page.readAt : null;
  });
  protected readonly heroCredit = computed(() => {
    const hero = this.recipe()?.heroPicture;
    return hero ? creditWords(hero) : null;
  });

  /**
   * This recipe's own path, for the "Try again" link of a page Recipes did not answer: built from the slug, not read
   * from the router, whose URL during a navigation may still be the one before it.
   */
  protected readonly here = recipePath(this.route.snapshot.paramMap.get('slug') ?? '');

  protected readonly minutesWords = minutesWords;
  protected readonly timerWords = timerWords;
  protected readonly creditWords = creditWords;
  protected readonly difficultyWords = DIFFICULTY_WORDS;
  protected readonly sourceWords = SOURCE_WORDS;

  constructor() {
    // Written as the data arrives rather than from an effect, so the server has the head in hand before it
    // serializes the page.
    this.route.data.pipe(takeUntilDestroyed()).subscribe((data) => {
      const page = data['page'] as RecipePage;
      this.head.show(page, this.origin);
      // Another recipe in the same page (an in-app link): its checks, once the page is in the browser.
      if (this.rendered && page.kind === 'ready') this.checkOff.load(page.recipe.id);
    });
    inject(DestroyRef).onDestroy(() => this.head.clear());

    // A signed-in cook's own system (RP.0.7), applied once the page has loaded and only in the browser: the server's
    // page is the same for every visitor. An address that already chose a system is the cook's latest word, and wins.
    afterNextRender(async () => {
      // The tab's checks and timers, and what this browser can do for a timer: the browser's to say, after render,
      // so hydration finds the server's page.
      this.rendered = true;
      const recipe = this.recipe();
      if (recipe) this.checkOff.load(recipe.id);
      this.timers.restore();
      this.platform.detect();

      if (unitsParam(this.route.snapshot.queryParamMap.get('units')) !== null) return;
      await this.session.ensureChecked();
      if (this.session.session().status !== 'signed-in') return;
      const answer = await this.preferences.getPreferences();
      const preferred = answer.ok ? unitsParam(answer.value.unitSystem) : null;
      if (preferred !== null && preferred !== this.shownSystem() && this.recipe()) {
        await this.reread(this.servings(), preferred, { address: false });
      }
    });
  }

  /**
   * Reads the recipe scaled to `count` (RP.2.1), and shows its amounts when they arrive. The count is asked for even
   * when it is the recipe's own, rather than reading the recipe as written: that read would count as another view of
   * the page (PC-232), and the server answers its own count with the author's text anyway.
   */
  protected scaleTo(count: number): Promise<void> {
    return this.baseServings() === null ? Promise.resolve() : this.reread(count, this.system());
  }

  /** Reads the recipe again in `system` (RP.2.2), at the count on the stepper. */
  protected showIn(system: string): Promise<void> {
    const chosen = unitsParam(system);
    return chosen === null ? Promise.resolve() : this.reread(this.servings(), chosen);
  }

  /**
   * Reads the recipe scaled to `count` and shown in `system`, and shows its amounts when they arrive; the page
   * multiplies and converts nothing itself. The system is always named, even the one the recipe is written in, and so
   * is the recipe's own count: a read naming neither would count as another view of the page (PC-232). On a failure the
   * stepper and the toggle go back to what the amounts on screen are for.
   */
  private async reread(count: number | null, system: MeasuringSystem, options = { address: true }): Promise<void> {
    const recipe = this.recipe();
    if (!recipe) return;

    const press = ++this.press;
    this.servings.set(count);
    this.system.set(system);
    this.scaling.set(true);
    this.scalingFailed.set(false);

    const answer = await this.recipes.getRecipe(recipe.slug, count, system);
    // A later press, or another recipe, has taken over: this answer is for nothing on screen.
    if (press !== this.press || this.recipe()?.id !== recipe.id) return;

    this.scaling.set(false);
    if (!answer.ok || answer.value.id !== recipe.id) {
      this.scalingFailed.set(true);
      this.servings.set(this.shownServings());
      this.system.set(this.shownSystem());
      return;
    }

    this.shown.set(answer.value);
    if (!options.address) return;
    const base = this.baseServings();
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: {
        servings: count === null || count === base ? null : count,
        units: system === this.writtenSystem() ? null : system,
      },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  }

  /** The timer a step's button starts (RP.2.4). */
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

  protected clearChecks(): void {
    const recipe = this.recipe();
    if (recipe) this.checkOff.clear(recipe.id);
  }

  /**
   * Opens the browser's print dialog, where "Save as PDF" is one of the destinations (PC-164). Only a click calls
   * it, and a click only happens in a browser, so the server never reaches for `window`.
   */
  protected print(): void {
    this.document.defaultView?.print();
  }
}
