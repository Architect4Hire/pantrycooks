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
import { CatalogReference, IngredientStatusFilter, IngredientSummary } from '../../../../models/catalog.models';
import { CatalogApiService } from '../../../../services/catalog-api.service';
import { AccountFrameComponent } from '../../../../shared/account-frame/account-frame.component';
import { catalogRefusal, statusLabel, statusTone } from '../catalog-words';

const FILTERS: readonly { readonly value: IngredientStatusFilter; readonly label: string }[] = [
  { value: 'active', label: 'Active' },
  { value: 'retired', label: 'Retired' },
  { value: 'merged', label: 'Merged' },
  { value: 'all', label: 'All' },
];

/**
 * The ingredient catalogue (RP.0.9, AD-03), a library: the head with "New ingredient", a toolbar to find one by any of
 * its words and to filter by state, and the list a page at a time with "Load more". Opening an ingredient is its title.
 *
 * Who may see it is the server's: the routes answer only the `Editor` role, and a refusal is said on the page rather
 * than guessed from anything the browser holds.
 */
@Component({
  selector: 'pc-ingredient-library',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    AccountFrameComponent,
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
  templateUrl: './ingredient-library.component.html',
  styleUrl: './ingredient-library.component.scss',
})
export class IngredientLibraryComponent {
  private readonly api = inject(CatalogApiService);
  private readonly document = inject(DOCUMENT);

  protected readonly filters = FILTERS;
  protected readonly statusLabel = statusLabel;
  protected readonly statusTone = statusTone;

  protected readonly query = signal('');
  protected readonly status = signal<IngredientStatusFilter>('active');
  protected readonly items = signal<readonly IngredientSummary[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly state = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);
  protected readonly reference = signal<CatalogReference | null>(null);

  protected readonly loadingMore = signal(false);
  protected readonly moreProblem = signal<Problem | null>(null);
  /** Said once a page has arrived: how many are shown, and whether there are more. */
  protected readonly summary = signal('');

  protected readonly filtered = computed(() => this.query().trim() !== '' || this.status() !== 'active');
  protected readonly errorMessage = computed(() =>
    catalogRefusal(this.problem(), 'The catalogue could not be loaded.'),
  );

  /** Newest request wins: an answer to a search the editor has since changed is dropped. */
  private generation = 0;

  constructor() {
    toObservable(this.query)
      .pipe(skip(1), debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => void this.load());

    void this.loadReference();
    void this.load();
  }

  protected aisleName(key: string | null): string | null {
    if (!key) return null;
    return this.reference()?.aisles.find((aisle) => aisle.key === key)?.name ?? null;
  }

  protected filterBy(status: IngredientStatusFilter): void {
    if (this.status() === status) return;
    this.status.set(status);
    void this.load();
  }

  protected clearFilters(): void {
    this.query.set('');
    this.status.set('active');
    void this.load();
  }

  protected async load(): Promise<void> {
    const generation = ++this.generation;
    this.state.set('loading');
    this.problem.set(null);
    this.moreProblem.set(null);

    const page = await this.api.listIngredients(this.query(), this.status(), null);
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
    const page = await this.api.listIngredients(this.query(), this.status(), cursor);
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
    const noun = count === 1 ? 'ingredient' : 'ingredients';
    this.summary.set(this.nextCursor() ? `Showing the first ${count} ${noun}.` : `Showing ${count} ${noun}.`);
  }
}
