import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcComboboxComponent,
  PcComboboxOption,
  PcEmptyStateComponent,
  PcFactComponent,
  PcFactsComponent,
  PcFieldComponent,
  PcFormSectionComponent,
  PcIconComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSkeletonComponent,
  PcStatusPillComponent,
  PcSwitchComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../../models/account.models';
import { AffiliateLink } from '../../../../models/affiliate.models';
import { ARTICLE_BLOCK_KINDS, ArticleBlock, ArticleBlockKind, DeskArticle } from '../../../../models/article.models';
import { SearchResult } from '../../../../models/search.models';
import { AffiliateDeskApiService } from '../../../../services/affiliate-desk-api.service';
import { AffiliatesApiService } from '../../../../services/affiliates-api.service';
import { EditorialApiService } from '../../../../services/editorial-api.service';
import { SearchApiService } from '../../../../services/search-api.service';
import { STATE_WORDS, deskRefusal, stateTone } from '../cms-words';
import { ADD_WORDS, BLOCK_HINTS, BLOCK_WORDS } from './article-words';

/**
 * One article on the desk (ED-02, RP.4.4), a **flow**: its head, then the blocks it is built from, in order, each
 * added, written, moved and removed in place. An article's body does not fit a drawer, which is why RP.4.1 said the
 * page a body needs arrives with the body.
 *
 * **The moves and the byline stay on the desk.** There is one state machine and one place a byline is set (PC-363,
 * PC-377); this page says where, rather than offering a second way to do either.
 *
 * **A recipe block holds a recipe's id and nothing else.** It is picked from Search's own search, so the id is a
 * recipe by construction, and what a reader will see of it is read when the public page renders — this page shows
 * the recipe's current title beside the block so the writer knows which one they chose.
 *
 * **A product block holds an affiliate link's id and nothing else** (GR-09, RP.4.6), by the same rule: it is picked from
 * Commerce's own list, and a link an editor turns off leaves every article at once. The links themselves are kept on
 * their own page, not here.
 */
@Component({
  selector: 'pc-cms-article',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardComponent,
    PcComboboxComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcFieldComponent,
    PcFormSectionComponent,
    PcIconComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSkeletonComponent,
    PcStatusPillComponent,
    PcSwitchComponent,
  ],
  templateUrl: './article.component.html',
  styleUrl: './article.component.scss',
})
export class ArticleComponent {
  private readonly api = inject(EditorialApiService);
  private readonly search = inject(SearchApiService);
  private readonly affiliates = inject(AffiliatesApiService);
  private readonly affiliateDesk = inject(AffiliateDeskApiService);
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';

  /** Where "Try again" goes: this page's own address, so a full load reads the article again. */
  protected readonly here = inject(Router).url;

  protected readonly stateWords = STATE_WORDS;
  protected readonly stateTone = stateTone;
  protected readonly blockWords = BLOCK_WORDS;

  /** The names under the title as one line, for the facts strip. The byline itself is set on the desk. */
  protected bylineNames(names: readonly { readonly name: string }[]): string {
    return names.map((one) => one.name).join(', ');
  }

  protected readonly blockHints = BLOCK_HINTS;
  protected readonly addWords = ADD_WORDS;

  /** The kinds a block may be, in the order they are offered. */
  protected readonly kinds = ARTICLE_BLOCK_KINDS;

  protected readonly article = signal<DeskArticle | null>(null);
  protected readonly problem = signal<Problem | null>(null);
  protected readonly loading = signal(true);

  protected readonly title = signal('');
  protected readonly slug = signal('');
  protected readonly standfirst = signal('');
  /**
   * The blocks on screen, each with a key of its own. The key is the page's, not the server's: `@for` tracking a
   * block's position would leave focus on whatever block took that slot after a move or a removal.
   */
  protected readonly blocks = signal<readonly KeyedBlock[]>([]);

  protected readonly working = signal(false);
  protected readonly saveProblem = signal<Problem | null>(null);
  protected readonly notice = signal('');

  /**
   * The recipes a card block names, by id, as Search answered them — the title the writer picked, shown beside the
   * block so a card is never a bare identifier on this page. The public page reads its own cards when it renders.
   */
  protected readonly recipes = signal<Readonly<Record<string, SearchResult>>>({});

  /** What a recipe picker has been typed into, and what Search answered for it. */
  protected readonly recipeQuery = signal('');
  protected readonly found = signal<readonly SearchResult[]>([]);
  protected readonly searching = signal(false);
  /** Whether the search behind the picker failed, so "nothing found" is never said about a search that did not run. */
  protected readonly searchFailed = signal(false);

  /** The affiliate links the product blocks name, by id, as Commerce answered them (GR-09, RP.4.6). */
  protected readonly products = signal<Readonly<Record<string, AffiliateLink>>>({});
  protected readonly productQuery = signal('');
  protected readonly foundProducts = signal<readonly AffiliateLink[]>([]);
  protected readonly productOptions = computed<readonly PcComboboxOption[]>(() =>
    this.foundProducts().map((link) => ({ id: link.id, label: link.product, detail: link.retailer })),
  );

  protected readonly errorMessage = computed(() => deskRefusal(this.problem(), 'This article could not be loaded.'));
  protected readonly saveMessage = computed(() => deskRefusal(this.saveProblem(), 'That could not be saved.'));
  protected readonly fieldError = computed(() => (field: string) => this.saveProblem()?.fieldErrors[field]?.[0] ?? '');

  /** Whether this caller may change it: the server's answer, never this page's reading of the state. */
  protected readonly editable = computed(() => this.article()?.item.editable === true);

  /** The recipes on offer in the picker, as the combobox takes them. */
  protected readonly recipeOptions = computed<readonly PcComboboxOption[]>(() =>
    this.found().map((recipe) => ({
      id: recipe.id,
      label: recipe.title,
      detail: `/recipes/${recipe.slug}`,
    })),
  );

  /** Which block's picker is open, or null. One at a time, so one list serves them all. */
  protected readonly picking = signal<number | null>(null);

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.loading.set(true);
    this.problem.set(null);

    const read = await this.api.getArticle(this.id);
    this.loading.set(false);

    if (!read.ok) {
      this.problem.set(read.problem);
      return;
    }

    this.fill(read.value);
    await Promise.all([this.readRecipes(read.value.blocks), this.readProducts(read.value.blocks)]);
  }

  /** One read of the links every product block names. One that is off is not in the answer, and the block says so. */
  private async readProducts(blocks: readonly ArticleBlock[]): Promise<void> {
    const ids = [...new Set(blocks.map((block) => block.affiliateLinkId).filter((id): id is string => id !== null))];
    const links = await this.affiliates.byIds(ids);
    if (links.ok) this.holdProducts(links.value);
  }

  private holdProducts(links: readonly AffiliateLink[]): void {
    this.products.update((held) => ({ ...held, ...Object.fromEntries(links.map((link) => [link.id, link])) }));
  }

  /** One read of the recipes every card block names, so each shows the title the writer chose. */
  private async readRecipes(blocks: readonly ArticleBlock[]): Promise<void> {
    const ids = [
      ...new Set(
        blocks
          .filter((block) => block.kind === 'recipe')
          .map((block) => block.recipeId)
          .filter((recipeId): recipeId is string => recipeId !== null),
      ),
    ];

    if (ids.length === 0) return;

    const cards = await this.search.cards(ids);
    if (!cards.ok) return;

    this.recipes.update((held) => {
      const next = { ...held };
      for (const card of cards.value) next[card.id] = card;
      return next;
    });
  }

  /**
   * Reads the article again without replacing what is on screen: the piece's own state and version, and the recipes
   * its blocks name, but never the words. What the writer typed is theirs until they save it or leave.
   */
  private async reread(): Promise<void> {
    const read = await this.api.getArticle(this.id);
    if (!read.ok) return;

    this.article.set(read.value);
    await Promise.all([this.readRecipes(this.blocks()), this.readProducts(this.blocks())]);
  }

  private fill(article: DeskArticle): void {
    this.article.set(article);
    this.title.set(article.item.title);
    this.slug.set(article.item.slug);
    this.standfirst.set(article.item.summary ?? '');
    this.blocks.set(article.blocks.map(keyed));
  }

  protected add(kind: string): void {
    const blockKind = kind as ArticleBlockKind;
    if (!(ARTICLE_BLOCK_KINDS as readonly string[]).includes(blockKind)) return;

    this.blocks.update((blocks) => [...blocks, keyed(empty(blockKind))]);
    this.saveProblem.set(null);
    this.notice.set('');
    this.said.set(`${BLOCK_WORDS[blockKind]} added at ${this.blocks().length} of ${this.blocks().length}.`);
  }

  protected remove(at: number): void {
    const block = this.blocks()[at];
    if (!block) return;

    this.blocks.update((blocks) => blocks.filter((_, index) => index !== at));
    this.picking.set(null);
    this.saveProblem.set(null);
    this.notice.set('');
    this.said.set(`${BLOCK_WORDS[block.kind]} removed. ${this.blocks().length} left.`);
  }

  /**
   * Moves a block one place up or down, and follows it with the focus: the button that was pressed belongs to the
   * block, not to the row it was in, so leaving focus behind would put the next press on somebody else's block.
   */
  protected move(at: number, by: -1 | 1): void {
    const to = at + by;
    const blocks = this.blocks();

    // A move with nowhere to go does nothing at all: the button is `aria-disabled` and still focusable, so a press
    // on it must not dismiss an open picker or a refusal said beside a field.
    if (to < 0 || to >= blocks.length) return;

    const next = [...blocks];
    [next[at], next[to]] = [next[to], next[at]];
    this.blocks.set(next);
    this.picking.set(null);
    this.saveProblem.set(null);
    this.notice.set('');
    this.said.set(`${BLOCK_WORDS[next[to].kind]} moved to ${to + 1} of ${next.length}.`);
    this.follow(next[to].key, by);
  }

  /** Puts the focus back on the moved block's own button, once the list has been drawn again. */
  private follow(key: string, by: -1 | 1): void {
    const direction = by === -1 ? 'up' : 'down';
    requestAnimationFrame(() => {
      this.host.nativeElement
        .querySelector<HTMLButtonElement>(`[data-block="${key}"] [data-move="${direction}"]`)
        ?.focus();
    });
  }

  /** What the page last did, said once in a polite region: a move and a removal are invisible to a screen reader. */
  protected readonly said = signal('');

  private readonly host: ElementRef<HTMLElement> = inject(ElementRef);

  protected setText(at: number, text: string): void {
    this.notice.set('');
    this.blocks.update((blocks) => blocks.map((block, index) => (index === at ? { ...block, text } : block)));
  }

  /** A list's items are typed one per line, which is what the column holds and what the read answers. */
  protected setItems(at: number, text: string): void {
    this.notice.set('');
    const items = text.split('\n').map((line) => line.trim());
    this.blocks.update((blocks) => blocks.map((block, index) => (index === at ? { ...block, text, items } : block)));
  }

  protected setOrdered(at: number, ordered: boolean): void {
    this.notice.set('');
    this.blocks.update((blocks) => blocks.map((block, index) => (index === at ? { ...block, ordered } : block)));
  }

  /** What a list's textarea shows: its items, one per line. */
  protected itemLines(block: KeyedBlock): string {
    return block.text ?? (block.items ?? []).join('\n');
  }

  /** The recipe a card block names, as Search answered it, or null while it has not been read. */
  protected recipeOf(block: KeyedBlock): SearchResult | null {
    return block.recipeId === null ? null : (this.recipes()[block.recipeId] ?? null);
  }

  /** The affiliate link a product block names, as Commerce answered it, or null while there is none to show. */
  protected productOf(block: KeyedBlock): AffiliateLink | null {
    return block.affiliateLinkId === null ? null : (this.products()[block.affiliateLinkId] ?? null);
  }

  protected openPicker(at: number): void {
    this.clearPicker();
    this.picking.set(at);

    // The links are a short list of the desk's own, so the newest are offered before anything is typed.
    if (this.blocks()[at]?.kind === 'product') this.findProducts('');
  }

  protected closePicker(): void {
    this.clearPicker();
    this.picking.set(null);
  }

  private clearPicker(): void {
    clearTimeout(this.typing);
    this.searchGeneration++;
    this.recipeQuery.set('');
    this.found.set([]);
    this.productQuery.set('');
    this.foundProducts.set([]);
    this.searchFailed.set(false);
  }

  /** The active links matching what was typed, by product, shop or what they are for: newest typing wins. */
  protected findProducts(query: string): void {
    this.productQuery.set(query);
    this.searchFailed.set(false);
    const generation = ++this.searchGeneration;

    clearTimeout(this.typing);
    this.typing = setTimeout(
      async () => {
        const page = await this.affiliateDesk.list('active', null, query, null, PRODUCTS_OFFERED);
        if (generation !== this.searchGeneration) return;
        this.searchFailed.set(!page.ok);
        this.foundProducts.set(page.ok ? page.value.links : []);
      },
      query === '' ? 0 : SEARCH_PAUSE_MS,
    );
  }

  protected chooseProduct(option: PcComboboxOption | null): void {
    const at = this.picking();
    const link = this.foundProducts().find((row) => row.id === option?.id);
    if (at === null || !link) return;

    this.blocks.update((blocks) =>
      blocks.map((block, index) => (index === at ? { ...block, affiliateLinkId: link.id } : block)),
    );
    this.holdProducts([link]);
    this.closePicker();
    this.saveProblem.set(null);
  }

  /**
   * Searches Search's own search for a recipe to embed, so the id a block holds is a recipe by construction.
   *
   * Not on every keystroke: a search is sent once the typing has stopped, and an answer to a query the box has since
   * moved on from is dropped — newest wins, as every other list on the desk does. A search that **failed** says so
   * rather than reading as "nothing found", which would send a writer looking for a recipe that is there.
   */
  protected findRecipes(query: string): void {
    this.recipeQuery.set(query);
    this.searchFailed.set(false);

    if (query.trim().length < 2) {
      this.found.set([]);
      this.searching.set(false);
      return;
    }

    this.searching.set(true);
    const generation = ++this.searchGeneration;

    clearTimeout(this.typing);
    this.typing = setTimeout(() => void this.runSearch(query.trim(), generation), SEARCH_PAUSE_MS);
  }

  private async runSearch(query: string, generation: number): Promise<void> {
    const answer = await this.search.search({
      q: query,
      sort: 'relevance',
      include: [],
      exclude: [],
      cursor: null,
      facets: {},
    });

    if (generation !== this.searchGeneration) return;

    this.searching.set(false);
    this.searchFailed.set(!answer.ok);
    this.found.set(answer.ok ? answer.value.results : []);
  }

  /** Newest typing wins: an answer to a query the box has moved on from is dropped. */
  private searchGeneration = 0;

  private typing: ReturnType<typeof setTimeout> | undefined;

  protected choose(option: PcComboboxOption | null): void {
    const at = this.picking();
    const recipe = this.found().find((row) => row.id === option?.id);
    if (at === null || !recipe) return;

    this.blocks.update((blocks) =>
      blocks.map((block, index) => (index === at ? { ...block, recipeId: recipe.id } : block)),
    );
    this.recipes.update((held) => ({ ...held, [recipe.id]: recipe }));
    this.picking.set(null);
    this.saveProblem.set(null);
  }

  protected async save(): Promise<void> {
    const article = this.article();
    if (!article || this.working()) return;

    this.working.set(true);
    this.saveProblem.set(null);

    const standfirst = this.standfirst().trim();
    const saved = await this.api.saveArticle(article.item.id, {
      version: article.item.version,
      title: this.title().trim(),

      // The address on screen, never a blank: an omitted slug keeps the current one, and sending nothing by accident
      // would be a URL nobody meant to keep.
      slug: this.slug().trim(),
      summary: standfirst === '' ? null : standfirst,

      // The blocks without the keys this page tracks them by: the key is the browser's, and the order is the body.
      blocks: this.blocks().map(({ key, ...block }) => block),
    });

    this.working.set(false);

    if (!saved.ok) {
      this.saveProblem.set(saved.problem);

      // Where the server says to read it again, the piece is read again and **what was typed stays on screen**: a
      // writer whose article moved under them must not lose the blocks they just wrote
      // (`.claude/rules/frontend.md`, "Data and errors"). Only the version and the state are refreshed, so the next
      // Save is taken from where the article actually is.
      if (saved.problem.retry === 'reread') await this.reread();
      return;
    }

    this.fill(saved.value);
    this.notice.set(`Saved: ${saved.value.item.title}.`);
  }
}

/** How long the picker waits after the last keystroke before it asks Search. */
const SEARCH_PAUSE_MS = 250;

/** How many affiliate links the product picker offers: a list to choose from, not to read through. */
const PRODUCTS_OFFERED = 10;

/** One block on screen, with the key `@for` tracks it by. */
export interface KeyedBlock extends ArticleBlock {
  readonly key: string;
}

let nextKey = 0;

/** The same block, with a key of its own. */
function keyed(block: ArticleBlock): KeyedBlock {
  return { ...block, key: `block-${++nextKey}` };
}

/** A block of that kind with nothing in it yet. */
function empty(kind: ArticleBlockKind): ArticleBlock {
  return {
    kind,
    text: kind === 'recipe' || kind === 'product' ? null : '',
    items: kind === 'list' ? [] : null,
    ordered: kind === 'list' ? false : null,
    recipeId: null,
    affiliateLinkId: null,
  };
}
