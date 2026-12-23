import { DOCUMENT } from '@angular/common';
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
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcListShellComponent,
  PcListShellState,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSearchFieldComponent,
  PcStatusPillComponent,
  PcToolbarComponent,
} from '@pantry-cooks/ui';
import { debounceTime, distinctUntilChanged, skip } from 'rxjs';

import { Problem } from '../../../../models/account.models';
import {
  TaxonomyReference,
  TaxonomyTermStateFilter,
  TaxonomyTermSummary,
  facetLabel,
} from '../../../../models/catalog.models';
import { TaxonomyApiService } from '../../../../services/taxonomy-api.service';
import { CatalogNotices } from '../catalog-notices';
import { catalogRefusal, termStateLabel, termStateTone } from '../catalog-words';

const FILTERS: readonly { readonly value: TaxonomyTermStateFilter; readonly label: string }[] = [
  { value: 'active', label: 'Active' },
  { value: 'retired', label: 'Retired' },
  { value: 'merged', label: 'Merged' },
  { value: 'all', label: 'All' },
];

/**
 * The taxonomy manager (AD-04, RP.4.5), a library: the head with "New term", a toolbar to find one by its key or its
 * name and to narrow by facet and state, and the list a page at a time with "Load more". Opening a term is its title.
 *
 * Who may see it is the server's: the routes answer only the `Editor` role, and a refusal is said on the page rather
 * than guessed from anything the browser holds.
 */
@Component({
  selector: 'pc-taxonomy-library',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcBackLinkComponent,
    PcBadgeComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCardGridComponent,
    PcChipComponent,
    PcChipGroupComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSearchFieldComponent,
    PcStatusPillComponent,
    PcToolbarComponent,
  ],
  templateUrl: './taxonomy-library.component.html',
  styleUrl: './taxonomy-library.component.scss',
})
export class TaxonomyLibraryComponent {
  private readonly api = inject(TaxonomyApiService);
  private readonly document = inject(DOCUMENT);

  protected readonly filters = FILTERS;
  protected readonly facetLabel = facetLabel;
  protected readonly stateLabel = termStateLabel;
  protected readonly stateTone = termStateTone;

  protected readonly query = signal('');
  protected readonly facet = signal<string | null>(null);
  protected readonly termState = signal<TaxonomyTermStateFilter>('active');
  protected readonly items = signal<readonly TaxonomyTermSummary[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly state = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);
  protected readonly reference = signal<TaxonomyReference | null>(null);
  protected readonly pageNotice = signal('');

  protected readonly loadingMore = signal(false);
  protected readonly moreProblem = signal<Problem | null>(null);
  /** Said once a page has arrived: how many are shown, and whether there are more. */
  protected readonly summary = signal('');

  protected readonly filtered = computed(
    () => this.query().trim() !== '' || this.termState() !== 'active' || this.facet() !== null,
  );

  protected readonly errorMessage = computed(() => catalogRefusal(this.problem(), 'The taxonomy could not be loaded.'));

  /** Newest request wins: an answer to a search the editor has since changed is dropped. */
  private generation = 0;

  constructor() {
    this.pageNotice.set(inject(CatalogNotices).take());

    toObservable(this.query)
      .pipe(skip(1), debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => void this.load());

    void this.loadReference();
    void this.load();
  }

  protected narrowTo(facet: string | null): void {
    if (this.facet() === facet) return;
    this.facet.set(facet);
    void this.load();
  }

  protected filterBy(state: TaxonomyTermStateFilter): void {
    if (this.termState() === state) return;
    this.termState.set(state);
    void this.load();
  }

  protected clearFilters(): void {
    this.query.set('');
    this.facet.set(null);
    this.termState.set('active');
    void this.load();
  }

  protected async load(): Promise<void> {
    const generation = ++this.generation;
    this.state.set('loading');
    this.problem.set(null);
    this.moreProblem.set(null);

    const page = await this.api.listTerms(this.facet(), this.termState(), this.query(), null);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.problem.set(page.problem);
      this.state.set('error');
      return;
    }

    this.items.set(page.value.items);
    this.nextCursor.set(page.value.nextCursor);
    this.state.set(page.value.items.length === 0 ? 'empty' : 'ready');
    this.summarise();
  }

  protected async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor || this.loadingMore()) return;
    const generation = this.generation;
    const firstNew = this.items().length;

    this.loadingMore.set(true);
    this.moreProblem.set(null);
    const page = await this.api.listTerms(this.facet(), this.termState(), this.query(), cursor);
    this.loadingMore.set(false);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.moreProblem.set(page.problem);
      return;
    }

    this.items.update((items) => [...items, ...page.value.items]);
    this.nextCursor.set(page.value.nextCursor);
    this.summarise();

    // The first new card's title takes focus, so the editor carries on reading where the list grew.
    queueMicrotask(() => this.document.querySelectorAll<HTMLElement>('.entry-title a')[firstNew]?.focus());
  }

  private async loadReference(): Promise<void> {
    const reference = await this.api.getReference();
    if (reference.ok) this.reference.set(reference.value);
  }

  private summarise(): void {
    const count = this.items().length;
    const noun = count === 1 ? 'term' : 'terms';
    this.summary.set(this.nextCursor() ? `Showing the first ${count} ${noun}.` : `Showing ${count} ${noun}.`);
  }
}
