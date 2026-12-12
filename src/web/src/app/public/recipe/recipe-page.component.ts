import { DOCUMENT, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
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
  PcSheetComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';
import { map } from 'rxjs';

import { injectPublicOrigin } from '../../core/public-origin';
import { AllergenState, DietState } from '../../models/recipe.models';
import { KitchenPanelComponent } from './kitchen-panel.component';
import { RecipeBoxPanelComponent } from './recipe-box-panel.component';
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
  creditWords,
  minutesWords,
  tagRows,
  taxonomyRows,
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
    PcSheetComponent,
    PcTopicCardComponent,
    KitchenPanelComponent,
    RecipeBoxPanelComponent,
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

  protected readonly tested = computed(() => this.recipe()?.tested ?? false);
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
    this.route.data
      .pipe(takeUntilDestroyed())
      .subscribe((data) => this.head.show(data['page'] as RecipePage, this.origin));
    inject(DestroyRef).onDestroy(() => this.head.clear());
  }

  /**
   * Opens the browser's print dialog, where "Save as PDF" is one of the destinations (PC-164). Only a click calls
   * it, and a click only happens in a browser, so the server never reaches for `window`.
   */
  protected print(): void {
    this.document.defaultView?.print();
  }
}
