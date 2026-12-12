import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
  viewChildren,
} from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import {
  ActivatedRoute,
  NavigationCancel,
  NavigationEnd,
  NavigationError,
  NavigationStart,
  Router,
  RouterLink,
} from '@angular/router';
import {
  PcButtonComponent,
  PcCardGridComponent,
  PcComboboxComponent,
  PcComboboxOption,
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcFieldComponent,
  PcFilterGroupComponent,
  PcFilterPanelComponent,
  PcListShellComponent,
  PcListShellState,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcRecipeCardComponent,
  PcSearchFieldComponent,
  PcSelectFieldComponent,
  PcTokenChipComponent,
  PcToolbarComponent,
} from '@pantry-cooks/ui';
import { debounceTime, distinctUntilChanged, filter, map } from 'rxjs';

import { PageHead } from '../../core/seo/page-head';
import { SITE_NAME } from '../../core/seo/structured-data';
import { SearchResult, decodeSearchSort } from '../../models/search.models';
import { CatalogApiService } from '../../services/catalog-api.service';
import { SearchApiService, SearchRequest } from '../../services/search-api.service';
import { RecipePictureComponent } from '../recipe/recipe-picture.component';
import { DIFFICULTY_WORDS, minutesWords } from '../recipe/recipe-words';
import { SearchOutcome } from './search-page.resolver';
import { MAX_INGREDIENTS, SORT_OPTIONS, activeWords, shownWords, totalWords } from './search-words';

/**
 * The search page (RP.1.13, SR-01): a **library**, server-rendered, as `search.html` lays it out — the search box and
 * the order in a toolbar, the search in force as a removable token, the filters panel beside the results, the
 * answer's count, a grid of recipe cards and "Load more". The panel holds the ingredients in and out (RP.1.15, SR-02):
 * each a token, added from a field with Catalog's suggestions and two buttons, Include and Leave out. Facets (RP.1.16)
 * and pantry ranking (RP.6.x) join it with their prompts.
 *
 * The answer is read by {@link searchPageResolver} before the page renders, so the server's HTML holds the first page
 * of cards and the page works with JavaScript off: the form is a plain GET to `/search`, and "Load more" is a link to
 * the next page. With JavaScript, a search navigates within the app, a new order applies at once, and "Load more"
 * appends the next page and moves focus to its first card's title (DESIGN-SYSTEM.md, "A library").
 *
 * Every figure is the server's — the count, whether it is an estimate, the order, the next page — and nothing personal
 * is on the page: no save state and no pantry yet. A page of search results is `noindex`, whatever it holds.
 */
@Component({
  selector: 'pc-search-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcButtonComponent,
    PcCardGridComponent,
    PcComboboxComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcFieldComponent,
    PcFilterGroupComponent,
    PcFilterPanelComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcRecipeCardComponent,
    PcSearchFieldComponent,
    PcSelectFieldComponent,
    PcTokenChipComponent,
    PcToolbarComponent,
    RecipePictureComponent,
  ],
  providers: [PageHead],
  templateUrl: './search-page.component.html',
  styleUrl: './search-page.component.scss',
})
export class SearchPageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(SearchApiService);
  private readonly catalog = inject(CatalogApiService);
  private readonly head = inject(PageHead);
  private readonly injector = inject(Injector);

  protected readonly outcome = toSignal(this.route.data.pipe(map((data) => data['search'] as SearchOutcome)), {
    requireSync: true,
  });
  protected readonly request = computed(() => this.outcome().request);
  protected readonly page = computed(() => {
    const outcome = this.outcome();
    return outcome.kind === 'ready' ? outcome.page : null;
  });

  /** The pages "Load more" has appended to the resolver's first one. Cleared by a new search. */
  private readonly more = signal<readonly SearchResult[]>([]);
  private readonly moreCursor = signal<string | null | undefined>(undefined);
  protected readonly loadingMore = signal(false);
  protected readonly moreFailed = signal(false);

  protected readonly results = computed(() => [...(this.page()?.results ?? []), ...this.more()]);
  protected readonly nextCursor = computed(() => {
    const appended = this.moreCursor();
    return appended === undefined ? (this.page()?.nextCursor ?? null) : appended;
  });

  protected readonly heading = computed(() => (this.request().q ? `Recipes for “${this.request().q}”` : 'All recipes'));
  /** A new search on its way: the resolver blocks the navigation, so the list says it is loading meanwhile. */
  protected readonly searching = signal(false);

  protected readonly shellState = computed<PcListShellState>(() => {
    if (this.searching()) return 'loading';
    const outcome = this.outcome();
    if (outcome.kind !== 'ready') return 'error';
    return outcome.page.results.length === 0 ? 'empty' : 'ready';
  });
  protected readonly summary = computed(() => {
    const page = this.page();
    return page ? totalWords(page) : 'Recipes';
  });
  protected readonly shown = computed(() => {
    const page = this.page();
    return page ? shownWords(this.results().length, page) : '';
  });
  protected readonly errorMessage = computed(() =>
    this.outcome().kind === 'invalid'
      ? 'That search couldn’t be read. Start a new one from the box above.'
      : 'Search isn’t answering just now. Nothing is wrong with your search; try again in a moment.',
  );

  /** This search's own first page, for "Try again" when Search did not answer. */
  protected readonly againHref = computed(() => this.router.serializeUrl(this.urlFor({ cursor: null })));

  /** The next page as an address, for "Load more" with JavaScript off. */
  protected readonly nextHref = computed(() => {
    const cursor = this.nextCursor();
    return cursor ? this.router.serializeUrl(this.urlFor({ cursor })) : null;
  });

  /** What the ingredient field holds, and what Catalog suggests for it. */
  protected readonly ingredientWords = signal('');
  protected readonly ingredientOptions = signal<readonly PcComboboxOption[]>([]);

  protected readonly ingredientCount = computed(() => this.request().include.length + this.request().exclude.length);
  protected readonly activeLabel = computed(() => activeWords(this.ingredientCount()));
  /** The server reads at most this many; the field says so rather than send a search it would refuse. */
  protected readonly ingredientsFull = computed(() => this.ingredientCount() >= MAX_INGREDIENTS);
  protected readonly maxIngredients = MAX_INGREDIENTS;

  /** The search with no ingredients, for "Clear all" (a link, so it works with JavaScript off). */
  protected readonly clearParams = computed(() => this.paramsFor({ include: [], exclude: [], cursor: null }));

  protected readonly sorts = SORT_OPTIONS;
  protected readonly minutesWords = minutesWords;
  protected readonly difficultyWords = DIFFICULTY_WORDS;

  private readonly titles = viewChildren<ElementRef<HTMLAnchorElement>>('cardTitle');
  private readonly ingredientField = viewChild('ingredientField', { read: ElementRef<HTMLElement> });
  private readonly pageHead = viewChild.required(PcPageHeadComponent);

  /** Set when the cook took the search away, so focus lands on the new page's title rather than the body. */
  private focusHeadingNext = false;
  /** Set when the cook added or removed an ingredient, so focus waits in the field for the next one. */
  private focusIngredientNext = false;

  constructor() {
    // Written as the data arrives rather than from an effect, so the server has the head in hand before it
    // serializes the page. Internal search results are never indexed, but their links are followed.
    this.route.data.pipe(takeUntilDestroyed()).subscribe((data) => {
      const outcome = data['search'] as SearchOutcome;
      this.more.set([]);
      this.moreCursor.set(undefined);
      this.moreFailed.set(false);
      this.head.show(
        {
          title: `${outcome.request.q ? `${outcome.request.q} recipes` : 'Search recipes'} · ${SITE_NAME}`,
          noindex: true,
        },
        SITE_NAME,
      );
    });
    inject(DestroyRef).onDestroy(() => this.head.clear());

    // A new search for this page: the list draws its loading state until the resolver has the answer.
    this.router.events
      .pipe(
        filter(
          (event) =>
            event instanceof NavigationStart ||
            event instanceof NavigationEnd ||
            event instanceof NavigationCancel ||
            event instanceof NavigationError,
        ),
        takeUntilDestroyed(),
      )
      .subscribe((event) => {
        this.searching.set(event instanceof NavigationStart && event.url.startsWith('/search'));
        if (event instanceof NavigationEnd && this.focusHeadingNext) {
          this.focusHeadingNext = false;
          afterNextRender(() => this.pageHead().focusHeading(), { injector: this.injector });
        }
        if (event instanceof NavigationEnd && this.focusIngredientNext) {
          this.focusIngredientNext = false;
          afterNextRender(() => this.ingredientField()?.nativeElement.querySelector('input')?.focus(), {
            injector: this.injector,
          });
        }
      });

    // Catalog's suggestions for what is typed, in the browser only (the server renders the field empty). A failure
    // offers none: the field still takes any word.
    toObservable(this.ingredientWords)
      .pipe(debounceTime(250), distinctUntilChanged(), takeUntilDestroyed())
      .subscribe((typed) => void this.suggest(typed));
  }

  /** A new search, within the app. The form's own GET does the same with JavaScript off. */
  protected submit(event: Event, words: string, sort: string): void {
    event.preventDefault();
    this.go({ q: words.trim(), sort: decodeSearchSort(sort) ?? 'relevance' });
  }

  /** A new order applies at once: there is nothing else to confirm. */
  protected sortChanged(sort: string): void {
    this.go({ sort: decodeSearchSort(sort) ?? 'relevance' });
  }

  /** The search in force, taken away: every recipe, in the same order, with the same ingredients. */
  protected clearWords(): void {
    // The token goes with the search, and focus with it: the page's new title is where the cook is.
    this.focusHeadingNext = true;
    this.go({ q: '' });
  }

  /**
   * The ingredient in the field, included or left out by the button pressed (Enter includes, as the form's first
   * button). An ingredient already on the other side moves; one already on this side stays once. The form's own GET
   * does the same with JavaScript off, through `ingredient` and `add`.
   */
  protected addIngredient(event: SubmitEvent): void {
    event.preventDefault();
    const word = this.ingredientWords().trim();
    if (!word || this.ingredientsFull()) return;

    const exclude = (event.submitter as HTMLButtonElement | null)?.value === 'exclude';
    const same = (other: string) => other.toLocaleLowerCase() === word.toLocaleLowerCase();
    const { include, exclude: leftOut } = this.request();
    this.ingredientWords.set('');
    this.ingredientOptions.set([]);
    this.focusIngredientNext = true;
    this.go({
      include: exclude ? include.filter((other) => !same(other)) : [...include.filter((other) => !same(other)), word],
      exclude: exclude ? [...leftOut.filter((other) => !same(other)), word] : leftOut.filter((other) => !same(other)),
    });
  }

  /** One ingredient taken off; focus goes to the field, since the token it was on has gone. */
  protected removeIngredient(word: string, side: 'include' | 'exclude'): void {
    this.focusIngredientNext = true;
    this.go({ [side]: this.request()[side].filter((other) => other !== word) });
  }

  /**
   * Appends the next page and moves focus to its first card's title. With JavaScript off the link itself opens the
   * next page. A failure keeps every card on screen and says so beside the button.
   */
  protected async loadMore(event: MouseEvent): Promise<void> {
    // A modified click opens the next page where the cook asked for it, as any link does.
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return;
    event.preventDefault();
    const cursor = this.nextCursor();
    if (!cursor || this.loadingMore()) return;

    this.loadingMore.set(true);
    this.moreFailed.set(false);
    const asked = this.outcome();
    const firstNew = this.results().length;
    const answer = await this.api.search({ ...asked.request, cursor });
    this.loadingMore.set(false);

    // A new search arrived meanwhile: this page belongs to the old one and is dropped.
    if (this.outcome() !== asked) return;

    if (!answer.ok) {
      this.moreFailed.set(true);
      return;
    }

    this.more.update((more) => [...more, ...answer.value.results]);
    this.moreCursor.set(answer.value.nextCursor);
    afterNextRender(() => this.titles()[firstNew]?.nativeElement.focus(), { injector: this.injector });
  }

  /** The search in force with `change` made to it, from its first page unless a cursor is given. */
  private paramsFor(change: Partial<SearchRequest>) {
    const next: SearchRequest = { ...this.request(), cursor: null, ...change };
    return {
      q: next.q || null,
      sort: next.sort === 'relevance' ? null : next.sort,
      include: next.include.length ? [...next.include] : null,
      exclude: next.exclude.length ? [...next.exclude] : null,
      cursor: next.cursor,
    };
  }

  private urlFor(change: Partial<SearchRequest>) {
    return this.router.createUrlTree(['/search'], { queryParams: this.paramsFor(change) });
  }

  private go(change: Partial<SearchRequest>): void {
    void this.router.navigateByUrl(this.urlFor(change));
  }

  private async suggest(typed: string): Promise<void> {
    const words = typed.trim();
    if (words.length < 2) {
      this.ingredientOptions.set([]);
      return;
    }
    const answer = await this.catalog.suggest(words, 8);
    if (this.ingredientWords().trim() !== words) return;
    this.ingredientOptions.set(
      answer.ok
        ? answer.value.items.map((item) => ({
            id: item.id,
            label: item.name,
            ...(item.matchedBy === 'name' ? {} : { detail: `“${item.matchedText}”` }),
          }))
        : [],
    );
  }
}
