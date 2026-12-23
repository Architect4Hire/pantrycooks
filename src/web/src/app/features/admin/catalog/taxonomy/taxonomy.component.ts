import { DatePipe, DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcBadgeComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCardGridComponent,
  PcChipComponent,
  PcChipGroupComponent,
  PcComboboxComponent,
  PcComboboxOption,
  PcDrawerComponent,
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcFieldComponent,
  PcFormSectionComponent,
  PcListShellComponent,
  PcListShellState,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSearchFieldComponent,
  PcSelectFieldComponent,
  PcStatusPillComponent,
  PcToolbarComponent,
} from '@pantry-cooks/ui';
import { debounceTime, distinctUntilChanged, skip } from 'rxjs';

import { Outcome, Problem } from '../../../../models/account.models';
import {
  AdminTaxonomyTerm,
  TAXONOMY_FACETS,
  TAXONOMY_LIMITS,
  TAXONOMY_LOCALE,
  TaxonomyLanding,
  TaxonomyStateFilter,
  TaxonomyTermSummary,
} from '../../../../models/taxonomy.models';
import { TaxonomyApiService } from '../../../../services/taxonomy-api.service';
import { catalogRefusal, statusLabel, statusTone } from '../catalog-words';
import { facetWords, hubAddress } from './taxonomy-words';

const FILTERS: readonly { readonly value: TaxonomyStateFilter; readonly label: string }[] = [
  { value: 'active', label: 'Active' },
  { value: 'retired', label: 'Retired' },
  { value: 'merged', label: 'Merged' },
  { value: 'all', label: 'All' },
];

/** How many terms the merge drawer offers for what was typed: a list to choose from, not to read through. */
const TARGETS = 10;

/**
 * The taxonomy manager (AD-04, RP.4.5), a **library**: the cuisines, courses, occasions and the rest a recipe is
 * described by, a page at a time. Writing one, changing one and merging one each open a drawer, because none of them
 * is part of this page's own form (`.claude/rules/frontend.md`, "Page shapes").
 *
 * A term's key is its page's address and is chosen once: the form asks for it when a term is new and shows it, never
 * offers it, afterwards. A wrong one is put right by writing the right term and merging the wrong one into it.
 *
 * Who may be here, what may be done to a term and whether it has a page to write for are the server's answers
 * (`state`, `hasHub`); the page draws them and says a refusal in the server's own words.
 */
@Component({
  selector: 'pc-taxonomy',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe,
    RouterLink,
    PcBackLinkComponent,
    PcBadgeComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCardGridComponent,
    PcChipComponent,
    PcChipGroupComponent,
    PcComboboxComponent,
    PcDrawerComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcFieldComponent,
    PcFormSectionComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSearchFieldComponent,
    PcSelectFieldComponent,
    PcStatusPillComponent,
    PcToolbarComponent,
  ],
  templateUrl: './taxonomy.component.html',
  styleUrl: './taxonomy.component.scss',
})
export class TaxonomyComponent {
  private readonly api = inject(TaxonomyApiService);
  private readonly document = inject(DOCUMENT);

  protected readonly filters = FILTERS;
  protected readonly facets = TAXONOMY_FACETS;
  protected readonly limits = TAXONOMY_LIMITS;
  protected readonly facetWords = facetWords;
  protected readonly hubAddress = hubAddress;
  protected readonly stateLabel = statusLabel;
  protected readonly stateTone = statusTone;

  // ---- The library ---------------------------------------------------------------------------------------------

  protected readonly query = signal('');
  protected readonly facet = signal<string | null>(null);
  protected readonly state = signal<TaxonomyStateFilter>('active');
  protected readonly terms = signal<readonly TaxonomyTermSummary[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);
  protected readonly loadingMore = signal(false);
  protected readonly moreProblem = signal<Problem | null>(null);
  /** Said once a page has arrived: how many are shown, and whether there are more. */
  protected readonly summary = signal('');
  /** What the page just did, said once in its one place for it. */
  protected readonly notice = signal('');

  protected readonly filtered = computed(
    () => this.query().trim() !== '' || this.facet() !== null || this.state() !== 'active',
  );
  protected readonly errorMessage = computed(() => catalogRefusal(this.problem(), 'The terms could not be loaded.'));
  protected readonly moreMessage = computed(() =>
    catalogRefusal(this.moreProblem(), 'The next page could not be read.'),
  );

  // ---- The drawer: a new term, or the one that is open -----------------------------------------------------------

  protected readonly drawer = signal<'shut' | 'new' | 'term' | 'merge'>('shut');
  /** The term the drawer is about, once it has been read whole. */
  protected readonly open = signal<AdminTaxonomyTerm | null>(null);
  /** The term whose card was opened: which one, before it has been read. */
  protected readonly opening = signal<TaxonomyTermSummary | null>(null);
  protected readonly readProblem = signal<Problem | null>(null);

  protected readonly name = signal('');
  protected readonly newFacet = signal('');
  protected readonly key = signal('');
  protected readonly lede = signal('');
  protected readonly body = signal('');

  /** Which change is on its way, so its own button is the busy one and no other can be pressed meanwhile. */
  protected readonly working = signal<'save' | 'state' | 'merge' | null>(null);
  protected readonly writeProblem = signal<Problem | null>(null);

  protected readonly writeMessage = computed(() => catalogRefusal(this.writeProblem(), 'That could not be saved.'));
  protected readonly readMessage = computed(() => catalogRefusal(this.readProblem(), 'The term could not be loaded.'));
  protected readonly editable = computed(() => this.drawer() === 'new' || this.open()?.state !== 'merged');

  /** Whether the drawer's term has a page to write for: the server's answer, or the kind chosen for a new one. */
  protected readonly hasHub = computed(() =>
    this.drawer() === 'new' ? hubAddress(this.newFacet(), 'x') !== null : this.open()?.hasHub === true,
  );

  protected readonly drawerHeading = computed(() => {
    const name = this.opening()?.name ?? 'this term';
    return this.drawer() === 'new' ? 'New term' : this.drawer() === 'merge' ? `Merge ${name} into…` : name;
  });

  // ---- The merge -------------------------------------------------------------------------------------------------

  protected readonly targetQuery = signal('');
  protected readonly targets = signal<readonly TaxonomyTermSummary[]>([]);
  protected readonly target = signal<TaxonomyTermSummary | null>(null);
  protected readonly targetOptions = computed<readonly PcComboboxOption[]>(() => this.targets().map(asOption));
  protected readonly targetOption = computed<PcComboboxOption | null>(() => {
    const target = this.target();
    return target ? asOption(target) : null;
  });

  /**
   * What has been typed about a term and not yet sent, by term id, and what was typed about a new one. Kept so that
   * closing a drawer — by Escape, by the scrim or by Close — destroys nothing (`.claude/rules/frontend.md`: unsaved
   * edits survive a recoverable error), as the editorial desk's drawers keep theirs.
   */
  private readonly typed = new Map<string, Typed>();
  private newTerm: Typed | null = null;

  /** Newest request wins: an answer to a filter, a card or a word the editor has since changed is dropped. */
  private listGeneration = 0;
  private openGeneration = 0;

  constructor() {
    const destroyRef = inject(DestroyRef);
    toObservable(this.query)
      .pipe(skip(1), debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(destroyRef))
      .subscribe(() => void this.load());
    toObservable(this.targetQuery)
      .pipe(skip(1), debounceTime(250), distinctUntilChanged(), takeUntilDestroyed(destroyRef))
      .subscribe((words) => void this.findTargets(words));

    void this.load();
  }

  protected fieldError(path: string): string {
    return this.writeProblem()?.fieldErrors[path]?.[0] ?? '';
  }

  // ---- The library ---------------------------------------------------------------------------------------------

  protected filterByFacet(value: string): void {
    this.facet.set(value === '' ? null : value);
    void this.load();
  }

  protected filterByState(state: TaxonomyStateFilter): void {
    if (this.state() === state) return;
    this.state.set(state);
    void this.load();
  }

  protected clearFilters(): void {
    this.query.set('');
    this.facet.set(null);
    this.state.set('active');
    void this.load();
  }

  /** Reads the first page again. `quiet` keeps the cards on screen while it does, after a change made here. */
  protected async load(quiet = false): Promise<void> {
    const generation = ++this.listGeneration;
    if (!quiet || this.terms().length === 0) this.listState.set('loading');
    this.problem.set(null);
    this.moreProblem.set(null);

    const page = await this.api.list(this.facet(), this.state(), this.query(), null);
    if (generation !== this.listGeneration) return;

    if (!page.ok) {
      this.problem.set(page.problem);
      this.listState.set('error');
      return;
    }

    this.terms.set(page.value.items);
    this.nextCursor.set(page.value.nextCursor);
    this.listState.set(page.value.items.length === 0 ? 'empty' : 'ready');
    this.summarise();
  }

  protected async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor || this.loadingMore()) return;
    const generation = this.listGeneration;
    const firstNew = this.terms().length;

    this.loadingMore.set(true);
    this.moreProblem.set(null);
    const page = await this.api.list(this.facet(), this.state(), this.query(), cursor);
    this.loadingMore.set(false);
    if (generation !== this.listGeneration) return;

    if (!page.ok) {
      this.moreProblem.set(page.problem);
      return;
    }

    this.terms.update((terms) => [...terms, ...page.value.items]);
    this.nextCursor.set(page.value.nextCursor);
    this.summarise();

    // The first new card takes focus, so the editor carries on reading where the list grew.
    queueMicrotask(() => this.document.querySelectorAll<HTMLElement>('.term-open')[firstNew]?.focus());
  }

  private summarise(): void {
    const count = this.terms().length;
    const noun = count === 1 ? 'term' : 'terms';
    this.summary.set(this.nextCursor() ? `Showing the first ${count} ${noun}.` : `Showing ${count} ${noun}.`);
  }

  // ---- Opening and closing ---------------------------------------------------------------------------------------

  protected write(event: Event): void {
    this.holdFocus(event);
    this.start();
    this.fill(this.newTerm ?? { ...EMPTY, facet: this.facet() ?? '' });
    this.drawer.set('new');
  }

  protected async openTerm(term: TaxonomyTermSummary, event: Event): Promise<void> {
    this.holdFocus(event);
    this.start();
    this.opening.set(term);
    this.drawer.set('term');
    await this.read(term.id);
  }

  /** Reads the open term whole, and fills the form with what was typed about it before, or with what it says now. */
  protected async read(id: string): Promise<void> {
    const generation = ++this.openGeneration;
    this.readProblem.set(null);

    const term = await this.api.get(id);
    if (generation !== this.openGeneration) return;

    if (!term.ok) {
      this.readProblem.set(term.problem);
      return;
    }

    this.show(term.value);
    this.fill(this.typed.get(id) ?? typedFrom(term.value));
  }

  protected closeDrawer(): void {
    if (this.working()) return;

    const open = this.open();
    const typed = this.current();
    if (this.drawer() === 'new') {
      this.newTerm = same(typed, { ...EMPTY, facet: typed.facet }) ? null : typed;
    } else if (open && open.state !== 'merged') {
      if (same(typed, typedFrom(open))) this.typed.delete(open.id);
      else this.typed.set(open.id, typed);
    }

    this.shut();
  }

  private start(): void {
    this.notice.set('');
    this.writeProblem.set(null);
    this.readProblem.set(null);
    this.open.set(null);
    this.opening.set(null);
    this.openGeneration++;
  }

  private shut(): void {
    this.openGeneration++;
    this.drawer.set('shut');
    this.writeProblem.set(null);
  }

  /** A click does not focus a button in every browser; the drawer gives focus back to whatever held it. */
  private holdFocus(event: Event): void {
    (event.currentTarget as HTMLElement | null)?.focus();
  }

  // ---- Changes ---------------------------------------------------------------------------------------------------

  protected async create(): Promise<void> {
    const typed = this.current();
    const landing = this.hasHub() ? landingFrom(typed, []) : [];

    const created = await this.run('save', () =>
      this.api.create({
        facet: typed.facet,
        key: typed.key.trim(),
        names: [{ locale: TAXONOMY_LOCALE, name: typed.name }],
        ...(landing.length === 0 ? {} : { landing }),
      }),
    );
    if (!created) return;

    this.newTerm = null;
    this.shut();
    this.notice.set(`${nameOf(created)} is ready to use. Recipes can be given it from now on.`);
    void this.load(true);
  }

  protected async save(): Promise<void> {
    const open = this.open();
    if (!open) return;

    const typed = this.current();
    const was = typedFrom(open);
    const saved = await this.run('save', () =>
      this.api.save(open.id, {
        version: open.version,
        names: [
          { locale: TAXONOMY_LOCALE, name: typed.name },
          ...open.names.filter((name) => name.locale !== TAXONOMY_LOCALE),
        ],

        // Sent only when it was changed here: left out, the server keeps what it has, so a rename can never carry
        // away a page's words.
        ...(typed.lede === was.lede && typed.body === was.body ? {} : { landing: landingFrom(typed, open.landing) }),
      }),
    );
    if (!saved) return;

    this.typed.delete(saved.id);
    this.show(saved);
    this.fill(typedFrom(saved));
    this.shut();
    this.notice.set(`Saved ${nameOf(saved)}.`);
    void this.load(true);
  }

  protected async setState(to: 'active' | 'retired'): Promise<void> {
    const open = this.open();
    if (!open) return;

    const changed = await this.run('state', () =>
      to === 'retired' ? this.api.retire(open.id, open.version) : this.api.reinstate(open.id, open.version),
    );
    if (!changed) return;

    // What was typed and not saved stays typed: retiring a term is not a decision about its words.
    this.show(changed);
    this.keepTyping(changed);
    this.shut();
    this.notice.set(
      to === 'retired'
        ? `Retired ${nameOf(changed)}. Visitors no longer see it, and recipes that have it keep it.`
        : `${nameOf(changed)} is offered again.`,
    );
    void this.load(true);
  }

  protected openMerge(): void {
    const open = this.open();
    if (!open) return;
    this.keepTyping(open);
    this.writeProblem.set(null);
    this.target.set(null);
    this.targets.set([]);
    this.targetQuery.set('');
    this.drawer.set('merge');
    void this.findTargets('');
  }

  /** Back to the term itself, with what was typed about it. */
  protected leaveMerge(): void {
    if (this.working()) return;
    this.writeProblem.set(null);
    this.drawer.set('term');
  }

  protected chooseTarget(option: PcComboboxOption | null): void {
    this.target.set(this.targets().find((term) => term.id === option?.id) ?? null);
    this.writeProblem.set(null);
  }

  /** The offered terms of the same kind for what was typed, never itself. */
  private async findTargets(words: string): Promise<void> {
    const open = this.open();
    if (this.drawer() !== 'merge' || !open || words === this.target()?.name) return;

    // One more than is shown, because the term itself may be among them.
    const found = await this.api.list(open.facet, 'active', words, null, TARGETS + 1);
    if (this.drawer() !== 'merge' || this.targetQuery() !== words) return;
    if (!found.ok) {
      this.writeProblem.set(found.problem);
      return;
    }

    this.targets.set(found.value.items.filter((term) => term.id !== open.id).slice(0, TARGETS));
  }

  protected async merge(): Promise<void> {
    const open = this.open();
    const target = this.target();
    if (!open || !target) return;

    const left = await this.run('merge', () => this.api.merge(open.id, open.version, target.id, target.version));
    if (!left) {
      // Either term may be the one that changed: this one has been read again, and so must the choice be.
      if (this.writeProblem()?.retry === 'reread') {
        this.target.set(null);
        this.targets.set([]);
        this.targetQuery.set('');
      }
      return;
    }

    this.typed.delete(open.id);
    this.shut();
    this.notice.set(
      `Merged ${nameOf(open)} into ${nameOf(left)}. Its recipes follow within a minute or so${
        open.hasHub ? ', and its page’s address now leads to the other’s' : ''
      }.`,
    );
    void this.load(true);
  }

  /**
   * One change at a time, answered with what the server now holds, or null when it refused — said in the drawer, with
   * everything typed still there. A term somebody else changed first is read again, so the next try is from what it is.
   */
  private async run(
    what: 'save' | 'state' | 'merge',
    change: () => Promise<Outcome<AdminTaxonomyTerm>>,
  ): Promise<AdminTaxonomyTerm | null> {
    if (this.working()) return null;

    this.working.set(what);
    this.writeProblem.set(null);
    const outcome = await change();
    this.working.set(null);

    if (outcome.ok) return outcome.value;

    this.writeProblem.set(outcome.problem);
    const open = this.open();
    if (outcome.problem.retry === 'reread' && open && this.drawer() !== 'new') {
      const latest = await this.api.get(open.id);
      if (latest.ok && this.open()?.id === open.id) this.show(latest.value);
    }
    return null;
  }

  /** Puts a term as the server holds it now behind the drawer, and nothing of it into the form. */
  private show(term: AdminTaxonomyTerm): void {
    this.open.set(term);
  }

  private keepTyping(term: AdminTaxonomyTerm): void {
    const typed = this.current();
    if (same(typed, typedFrom(term))) this.typed.delete(term.id);
    else this.typed.set(term.id, typed);
  }

  private current(): Typed {
    return {
      facet: this.newFacet(),
      key: this.key(),
      name: this.name(),
      lede: this.lede(),
      body: this.body(),
    };
  }

  private fill(typed: Typed): void {
    this.newFacet.set(typed.facet);
    this.key.set(typed.key);
    this.name.set(typed.name);
    this.lede.set(typed.lede);
    this.body.set(typed.body);
  }
}

/** What has been typed about one term and not yet sent. */
interface Typed {
  readonly facet: string;
  readonly key: string;
  readonly name: string;
  readonly lede: string;
  readonly body: string;
}

const EMPTY: Typed = { facet: '', key: '', name: '', lede: '', body: '' };

function typedFrom(term: AdminTaxonomyTerm): Typed {
  const landing = term.landing.find((words) => words.locale === TAXONOMY_LOCALE);
  return {
    facet: term.facet,
    key: term.key,
    name: nameOf(term),
    lede: landing?.lede ?? '',
    body: landing?.body ?? '',
  };
}

const same = (one: Typed, other: Typed): boolean =>
  one.facet === other.facet &&
  one.key === other.key &&
  one.name === other.name &&
  one.lede === other.lede &&
  one.body === other.body;

/** The page's words as they are sent: none when both fields are blank, which clears them. Another locale's are kept. */
function landingFrom(typed: Typed, held: readonly TaxonomyLanding[]): readonly TaxonomyLanding[] {
  const others = held.filter((words) => words.locale !== TAXONOMY_LOCALE);
  return typed.lede.trim() === '' && typed.body.trim() === ''
    ? others
    : [{ locale: TAXONOMY_LOCALE, lede: typed.lede, body: typed.body }, ...others];
}

const nameOf = (term: AdminTaxonomyTerm): string =>
  term.names.find((name) => name.locale === TAXONOMY_LOCALE)?.name ?? term.key;

const asOption = (term: TaxonomyTermSummary): PcComboboxOption => ({
  id: term.id,
  label: term.name,
  detail: term.key,
});
