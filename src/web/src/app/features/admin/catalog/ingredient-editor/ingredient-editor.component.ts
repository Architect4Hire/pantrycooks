import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcComboboxComponent,
  PcComboboxOption,
  PcDrawerComponent,
  PcFactComponent,
  PcFactsComponent,
  PcFieldComponent,
  PcFieldRowComponent,
  PcFormSectionComponent,
  PcIconComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSkeletonComponent,
  PcStatusPillComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';
import { debounceTime, distinctUntilChanged } from 'rxjs';

import { Problem } from '../../../../models/account.models';
import {
  AdminIngredient,
  AllergenSource,
  AllergenStatus,
  ANSWERABLE_DIETS,
  DietStatus,
  CatalogCodes,
  CatalogReference,
  IngredientFields,
  LocalizedTerm,
  MeasureAnswer,
} from '../../../../models/catalog.models';
import { CatalogApiService } from '../../../../services/catalog-api.service';
import { CatalogNotices } from '../catalog-notices';
import {
  ALLERGEN_SOURCE_WORDS,
  ALLERGEN_STATUS_WORDS,
  catalogRefusal,
  DIET_STATUS_WORDS,
  statusLabel,
  statusTone,
} from '../catalog-words';

type LoadState = 'loading' | 'ready' | 'not-found' | 'error';
type AllergenAnswer = AllergenStatus | 'not-confirmed';
type DietChoice = DietStatus | 'not-confirmed';

/** A word and its plural, as typed. */
interface TermDraft {
  readonly singular: string;
  readonly plural: string;
}

/** One allergen's answer, as chosen. "Not confirmed" sends nothing: it is what no answer is. */
interface AllergenDraft {
  readonly status: AllergenAnswer;
  readonly source: AllergenSource | '';
  readonly citation: string;
}

/** One diet's answer, as chosen (RP.1.9). Its source is always an editor's review, so only the citation is typed. */
interface DietDraft {
  readonly status: DietChoice;
  readonly citation: string;
}

const FDC = 'usda-fdc';
const NO_ANSWER: AllergenDraft = { status: 'not-confirmed', source: '', citation: '' };
const NO_DIET_ANSWER: DietDraft = { status: 'not-confirmed', citation: '' };

/**
 * One canonical ingredient (RP.0.9, AD-03): a settings page — the head, one fixed place for what is true of the whole
 * page, and one card holding the form under one Save — then a topic card to merge it into the ingredient it
 * duplicates (in a drawer, beside the record) and, last, one to retire or reinstate it. There is no delete: an
 * ingredient other records point at is never removed.
 *
 * The rules are the server's: the page sends what was typed and shows the server's word on each field it refuses. An
 * allergen left at "Not confirmed" is sent as no answer, which is never "free of". A density is entered as so many
 * grams for an amount of a unit; grams per millilitre is the server's figure, shown after a save.
 */
@Component({
  selector: 'pc-ingredient-editor',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardComponent,
    PcComboboxComponent,
    PcDrawerComponent,
    PcFactComponent,
    PcFactsComponent,
    PcFieldComponent,
    PcFieldRowComponent,
    PcFormSectionComponent,
    PcIconComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSkeletonComponent,
    PcStatusPillComponent,
    PcTopicCardComponent,
  ],
  templateUrl: './ingredient-editor.component.html',
  styleUrl: './ingredient-editor.component.scss',
})
export class IngredientEditorComponent {
  private readonly api = inject(CatalogApiService);
  private readonly router = inject(Router);
  private readonly notices = inject(CatalogNotices);
  private readonly document = inject(DOCUMENT);

  protected readonly statusLabel = statusLabel;
  protected readonly statusTone = statusTone;
  protected readonly allergenStatusWords = ALLERGEN_STATUS_WORDS;
  protected readonly allergenSourceWords = ALLERGEN_SOURCE_WORDS;
  protected readonly allergenAnswers: readonly AllergenAnswer[] = ['not-confirmed', 'contains', 'does-not-contain'];
  protected readonly allergenSources: readonly AllergenSource[] = ['regulatory-list', 'editor-review'];
  protected readonly dietStatusWords = DIET_STATUS_WORDS;
  protected readonly dietChoices: readonly DietChoice[] = ['not-confirmed', 'suitable', 'not-suitable'];

  /** Null while creating. */
  protected readonly ingredientId = signal<string | null>(null);
  protected readonly state = signal<LoadState>('loading');
  protected readonly loadProblem = signal<Problem | null>(null);
  protected readonly reference = signal<CatalogReference | null>(null);
  protected readonly saved = signal<AdminIngredient | null>(null);

  protected readonly key = signal('');
  protected readonly name = signal<TermDraft>({ singular: '', plural: '' });
  protected readonly synonyms = signal<readonly TermDraft[]>([]);
  protected readonly aisle = signal('');
  protected readonly densityGrams = signal('');
  protected readonly densityAmount = signal('');
  protected readonly densityUnit = signal('cup');
  protected readonly densityCitation = signal('');
  /** How a recipe measures it (RP.2.2): '' for no answer. */
  protected readonly measure = signal('');
  protected readonly measures: readonly { readonly value: string; readonly label: string }[] = [
    { value: '', label: 'No answer' },
    { value: 'weighed', label: 'Weighed: grams in metric, cups in US units' },
    { value: 'by-volume', label: 'By volume: millilitres in metric, cups in US units' },
    { value: 'poured', label: 'Poured, a liquid: millilitres in metric, cups in US units' },
  ];
  protected readonly allergens = signal<Readonly<Record<string, AllergenDraft>>>({});
  protected readonly diets = signal<Readonly<Record<string, DietDraft>>>({});

  /** The diets an ingredient is answered for, with the catalogue's words for them. */
  protected readonly answerableDiets = computed(() =>
    (this.reference()?.diets ?? []).filter((diet) => ANSWERABLE_DIETS.includes(diet.key)),
  );
  protected readonly fdcId = signal('');

  protected readonly saving = signal(false);
  protected readonly saveProblem = signal<Problem | null>(null);
  protected readonly savedJustNow = signal(false);
  /** What is true of the whole page: what the last page did, someone else saved meanwhile, a refusal to load. */
  protected readonly pageNotice = signal('');

  protected readonly changingState = signal(false);
  protected readonly stateProblem = signal<Problem | null>(null);

  protected readonly mergeOpen = signal(false);
  protected readonly mergeQuery = signal('');
  protected readonly mergeOptions = signal<readonly PcComboboxOption[]>([]);
  protected readonly mergeChoice = signal<PcComboboxOption | null>(null);
  protected readonly mergeTarget = signal<AdminIngredient | null>(null);
  protected readonly merging = signal(false);
  protected readonly mergeProblem = signal<Problem | null>(null);

  protected readonly creating = computed(() => this.ingredientId() === null);
  protected readonly locale = computed(() => this.reference()?.locale ?? 'en-US');
  protected readonly volumeUnits = computed(
    () => this.reference()?.units.filter((unit) => unit.dimension === 'volume') ?? [],
  );
  protected readonly heading = computed(() => {
    if (this.state() === 'not-found') return 'Ingredient not found';
    if (this.creating()) return 'New ingredient';
    return this.nameOf(this.saved()) ?? 'Ingredient';
  });

  /** The allergens in the order the sent list holds them, so a refusal on `allergens[2]` finds its allergen. */
  private sentAllergens: readonly string[] = [];

  /** The diets in the order the sent list holds them, likewise. */
  private sentDiets: readonly string[] = [];

  protected readonly unsaved = computed(() => {
    if (this.state() !== 'ready') return false;
    const saved = this.saved();
    const now = JSON.stringify(this.fields());
    if (!saved) return this.key().trim() !== '' || now !== this.emptyFields;
    return now !== JSON.stringify(this.fieldsOf(saved));
  });

  private emptyFields = '';

  constructor() {
    const destroyRef = inject(DestroyRef);

    const warn = (event: BeforeUnloadEvent) => {
      if (this.unsaved()) event.preventDefault();
    };
    const window = this.document.defaultView;
    window?.addEventListener('beforeunload', warn);
    destroyRef.onDestroy(() => window?.removeEventListener('beforeunload', warn));

    // One component answers `new` and every id: a merge moves to the survivor's page without a new component.
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed(destroyRef))
      .subscribe((params) => void this.open(params.get('id')));

    toObservable(this.mergeQuery)
      .pipe(debounceTime(250), distinctUntilChanged(), takeUntilDestroyed(destroyRef))
      .subscribe((query) => void this.suggestTargets(query));
  }

  protected fieldError(path: string): string {
    return this.saveProblem()?.fieldErrors[path]?.[0] ?? '';
  }

  /** The server's word on one allergen's field, found by where that allergen sat in the list sent. */
  protected allergenError(allergen: string, field: 'allergen' | 'status' | 'source' | 'citation'): string {
    const index = this.sentAllergens.indexOf(allergen);
    return index < 0 ? '' : this.fieldError(`allergens[${index}].${field}`);
  }

  /** The server's word on one diet's field, found by where that diet sat in the list sent. */
  protected dietError(diet: string, field: 'diet' | 'status' | 'citation'): string {
    const index = this.sentDiets.indexOf(diet);
    return index < 0 ? '' : this.fieldError(`diets[${index}].${field}`);
  }

  protected dietOf(key: string): DietDraft {
    return this.diets()[key] ?? NO_DIET_ANSWER;
  }

  protected setDiet(key: string, change: Partial<DietDraft>): void {
    this.diets.update((all) => ({ ...all, [key]: { ...(all[key] ?? NO_DIET_ANSWER), ...change } }));
    this.edited();
  }

  protected allergenOf(key: string): AllergenDraft {
    return this.allergens()[key] ?? NO_ANSWER;
  }

  protected setAllergen(key: string, change: Partial<AllergenDraft>): void {
    this.allergens.update((all) => ({ ...all, [key]: { ...(all[key] ?? NO_ANSWER), ...change } }));
    this.edited();
  }

  protected setName(change: Partial<TermDraft>): void {
    this.name.update((name) => ({ ...name, ...change }));
    this.edited();
  }

  protected setSynonym(index: number, change: Partial<TermDraft>): void {
    this.synonyms.update((list) => list.map((synonym, at) => (at === index ? { ...synonym, ...change } : synonym)));
    this.edited();
  }

  protected addSynonym(): void {
    const index = this.synonyms().length;
    this.synonyms.update((list) => [...list, { singular: '', plural: '' }]);
    this.edited();
    queueMicrotask(() => this.document.getElementById(`ingredient-synonym-${index}`)?.focus());
  }

  protected removeSynonym(index: number): void {
    this.synonyms.update((list) => list.filter((_, at) => at !== index));
    this.edited();
    // The row that held focus is gone; "Add synonym" is the nearest sensible place.
    queueMicrotask(() => this.document.getElementById('ingredient-add-synonym')?.focus());
  }

  protected edited(): void {
    this.savedJustNow.set(false);
  }

  protected async open(id: string | null): Promise<void> {
    this.ingredientId.set(id);
    this.state.set('loading');
    this.loadProblem.set(null);
    this.saveProblem.set(null);
    this.stateProblem.set(null);
    this.savedJustNow.set(false);
    this.mergeOpen.set(false);
    this.pageNotice.set(this.notices.take());

    const [reference, ingredient] = await Promise.all([
      this.reference() ? Promise.resolve(null) : this.api.getReference(),
      id ? this.api.getIngredient(id) : Promise.resolve(null),
    ]);
    if (this.ingredientId() !== id) return;

    if (reference && !reference.ok) {
      this.fail(reference.problem);
      return;
    }
    if (reference?.ok) this.reference.set(reference.value);

    if (ingredient && !ingredient.ok) {
      if (ingredient.problem.code === CatalogCodes.notFound || ingredient.problem.status === 404) {
        this.state.set('not-found');
      } else {
        this.fail(ingredient.problem);
      }
      return;
    }

    this.saved.set(ingredient?.ok ? ingredient.value : null);
    this.adopt(ingredient?.ok ? ingredient.value : null);
    if (!id) this.emptyFields = JSON.stringify(this.fields());
    this.state.set('ready');
  }

  protected async save(): Promise<void> {
    if (this.saving() || this.state() !== 'ready') return;
    const saved = this.saved();

    this.saving.set(true);
    this.saveProblem.set(null);
    this.savedJustNow.set(false);

    const fields = this.fields();
    this.sentAllergens = fields.allergens.map((flag) => flag.allergen);
    this.sentDiets = fields.diets.map((answer) => answer.diet);
    const outcome = saved
      ? await this.api.saveIngredient(saved.id, { version: saved.version, ...fields })
      : await this.api.createIngredient({ key: this.key().trim(), ...fields });
    this.saving.set(false);

    if (outcome.ok) {
      if (!saved) {
        this.notices.leave(`Created ${this.nameOf(outcome.value) ?? outcome.value.key}.`);
        this.emptyFields = JSON.stringify(this.fields());
        this.key.set('');
        void this.router.navigate(['/admin/catalog/ingredients', outcome.value.id], { replaceUrl: true });
        return;
      }
      this.saved.set(outcome.value);
      this.adopt(outcome.value);
      this.pageNotice.set('');
      this.savedJustNow.set(true);
      return;
    }

    if (outcome.problem.code === CatalogCodes.stale) {
      await this.takeLatestVersion();
      return;
    }

    this.saveProblem.set(outcome.problem);
    queueMicrotask(() => this.revealFirstRefusedField());
  }

  protected async setStatus(status: 'retired' | 'active'): Promise<void> {
    const saved = this.saved();
    if (!saved || this.changingState()) return;
    this.changingState.set(true);
    this.stateProblem.set(null);

    const outcome =
      status === 'retired'
        ? await this.api.retireIngredient(saved.id, saved.version)
        : await this.api.reinstateIngredient(saved.id, saved.version);
    this.changingState.set(false);

    if (!outcome.ok) {
      if (outcome.problem.code === CatalogCodes.stale) {
        await this.takeLatestVersion();
        return;
      }
      this.stateProblem.set(outcome.problem);
      return;
    }

    // Only the state and the version moved; what the editor has typed stays on the form.
    this.saved.set(outcome.value);
    this.pageNotice.set(
      status === 'retired'
        ? `Retired. Lookups no longer offer ${this.nameOf(outcome.value)}; its words stay reserved, and it can be reinstated.`
        : `Reinstated. Lookups offer ${this.nameOf(outcome.value)} again.`,
    );
  }

  protected openMerge(event: Event): void {
    // A click does not focus a button in every browser; the drawer gives focus back to whatever held it.
    (event.currentTarget as HTMLElement | null)?.focus();
    this.mergeQuery.set('');
    this.mergeOptions.set([]);
    this.mergeChoice.set(null);
    this.mergeTarget.set(null);
    this.mergeProblem.set(null);
    this.mergeOpen.set(true);
  }

  protected closeMerge(): void {
    if (!this.merging()) this.mergeOpen.set(false);
  }

  /** What the merge drawer offers for what was typed: active ingredients from the server's suggestions, never itself. */
  private async suggestTargets(query: string): Promise<void> {
    const words = query.trim();
    if (!this.mergeOpen() || words === '' || words === this.mergeChoice()?.label) {
      if (words === '') this.mergeOptions.set([]);
      return;
    }

    const suggestions = await this.api.suggest(words);
    if (this.mergeQuery().trim() !== words) return;
    if (!suggestions.ok) {
      this.mergeProblem.set(suggestions.problem);
      return;
    }

    const self = this.saved()?.id;
    this.mergeOptions.set(
      suggestions.value.items
        .filter((item) => item.id !== self)
        .map((item) => ({
          id: item.id,
          label: item.name,
          detail: item.matchedBy === 'name' ? item.key : `${item.key} · “${item.matchedText}”`,
        })),
    );
  }

  protected async chooseTarget(option: PcComboboxOption | null): Promise<void> {
    this.mergeChoice.set(option);
    this.mergeTarget.set(null);
    this.mergeProblem.set(null);
    if (!option) return;

    const target = await this.api.getIngredient(option.id);
    if (this.mergeChoice()?.id !== option.id) return;
    if (!target.ok) {
      this.mergeProblem.set(target.problem);
      return;
    }
    this.mergeTarget.set(target.value);
  }

  protected async merge(): Promise<void> {
    const source = this.saved();
    const target = this.mergeTarget();
    if (!source || !target || this.merging()) return;

    this.merging.set(true);
    this.mergeProblem.set(null);
    const outcome = await this.api.mergeIngredient(source.id, source.version, target.id, target.version);
    this.merging.set(false);

    if (!outcome.ok) {
      this.mergeProblem.set(outcome.problem);
      return;
    }

    this.mergeOpen.set(false);
    this.notices.leave(
      `Merged ${this.nameOf(source)} into ${this.nameOf(outcome.value)}. Its words are synonyms here now, and its key answers as this ingredient.`,
    );
    void this.router.navigate(['/admin/catalog/ingredients', outcome.value.id]);
  }

  protected mergeRefusal(): string {
    return catalogRefusal(this.mergeProblem(), 'The ingredients could not be merged.');
  }

  protected loadRefusal(): string {
    return catalogRefusal(this.loadProblem(), 'The ingredient could not be loaded.');
  }

  protected stateRefusal(): string {
    return catalogRefusal(this.stateProblem(), 'The ingredient could not be changed.');
  }

  protected saveRefusal(): string {
    return catalogRefusal(this.saveProblem(), 'The ingredient could not be saved.');
  }

  protected nameOf(ingredient: AdminIngredient | null): string | null {
    if (!ingredient) return null;
    return (
      ingredient.names.find((name) => name.locale === this.locale())?.singular ??
      ingredient.names[0]?.singular ??
      ingredient.key
    );
  }

  /** The whole ingredient as the server takes it: the default locale's words as typed, other locales kept as they were. */
  private fields(): IngredientFields {
    const locale = this.locale();
    const saved = this.saved();
    const elsewhere = (terms: readonly LocalizedTerm[] | undefined) =>
      (terms ?? []).filter((term) => term.locale !== locale);
    const word = (value: string) => value.trim();
    const plural = (value: string) => (value.trim() === '' ? null : value.trim());

    const density = [this.densityGrams(), this.densityAmount(), this.densityCitation()].every(
      (value) => value.trim() === '',
    )
      ? null
      : {
          // Sent as typed; the server says whether each is a number in range.
          grams: Number(this.densityGrams()),
          amount: Number(this.densityAmount()),
          unit: this.densityUnit(),
          citation: this.densityCitation().trim(),
        };

    const allergens = (this.reference()?.allergens ?? [])
      .map((allergen) => ({ key: allergen.key, answer: this.allergenOf(allergen.key) }))
      .filter(({ answer }) => answer.status !== 'not-confirmed')
      .map(({ key, answer }) => ({
        allergen: key,
        status: answer.status as AllergenStatus,
        source: answer.source as AllergenSource,
        citation: answer.citation.trim(),
      }));

    const diets = ANSWERABLE_DIETS.map((key) => ({ key, answer: this.dietOf(key) }))
      .filter(({ answer }) => answer.status !== 'not-confirmed')
      .map(({ key, answer }) => ({
        diet: key,
        status: answer.status as DietStatus,
        source: 'editor-review' as const,
        citation: answer.citation.trim(),
      }));

    return {
      names: [
        { locale, singular: word(this.name().singular), plural: plural(this.name().plural) },
        ...elsewhere(saved?.names),
      ],
      synonyms: [
        ...this.synonyms().map((synonym) => ({
          locale,
          singular: word(synonym.singular),
          plural: plural(synonym.plural),
        })),
        ...elsewhere(saved?.synonyms),
      ],
      aisle: this.aisle() || null,
      density,
      allergens,
      diets,
      measure: (this.measure() || 'unanswered') as MeasureAnswer | 'unanswered',
      nutrition: [
        ...(this.fdcId().trim() ? [{ source: FDC, externalId: this.fdcId().trim() }] : []),
        ...(saved?.nutrition.filter((link) => link.source !== FDC) ?? []),
      ],
    };
  }

  /** What `fields()` would send for the ingredient as stored, so "Unsaved changes" compares like with like. */
  private fieldsOf(ingredient: AdminIngredient): IngredientFields {
    const locale = this.locale();
    const mine = (terms: readonly LocalizedTerm[]) => terms.filter((term) => term.locale === locale);
    const others = (terms: readonly LocalizedTerm[]) => terms.filter((term) => term.locale !== locale);
    const name = mine(ingredient.names)[0];
    return {
      names: [{ locale, singular: name?.singular ?? '', plural: name?.plural ?? null }, ...others(ingredient.names)],
      synonyms: [...mine(ingredient.synonyms), ...others(ingredient.synonyms)],
      aisle: ingredient.aisle,
      density: ingredient.density
        ? {
            grams: ingredient.density.grams,
            amount: ingredient.density.amount,
            unit: ingredient.density.unit,
            citation: ingredient.density.citation,
          }
        : null,
      allergens: (this.reference()?.allergens ?? [])
        .map((allergen) => ingredient.allergens.find((flag) => flag.allergen === allergen.key))
        .filter((flag) => flag !== undefined),
      diets: ANSWERABLE_DIETS.map((key) => ingredient.diets.find((answer) => answer.diet === key)).filter(
        (answer) => answer !== undefined,
      ),
      measure: ingredient.measure ?? 'unanswered',
      nutrition: [
        ...ingredient.nutrition.filter((link) => link.source === FDC),
        ...ingredient.nutrition.filter((link) => link.source !== FDC),
      ],
    };
  }

  /** Puts a stored ingredient — or nothing, for a new one — on the form. */
  private adopt(ingredient: AdminIngredient | null): void {
    const locale = this.locale();
    const name = ingredient?.names.find((term) => term.locale === locale);
    this.name.set({ singular: name?.singular ?? '', plural: name?.plural ?? '' });
    this.synonyms.set(
      (ingredient?.synonyms ?? [])
        .filter((term) => term.locale === locale)
        .map((term) => ({ singular: term.singular, plural: term.plural ?? '' })),
    );
    this.aisle.set(ingredient?.aisle ?? '');
    this.densityGrams.set(ingredient?.density ? String(ingredient.density.grams) : '');
    this.densityAmount.set(ingredient?.density ? String(ingredient.density.amount) : '');
    this.densityUnit.set(ingredient?.density?.unit ?? 'cup');
    this.densityCitation.set(ingredient?.density?.citation ?? '');
    this.measure.set(ingredient?.measure ?? '');
    this.allergens.set(
      Object.fromEntries(
        (ingredient?.allergens ?? []).map((flag) => [
          flag.allergen,
          { status: flag.status, source: flag.source, citation: flag.citation },
        ]),
      ),
    );
    this.diets.set(
      Object.fromEntries(
        (ingredient?.diets ?? []).map((answer) => [answer.diet, { status: answer.status, citation: answer.citation }]),
      ),
    );
    this.fdcId.set(ingredient?.nutrition.find((link) => link.source === FDC)?.externalId ?? '');
  }

  /**
   * Someone saved since this page loaded. The latest version becomes the one a save is made from, and the editor's
   * own changes stay on the form to look over and save again.
   */
  private async takeLatestVersion(): Promise<void> {
    const id = this.saved()?.id;
    if (!id) return;
    const latest = await this.api.getIngredient(id);
    if (!latest.ok) {
      this.saveProblem.set(latest.problem);
      return;
    }
    this.saved.set(latest.value);
    this.pageNotice.set(
      'Someone else changed this ingredient while you were editing. Your changes are still here: look them over, then save again to keep them.',
    );
  }

  private fail(problem: Problem): void {
    this.loadProblem.set(problem);
    this.state.set('error');
  }

  /** The first field the server refused takes focus, so the editor lands where the problem is. */
  private revealFirstRefusedField(): void {
    const field = this.document.querySelector<HTMLElement>('form.ingredient-form [aria-invalid="true"]');
    field?.focus();
  }
}
