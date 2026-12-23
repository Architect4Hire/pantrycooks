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
  AdminTaxonomyTerm,
  TaxonomyReference,
  TaxonomyTermWordsInput,
  facetLabel,
} from '../../../../models/catalog.models';
import { TaxonomyApiService } from '../../../../services/taxonomy-api.service';
import { CatalogNotices } from '../catalog-notices';
import { catalogRefusal, termStateLabel, termStateTone } from '../catalog-words';

type LoadState = 'loading' | 'ready' | 'not-found' | 'error';

/**
 * One managed taxonomy term (AD-04, RP.4.5): a settings page — the head, one fixed place for what is true of the
 * whole page, and one card holding the form under one Save — then a topic card to merge it into the term it
 * duplicates (in a drawer, beside the record) and, last, one to retire or reinstate it.
 *
 * **A rename is the term's words, never its address.** The facet and the key are chosen when the term is created and
 * never change, because the key is what a recipe names the term by and what the address of the page that browses it
 * is built from; a key chosen wrongly is put right by creating the term that should have been there and merging this
 * one into it, which redirects the old address. There is no delete.
 *
 * The form writes the catalogue's default locale. Words in any other locale the catalogue serves are kept exactly as
 * they were read and sent back untouched, so a save here can never clear a language this page does not show.
 */
@Component({
  selector: 'pc-taxonomy-editor',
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
    PcFormSectionComponent,
    PcIconComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
      PcSkeletonComponent,
    PcStatusPillComponent,
    PcTopicCardComponent,
  ],
  templateUrl: './taxonomy-editor.component.html',
  styleUrl: './taxonomy-editor.component.scss',
})
export class TaxonomyEditorComponent {
  private readonly api = inject(TaxonomyApiService);
  private readonly router = inject(Router);
  private readonly notices = inject(CatalogNotices);
  private readonly document = inject(DOCUMENT);

  protected readonly facetLabel = facetLabel;
  protected readonly stateLabel = termStateLabel;
  protected readonly stateTone = termStateTone;

  /** Null while creating. */
  protected readonly termId = signal<string | null>(null);
  protected readonly state = signal<LoadState>('loading');
  protected readonly loadProblem = signal<Problem | null>(null);
  protected readonly reference = signal<TaxonomyReference | null>(null);
  protected readonly saved = signal<AdminTaxonomyTerm | null>(null);
  protected readonly pageNotice = signal('');

  protected readonly facet = signal('');
  protected readonly key = signal('');
  protected readonly name = signal('');
  protected readonly lede = signal('');
  protected readonly paragraphs = signal<readonly string[]>([]);

  protected readonly saving = signal(false);
  protected readonly savedJustNow = signal(false);
  protected readonly saveProblem = signal<Problem | null>(null);
  protected readonly stateChanging = signal(false);
  protected readonly stateProblem = signal<Problem | null>(null);

  protected readonly mergeOpen = signal(false);
  protected readonly mergeQuery = signal('');
  protected readonly mergeOptions = signal<readonly PcComboboxOption[]>([]);
  protected readonly mergeChoice = signal<PcComboboxOption | null>(null);
  protected readonly mergeTarget = signal<AdminTaxonomyTerm | null>(null);
  protected readonly merging = signal(false);
  protected readonly mergeProblem = signal<Problem | null>(null);

  protected readonly creating = computed(() => this.termId() === null);
  protected readonly editable = computed(() => this.saved()?.state !== 'merged');

  protected readonly heading = computed(() => {
    if (this.state() === 'not-found') return 'Term not found';
    if (this.creating()) return 'New term';
    return this.saved()?.words[0]?.name ?? 'Term';
  });

  protected readonly loadMessage = computed(() => catalogRefusal(this.loadProblem(), 'The term could not be loaded.'));
  protected readonly saveMessage = computed(() => catalogRefusal(this.saveProblem(), 'The term could not be saved.'));
  protected readonly stateMessage = computed(() =>
    catalogRefusal(this.stateProblem(), 'The change could not be made.'),
  );
  protected readonly mergeMessage = computed(() => catalogRefusal(this.mergeProblem(), 'The merge could not be made.'));

  /** What the form holds, as a value two readings can be compared by. */
  private readonly fields = computed(() =>
    JSON.stringify({
      facet: this.facet(),
      key: this.key().trim(),
      name: this.name().trim(),
      lede: this.lede().trim(),
      paragraphs: this.paragraphs().map((paragraph) => paragraph.trim()),
    }),
  );

  protected readonly unsaved = computed(() => {
    if (this.state() !== 'ready') return false;
    const saved = this.saved();
    return saved ? this.fields() !== this.fieldsOf(saved) : this.fields() !== this.emptyFields;
  });

  private readonly emptyFields = JSON.stringify({ facet: '', key: '', name: '', lede: '', paragraphs: [] });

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
      .subscribe((query) => void this.findTargets(query));
  }

  protected fieldError(path: string): string {
    return this.saveProblem()?.fieldErrors[path]?.[0] ?? '';
  }

  protected edited(): void {
    this.savedJustNow.set(false);
  }

  protected setParagraph(index: number, value: string): void {
    this.paragraphs.update((all) => all.map((paragraph, at) => (at === index ? value : paragraph)));
    this.edited();
  }

  protected addParagraph(): void {
    const index = this.paragraphs().length;
    this.paragraphs.update((all) => [...all, '']);
    this.edited();
    queueMicrotask(() => this.document.getElementById(`term-paragraph-${index}`)?.focus());
  }

  protected removeParagraph(index: number): void {
    this.paragraphs.update((all) => all.filter((_, at) => at !== index));
    this.edited();
    // The box that held focus is gone; "Add a paragraph" is the nearest sensible place.
    queueMicrotask(() => this.document.getElementById('term-add-paragraph')?.focus());
  }

  protected async open(id: string | null): Promise<void> {
    this.termId.set(id);
    this.state.set('loading');
    this.loadProblem.set(null);
    this.saveProblem.set(null);
    this.stateProblem.set(null);
    this.savedJustNow.set(false);
    this.mergeOpen.set(false);
    this.pageNotice.set(this.notices.take());

    const [reference, term] = await Promise.all([
      this.reference() ? Promise.resolve(null) : this.api.getReference(),
      id ? this.api.getTerm(id) : Promise.resolve(null),
    ]);
    if (this.termId() !== id) return;

    if (reference) {
      if (!reference.ok) {
        this.loadProblem.set(reference.problem);
        this.state.set('error');
        return;
      }

      this.reference.set(reference.value);
    }

    if (!term) {
      this.saved.set(null);
      this.facet.set(this.reference()?.facets[0] ?? '');
      this.key.set('');
      this.name.set('');
      this.lede.set('');
      this.paragraphs.set([]);
      this.state.set('ready');
      return;
    }

    if (!term.ok) {
      this.loadProblem.set(term.problem);
      this.state.set(term.problem.status === 404 ? 'not-found' : 'error');
      return;
    }

    this.fill(term.value);
    this.state.set('ready');
  }

  protected async save(): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    this.saveProblem.set(null);

    const words: TaxonomyTermWordsInput[] = [this.wordsNow(), ...this.otherLocales()];
    const saved = this.saved();
    const answer = saved
      ? await this.api.saveTerm(saved.id, { version: saved.version, words })
      : await this.api.createTerm({ facet: this.facet(), key: this.key().trim(), words });

    this.saving.set(false);
    if (!answer.ok) {
      this.saveProblem.set(answer.problem);
      return;
    }

    this.fill(answer.value);
    this.savedJustNow.set(true);

    if (!saved) {
      this.notices.leave(`Created ${answer.value.words[0]?.name ?? answer.value.key}.`);
      void this.router.navigate(['/admin/catalog/taxonomy', answer.value.id], { replaceUrl: true });
    }
  }

  protected async setState(retire: boolean): Promise<void> {
    const term = this.saved();
    if (!term || this.stateChanging()) return;

    this.stateChanging.set(true);
    this.stateProblem.set(null);
    const answer = retire
      ? await this.api.retireTerm(term.id, term.version)
      : await this.api.reinstateTerm(term.id, term.version);
    this.stateChanging.set(false);

    if (!answer.ok) {
      this.stateProblem.set(answer.problem);
      return;
    }

    this.fill(answer.value);
  }

  protected openMerge(): void {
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

  protected chooseTarget(option: PcComboboxOption | null): void {
    this.mergeChoice.set(option);
    this.mergeTarget.set(null);
    this.mergeProblem.set(null);
    if (option) void this.readTarget(option);
  }

  protected async merge(): Promise<void> {
    const term = this.saved();
    const target = this.mergeTarget();
    if (!term || !target || this.merging()) return;

    this.merging.set(true);
    this.mergeProblem.set(null);
    const answer = await this.api.mergeTerm(term.id, term.version, target.id, target.version);
    this.merging.set(false);

    if (!answer.ok) {
      this.mergeProblem.set(answer.problem);
      return;
    }

    // The survivor answers for it now: its page is where the editor goes on working.
    this.mergeOpen.set(false);
    this.notices.leave(
      `Merged ${term.words[0]?.name ?? term.key} into ${target.words[0]?.name ?? target.key}. ` +
        'Every recipe that carried it carries this one, and its old address redirects here.',
    );
    void this.router.navigate(['/admin/catalog/taxonomy', target.id]);
  }

  /** What the merge drawer offers for what was typed: active terms of this term's own facet, never itself. */
  private async findTargets(words: string): Promise<void> {
    const term = this.saved();
    if (!this.mergeOpen() || !term || words.trim() === '' || words === this.mergeChoice()?.label) {
      if (words.trim() === '') this.mergeOptions.set([]);
      return;
    }

    const page = await this.api.listTerms(term.facet, 'active', words, null);
    if (this.mergeQuery() !== words) return;

    if (!page.ok) {
      this.mergeProblem.set(page.problem);
      return;
    }

    this.mergeOptions.set(
      page.value.items
        .filter((candidate) => candidate.id !== term.id)
        .map((candidate) => ({ id: candidate.id, label: candidate.name, detail: candidate.key })),
    );
  }

  private async readTarget(option: PcComboboxOption): Promise<void> {
    const target = await this.api.getTerm(option.id);
    if (this.mergeChoice()?.id !== option.id) return;

    if (!target.ok) {
      this.mergeProblem.set(target.problem);
      return;
    }

    this.mergeTarget.set(target.value);
  }

  private fill(term: AdminTaxonomyTerm): void {
    this.saved.set(term);
    this.termId.set(term.id);
    this.facet.set(term.facet);
    this.key.set(term.key);

    const words = this.defaultWords(term);
    this.name.set(words?.name ?? '');
    this.lede.set(words?.lede ?? '');
    this.paragraphs.set(words?.paragraphs ?? []);
  }

  private defaultWords(term: AdminTaxonomyTerm): TaxonomyTermWordsInput | undefined {
    const locale = this.reference()?.defaultLocale;
    return term.words.find((words) => words.locale === locale) ?? term.words[0];
  }

  private wordsNow(): TaxonomyTermWordsInput {
    return {
      locale:
        this.defaultWords(this.saved() ?? ({ words: [] } as unknown as AdminTaxonomyTerm))?.locale ??
        this.reference()?.defaultLocale ??
        '',
      name: this.name().trim(),
      lede: this.lede().trim() === '' ? null : this.lede().trim(),
      paragraphs: this.paragraphs().map((paragraph) => paragraph.trim()),
    };
  }

  /** Every other locale's words exactly as they were read: a save here never clears a language this page does not show. */
  private otherLocales(): TaxonomyTermWordsInput[] {
    const own = this.wordsNow().locale;
    return (this.saved()?.words ?? [])
      .filter((words) => words.locale !== own)
      .map((words) => ({
        locale: words.locale,
        name: words.name,
        lede: words.lede,
        paragraphs: [...words.paragraphs],
      }));
  }

  private fieldsOf(term: AdminTaxonomyTerm): string {
    const words = this.defaultWords(term);
    return JSON.stringify({
      facet: term.facet,
      key: term.key,
      name: words?.name ?? '',
      lede: words?.lede ?? '',
      paragraphs: [...(words?.paragraphs ?? [])],
    });
  }
}
