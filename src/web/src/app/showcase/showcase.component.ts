import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import {
  PcFilterGroupComponent,
  PcFilterPanelComponent,
  PC_ILLUSTRATION_NAMES,
  PC_ICON_NAMES,
  PcAisleGroupComponent,
  PcAnchorNavComponent,
  PcAnchorNavItem,
  PcAvatarComponent,
  PcBackLinkComponent,
  PcBadgeComponent,
  PcBoardColumnComponent,
  PcBoardComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCardGridComponent,
  PcCheckRowComponent,
  PcCheckboxComponent,
  PcChipComponent,
  PcChipGroupComponent,
  PcChoiceGroupComponent,
  PcChoiceOption,
  PcComboboxComponent,
  PcComboboxOption,
  PcCountBadgeComponent,
  PcDialogComponent,
  PcDiffLegendComponent,
  PcDrawerComponent,
  PcEmptyStateComponent,
  PcEnterDirective,
  PcFactComponent,
  PcFactsComponent,
  PcFieldComponent,
  PcFieldRowComponent,
  PcFormSectionComponent,
  PcGeneratedComponent,
  PcGeneratedLabelComponent,
  PcIconComponent,
  PcIllustrationComponent,
  PcLightboxComponent,
  PcConsentBarComponent,
  PcListShellComponent,
  PcListShellState,
  PcLoadingBarComponent,
  PcMatchBarComponent,
  PcMediaCardComponent,
  PcMenuSelectComponent,
  PcMenuSelectOption,
  PcNoticeComponent,
  PcOptionCardComponent,
  PcOverflowMenuComponent,
  PcPageHeadComponent,
  PcPantryMatchComponent,
  PcPantryStatus,
  PcPantryStatusComponent,
  PcPlanDayComponent,
  PcProgressComponent,
  PcQuickActionComponent,
  PcRatingComponent,
  PcRecipeCardComponent,
  PcRuledListComponent,
  PcSearchFieldComponent,
  PcSegmentedComponent,
  PcSelectFieldComponent,
  PcServingsStepperComponent,
  PcSheetComponent,
  PcSkeletonComponent,
  PcSpinnerComponent,
  PcStatTileComponent,
  PcStatusPillComponent,
  PcStep,
  PcStepperComponent,
  PcSwitchComponent,
  PcTabPanelComponent,
  PcTabsComponent,
  PcThemeService,
  PcTimerAction,
  PcTimerButtonComponent,
  PcTimerState,
  PcToast,
  PcToastRegionComponent,
  PcTokenChipComponent,
  PcTokenChipKind,
  PcToolbarComponent,
  PcTopicCardComponent,
  PcUploadItem,
  PcUploaderComponent,
  PcValidationIssue,
  PcValidationSummaryComponent,
} from '@pantry-cooks/ui';

/** One ingredient line on the sample recipe, with the pantry status the server would have sent. */
interface SampleLine {
  readonly id: string;
  readonly quantity: string;
  readonly text: string;
  readonly status: PcPantryStatus;
  readonly where?: string;
}

/** One filter token on the sample search. */
interface SampleToken {
  readonly label: string;
  readonly kind: PcTokenChipKind;
}

/**
 * The design-system showcase: every part `@pantry-cooks/ui` exports, drawn with a real recipe, a pantry with
 * mixed statuses and a shared list, in whichever theme is on (`.claude/rules/design-system.md`).
 *
 * **A public page, on purpose.** It is routed in the server-rendered table, so every part renders on the server
 * before it hydrates — the SSR check the design system's verification asks for — and it is marked `noindex`: it is
 * a reference for the people building PantryCooks, not content. Nothing on it is personal or fetched; every figure
 * is sample data written here, standing in for what a service would send.
 *
 * It is outside the page contract (`scripts/check-page-contract.mjs`), because it sets every area's tone and draws
 * every state of every part side by side, which no page may.
 */
@Component({
  selector: 'pc-showcase',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    PcFilterGroupComponent,
    PcFilterPanelComponent,
    PcAisleGroupComponent,
    PcAnchorNavComponent,
    PcAvatarComponent,
    PcBackLinkComponent,
    PcBadgeComponent,
    PcBoardColumnComponent,
    PcBoardComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCardGridComponent,
    PcCheckRowComponent,
    PcCheckboxComponent,
    PcChipComponent,
    PcChipGroupComponent,
    PcChoiceGroupComponent,
    PcComboboxComponent,
    PcCountBadgeComponent,
    PcDialogComponent,
    PcDiffLegendComponent,
    PcDrawerComponent,
    PcEmptyStateComponent,
    PcEnterDirective,
    PcFactComponent,
    PcFactsComponent,
    PcFieldComponent,
    PcFieldRowComponent,
    PcFormSectionComponent,
    PcGeneratedComponent,
    PcGeneratedLabelComponent,
    PcIconComponent,
    PcIllustrationComponent,
    PcLightboxComponent,
    PcConsentBarComponent,
    PcListShellComponent,
    PcLoadingBarComponent,
    PcMatchBarComponent,
    PcMediaCardComponent,
    PcMenuSelectComponent,
    PcNoticeComponent,
    PcOptionCardComponent,
    PcOverflowMenuComponent,
    PcPageHeadComponent,
    PcPantryMatchComponent,
    PcPantryStatusComponent,
    PcPlanDayComponent,
    PcProgressComponent,
    PcQuickActionComponent,
    PcRatingComponent,
    PcRecipeCardComponent,
    PcRuledListComponent,
    PcSearchFieldComponent,
    PcSegmentedComponent,
    PcSelectFieldComponent,
    PcServingsStepperComponent,
    PcSheetComponent,
    PcSkeletonComponent,
    PcSpinnerComponent,
    PcStatTileComponent,
    PcStatusPillComponent,
    PcStepperComponent,
    PcSwitchComponent,
    PcTabPanelComponent,
    PcTabsComponent,
    PcTimerButtonComponent,
    PcToastRegionComponent,
    PcTokenChipComponent,
    PcToolbarComponent,
    PcTopicCardComponent,
    PcUploaderComponent,
    PcValidationSummaryComponent,
  ],
  templateUrl: './showcase.component.html',
  styleUrl: './showcase.component.scss',
})
export class ShowcaseComponent {
  protected readonly theme = inject(PcThemeService);

  protected readonly themeOptions = [
    { value: 'light', label: 'Light' },
    { value: 'dark', label: 'Dark' },
    { value: 'system', label: 'System' },
  ];

  protected readonly sections: readonly PcAnchorNavItem[] = [
    { targetId: 'foundations', label: 'Foundations', detail: 'Palette, type, tones' },
    { targetId: 'kitchen', label: 'Kitchen parts', detail: 'Pantry, recipe, list, plan' },
    { targetId: 'actions', label: 'Actions', detail: 'Buttons, chips, toggles' },
    { targetId: 'status', label: 'Status and loading', detail: 'Badges, notices, skeletons' },
    { targetId: 'content', label: 'Content', detail: 'Cards, facts, sheets' },
    { targetId: 'forms', label: 'Forms', detail: 'Fields, choices, upload' },
    { targetId: 'navigation', label: 'Navigation', detail: 'Tabs, steps, boards' },
    { targetId: 'overlays', label: 'Overlays', detail: 'Dialog, drawer, lightbox' },
  ];

  protected readonly colourTokens = [
    'bg',
    'surface',
    'surface-subtle',
    'surface-raised',
    'text',
    'text-muted',
    'border-control',
    'primary',
    'primary-soft',
    'orange',
    'orange-soft',
    'amber',
    'amber-soft',
    'basil',
    'basil-soft',
    'tomato',
    'tomato-soft',
    'danger',
  ];
  protected readonly tones = [
    { tone: 'basil', area: 'Pantry' },
    { tone: 'orange', area: 'Shopping list and grocery' },
    { tone: 'amber', area: 'Meal plan' },
    { tone: 'tomato', area: 'Cook mode' },
  ];
  protected readonly statuses: readonly PcPantryStatus[] = ['have', 'low', 'missing', 'always'];
  protected readonly icons = PC_ICON_NAMES;
  protected readonly illustrations = PC_ILLUSTRATION_NAMES;

  // The recipe page's own sample: Weeknight Chicken Tikka Masala, as Recipes and Household would send it.
  protected readonly servings = signal(4);
  protected readonly units = signal('us');
  protected readonly unitOptions = [
    { value: 'us', label: 'US' },
    { value: 'metric', label: 'Metric' },
  ];
  protected readonly lines: readonly SampleLine[] = [
    { id: 'ing-1', quantity: '1½ lb', text: 'boneless chicken thighs', status: 'have', where: 'In fridge' },
    { id: 'ing-2', quantity: '1 cup', text: 'plain whole-milk yogurt', status: 'have', where: 'In fridge' },
    { id: 'ing-3', quantity: '1 tbsp', text: 'ground cumin', status: 'low' },
    { id: 'ing-4', quantity: '1 tbsp', text: 'fresh ginger, grated', status: 'missing' },
    { id: 'ing-5', quantity: '¾ cup', text: 'heavy cream', status: 'missing' },
    { id: 'ing-6', quantity: '1 tsp', text: 'kosher salt', status: 'always' },
  ];
  protected readonly prepped = signal<ReadonlySet<string>>(new Set(['ing-1']));
  protected readonly timerState = signal<PcTimerState>('idle');
  protected readonly timerStates: readonly PcTimerState[] = ['idle', 'running', 'paused', 'done'];
  protected readonly myRating = signal(0);
  protected readonly saved = signal(false);
  protected readonly pantryOnly = signal(true);
  /** The filters panel's own ingredients, apart from the active-filter row above it. */
  protected readonly ingredients = signal<readonly SampleToken[]>([
    { label: 'chicken', kind: 'include' },
    { label: 'mushrooms', kind: 'exclude' },
  ]);
  protected readonly tokens = signal<readonly SampleToken[]>([
    { label: 'chicken', kind: 'include' },
    { label: 'mushrooms', kind: 'exclude' },
    { label: 'Gluten-free', kind: 'active' },
    { label: 'Under 45 min', kind: 'active' },
  ]);
  protected readonly timeFilter = signal('45');
  protected readonly timeFilters = [
    { value: '15', label: 'Under 15 min' },
    { value: '30', label: 'Under 30 min' },
    { value: '45', label: 'Under 45 min' },
    { value: 'any', label: 'Any' },
  ];
  protected readonly bought = signal<ReadonlySet<string>>(new Set(['limes']));

  // Forms.
  protected readonly keepAwake = signal(true);

  /** The noun a filter's figure is read with, so "1,204" is spoken as "1,204 recipes". */
  protected readonly recipeCount: readonly [string, string] = ['recipe', 'recipes'];
  protected readonly diet = signal<string[]>(['gluten-free']);

  /** A group that shows its own name: one of several in a form, each needing a visible label (RP.3.5). */
  protected readonly cuisine = signal<string[]>(['italian']);

  protected readonly cuisineOptions: readonly PcChoiceOption[] = [
    { value: 'italian', label: 'Italian' },
    { value: 'thai', label: 'Thai' },
    { value: 'mexican', label: 'Mexican' },
  ];
  protected readonly dietOptions: readonly PcChoiceOption[] = [
    { value: 'gluten-free', label: 'Gluten-free', hint: 'A label from the ingredients, not advice.' },
    { value: 'dairy-free', label: 'Dairy-free' },
    { value: 'vegetarian', label: 'Vegetarian' },
  ];
  protected readonly unitChoices: readonly PcComboboxOption[] = [
    { id: 'cup', label: 'cup', detail: 'volume' },
    { id: 'tbsp', label: 'tablespoon', detail: 'volume' },
    { id: 'tsp', label: 'teaspoon', detail: 'volume' },
    { id: 'g', label: 'gram', detail: 'mass' },
    { id: 'oz', label: 'ounce', detail: 'mass' },
  ];
  protected readonly unitText = signal('');
  protected readonly unitChoice = signal<PcComboboxOption | null>(null);
  protected readonly issues: readonly PcValidationIssue[] = [
    { path: 'title', message: 'Give the recipe a title.', severity: 'error' },
    { path: 'yield', message: 'Say how many it serves, so it can be scaled.', severity: 'warning' },
  ];
  protected readonly labelOf = (path: string): string => ({ title: 'Title', yield: 'Serves' })[path] ?? path;
  protected readonly uploads = signal<PcUploadItem[]>([
    { id: 'u1', name: 'tikka-in-the-pan.jpg', status: 'success' },
    { id: 'u2', name: 'plated.jpg', status: 'uploading', progress: 60 },
    { id: 'u3', name: 'menu-scan.pdf', status: 'error', errorMessage: 'Only pictures can be added here.' },
  ]);
  protected readonly households: readonly PcMenuSelectOption[] = [
    { value: 'home', label: 'Our kitchen' },
    { value: 'cabin', label: 'The cabin' },
  ];
  protected readonly household = signal('home');
  protected readonly overflowChoice = signal('');

  // Navigation.
  protected readonly tabs = [
    { id: 'ingredients', label: 'Ingredients' },
    { id: 'method', label: 'Method' },
    { id: 'notes', label: 'Notes', disabled: true },
  ];
  protected readonly tab = signal<string | undefined>('ingredients');
  protected readonly steps: readonly PcStep[] = [
    { id: 'recipe', label: 'Recipe', status: 'done' },
    { id: 'ingredients', label: 'Ingredients', status: 'current' },
    { id: 'method', label: 'Method', status: 'upcoming' },
    { id: 'photos', label: 'Photos', status: 'skipped' },
  ];
  protected readonly listState = signal<PcListShellState>('ready');
  protected readonly listStates: readonly PcListShellState[] = ['ready', 'loading', 'empty', 'error'];

  // Status and overlays.
  protected readonly toasts = signal<PcToast[]>([]);
  private toastCount = 0;
  protected readonly dialogOpen = signal(false);
  protected readonly drawerOpen = signal(false);
  protected readonly lightboxOpen = signal(false);
  protected readonly navigating = signal(false);
  protected readonly busy = signal(false);

  constructor() {
    inject(Title).setTitle('Design system · PantryCooks');
    // A reference for the people building PantryCooks, not content: never indexed (`.claude/rules/seo-ssr.md`).
    inject(Meta).updateTag({ name: 'robots', content: 'noindex, nofollow' });
  }

  protected setTheme(value: string): void {
    if (value === 'light' || value === 'dark' || value === 'system') this.theme.set(value);
  }

  protected jumpTo(item: PcAnchorNavItem): void {
    const target = globalThis.document?.getElementById(item.targetId);
    target?.scrollIntoView({ block: 'start' });
    target?.focus({ preventScroll: true });
  }

  protected togglePrepped(id: string, checked: boolean): void {
    this.prepped.update((set) => toggled(set, id, checked));
  }

  protected toggleBought(id: string, checked: boolean): void {
    this.bought.update((set) => toggled(set, id, checked));
  }

  protected onTimer(action: PcTimerAction): void {
    const next: Record<PcTimerAction, PcTimerState> = {
      start: 'running',
      pause: 'paused',
      resume: 'running',
      reset: 'idle',
    };
    this.timerState.set(next[action]);
  }

  protected removeToken(label: string): void {
    this.tokens.update((tokens) => tokens.filter((t) => t.label !== label));
  }

  protected toast(severity: PcToast['severity']): void {
    const messages: Record<PcToast['severity'], string> = {
      info: 'Shopping list shared with Sam.',
      success: 'Added 3 items to your list.',
      warning: 'Prices are estimates from your store.',
      error: "Couldn't reach your grocery partner. Your list is safe.",
    };
    this.toasts.update((t) => [...t, { id: `toast-${++this.toastCount}`, message: messages[severity], severity }]);
  }

  protected dismissToast(id: string): void {
    this.toasts.update((t) => t.filter((toast) => toast.id !== id));
  }

  protected flashLoadingBar(): void {
    this.navigating.set(true);
    setTimeout(() => this.navigating.set(false), 1500);
  }

  protected pressBusy(): void {
    this.busy.set(true);
    setTimeout(() => this.busy.set(false), 1500);
  }
}

function toggled(set: ReadonlySet<string>, id: string, on: boolean): ReadonlySet<string> {
  const next = new Set(set);
  if (on) next.add(id);
  else next.delete(id);
  return next;
}
