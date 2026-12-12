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
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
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
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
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
import { filter, map } from 'rxjs';

import { PageHead } from '../../core/seo/page-head';
import { SITE_NAME } from '../../core/seo/structured-data';
import { SearchResult, SearchSort, decodeSearchSort } from '../../models/search.models';
import { SearchApiService } from '../../services/search-api.service';
import { RecipePictureComponent } from '../recipe/recipe-picture.component';
import { DIFFICULTY_WORDS, minutesWords } from '../recipe/recipe-words';
import { SearchOutcome } from './search-page.resolver';
import { SORT_OPTIONS, shownWords, totalWords } from './search-words';

/**
 * The search page (RP.1.13, SR-01): a **library**, server-rendered, as `search.html` lays it out minus its filters
 * panel — the search box and the order in a toolbar, the search in force as a removable token, the answer's count, a
 * grid of recipe cards and "Load more". The filters (RP.1.15, RP.1.16) and pantry ranking (RP.6.x) arrive with their
 * prompts.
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
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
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
  protected readonly againHref = computed(() =>
    this.router.serializeUrl(this.urlFor(this.request().q, this.request().sort, null)),
  );

  /** The next page as an address, for "Load more" with JavaScript off. */
  protected readonly nextHref = computed(() => {
    const cursor = this.nextCursor();
    return cursor ? this.router.serializeUrl(this.urlFor(this.request().q, this.request().sort, cursor)) : null;
  });

  protected readonly sorts = SORT_OPTIONS;
  protected readonly minutesWords = minutesWords;
  protected readonly difficultyWords = DIFFICULTY_WORDS;

  private readonly titles = viewChildren<ElementRef<HTMLAnchorElement>>('cardTitle');
  private readonly pageHead = viewChild.required(PcPageHeadComponent);

  /** Set when the cook took the search away, so focus lands on the new page's title rather than the body. */
  private focusHeadingNext = false;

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
      });
  }

  /** A new search, within the app. The form's own GET does the same with JavaScript off. */
  protected submit(event: Event, words: string, sort: string): void {
    event.preventDefault();
    void this.router.navigateByUrl(this.urlFor(words.trim(), decodeSearchSort(sort) ?? 'relevance', null));
  }

  /** A new order applies at once: there is nothing else to confirm. */
  protected sortChanged(sort: string): void {
    void this.router.navigateByUrl(this.urlFor(this.request().q, decodeSearchSort(sort) ?? 'relevance', null));
  }

  /** The search in force, taken away: every recipe, in the same order. */
  protected clearWords(): void {
    // The token goes with the search, and focus with it: the page's new title is where the cook is.
    this.focusHeadingNext = true;
    void this.router.navigateByUrl(this.urlFor('', this.request().sort, null));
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

  private urlFor(q: string, sort: SearchSort, cursor: string | null) {
    return this.router.createUrlTree(['/search'], {
      queryParams: { q: q || null, sort: sort === 'relevance' ? null : sort, cursor },
    });
  }
}
