import {
  ChangeDetectionStrategy,
  ChangeDetectorRef,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { debounceTime, distinctUntilChanged, map, switchMap } from 'rxjs';
import {
  PcAisleGroupComponent,
  PcBackLinkComponent,
  PcButtonComponent,
  PcCheckRowComponent,
  PcDrawerComponent,
  PcEmptyStateComponent,
  PcFieldComponent,
  PcIconComponent,
  PcListShellComponent,
  PcListShellState,
  PcMenuSelectAction,
  PcMenuSelectComponent,
  PcMenuSelectOption,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcRuledListComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../models/account.models';
import { IngredientMatch } from '../../models/catalog.models';
import {
  Aisle,
  ShoppingList,
  ShoppingListEntry,
  ShoppingListItem,
  ShoppingListSummary,
  Store,
  Stores,
} from '../../models/shopping-list.models';
import { HouseholdChange, HouseholdLiveService } from '../../core/household/household-live';
import { pressKey } from '../../core/household/press-key';
import { CatalogApiService } from '../../services/catalog-api.service';
import { HouseholdsApiService } from '../../services/households-api.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';
import { StoresApiService } from '../../services/stores-api.service';

/** The menu's value for "no particular store": Catalog's own order. */
const NO_STORE = '';

/** What the list drawer is doing (RP.5.5): naming a new list, renaming this one, or asking before it is deleted. */
type ListDraft = 'new' | 'rename' | 'delete';

/** The most a list's name may be, as the server says it. */
const LIST_NAME_LIMIT = 60;

/** The most a typed thing may be, as the server says it (RP.5.6). */
const TYPED_LIMIT = 200;

/** What was typed, as the server keeps it: trimmed, each run of space one space. */
function tidy(words: string): string {
  return words.trim().replace(/\s+/g, ' ');
}

/** How many of Catalog's ingredients are offered for what was typed: a choice, not a search page. */
const MATCHES = 3;

/**
 * How long notices are gathered before the page reads again (RP.5.7): a member adding a recipe's twelve lines is one
 * change to look at, not twelve reads.
 */
const COALESCE_MS = 300;

/**
 * How long after this page's own successful write a notice is taken to be its own echo, and so says nothing. It still
 * reads again, so a change somebody else made in that moment is never missed — only left unattributed.
 */
const OWN_ECHO_MS = 1_000;

/**
 * What the notices gathered in one moment add up to (RP.5.7): which reads they call for, and the sentence the last of
 * them is said as. A notice is gathered into this rather than replacing the one before it.
 */
interface Gathered {
  readonly openList: boolean;
  readonly lists: boolean;
  readonly stores: boolean;
  readonly said: string;
}

/** An add the server has not answered yet, or refused: tried again as it was, it keeps its key, so it adds once. */
interface TypedAttempt {
  readonly text: string;
  readonly ingredientKey: string | null;
  readonly key: string;
}

/** What the store drawer is doing: making a store, or changing one. */
type StoreDraft = { readonly mode: 'new' } | { readonly mode: 'edit'; readonly store: Store };

/**
 * A household's shopping list (SL-01, RP.5.2), a **library**: everything to buy, with the amount the recipe page showed
 * and the recipe it came from, to tick off as it goes in the basket or take off altogether. Everybody in the household
 * may do both. A household keeps several named lists — the weekly shop, Costco, the party — each at its own address and
 * chosen in a "List" menu, which also makes, renames and deletes them; a delete asks first, in a drawer that says what
 * goes with it, and a household's only list stays (SL-05, RP.5.5). The same ingredient from several recipes is one line, its total the server's (SL-02, RP.5.3), with each
 * recipe's own amount beside it; amounts that cannot be added up are lines of their own under the same name. Lines are
 * grouped by aisle, in the order the store the household is shopping at walks them, and what nobody can place is under
 * "Other", never hidden (SL-04, RP.5.4); the order is changed in a drawer, by buttons that move an aisle up or down.
 * Anything at all — paper towels, dish soap — is typed in above the list and goes on as written (SL-07, RP.5.6); Catalog's
 * ingredients that the words begin are offered beside it as buttons, and only pressing one makes the line that
 * ingredient, in its aisle beside what recipes asked for.
 *
 * It is **live** (SL-06, NF-05, RP.5.7): a change anybody in the household makes reaches this page over the household's
 * own connection, which carries no content — only which list changed and who changed it — so the page reads again
 * through its ordinary authorised reads and draws the server's answer. Each line says who put it on the list, by the
 * name that person chose in this household. A browser that cannot hold the connection open loses nothing but the
 * liveness: every action reads the list again anyway.
 *
 * A tick shows at once and is put back if the server refuses it, because a cook in a shop does not wait for a network
 * to see their own tick; what the server answers — the whole list, re-added — is what stays.
 */
@Component({
  selector: 'pc-shopping-list',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    RouterLink,
    PcAisleGroupComponent,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCheckRowComponent,
    PcDrawerComponent,
    PcEmptyStateComponent,
    PcFieldComponent,
    PcIconComponent,
    PcListShellComponent,
    PcMenuSelectComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcRuledListComponent,
  ],
  templateUrl: './shopping-list.component.html',
  styleUrl: './shopping-list.component.scss',
})
export class ShoppingListComponent {
  private readonly lists = inject(ShoppingListsApiService);
  private readonly households = inject(HouseholdsApiService);
  private readonly storesApi = inject(StoresApiService);
  private readonly catalog = inject(CatalogApiService);
  private readonly liveUpdates = inject(HouseholdLiveService);
  private readonly changes = inject(ChangeDetectorRef);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** The household in the address. A move to another household's list reuses this page, so it is read again then. */
  protected slug = '';
  /** The list in the address, or null for the household's first, whose own address the page then takes. */
  private listId: string | null = null;

  /** The household's lists, for the "List" menu (RP.5.5). */
  protected readonly summaries = signal<readonly ShoppingListSummary[]>([]);
  protected readonly listDraft = signal<ListDraft | null>(null);
  protected readonly listName = signal('');
  protected readonly listProblem = signal<Problem | null>(null);
  protected readonly listBusy = signal(false);
  protected readonly listNameLimit = LIST_NAME_LIMIT;

  protected readonly listOptions = computed<readonly PcMenuSelectOption[]>(() =>
    this.summaries().map((summary) => ({ value: summary.id, label: summary.name })),
  );

  protected readonly listActions = computed<readonly PcMenuSelectAction[]>(() => [
    { id: 'new', label: 'New list…' },
    { id: 'rename', label: 'Rename this list…' },
    // The household's only list stays (PC-439): there is nothing to delete it in favour of.
    ...(this.summaries().length > 1 ? [{ id: 'delete', label: 'Delete this list…' }] : []),
  ]);

  protected readonly listDrawerHeading = computed(() => {
    const name = this.list()?.name ?? '';
    return this.listDraft() === 'new'
      ? 'A new list'
      : this.listDraft() === 'rename'
        ? `Rename ${name}`
        : `Delete ${name}?`;
  });

  /** What a delete takes, in words, from the server's own counts. */
  protected readonly deleteWords = computed(() => {
    const list = this.list();
    if (!list) return '';
    const things = list.toBuy + list.ticked;
    return things === 0
      ? `${list.name} has nothing on it.`
      : `${list.name} has ${things === 1 ? '1 thing' : `${things} things`} on it, and ${things === 1 ? 'it goes' : 'they go'} too.`;
  });

  protected readonly list = signal<ShoppingList | null>(null);
  protected readonly householdName = signal('');
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);
  /** What a tick or a removal came to, when it was refused. */
  protected readonly refused = signal('');
  protected readonly notice = signal('');
  /** What somebody else in the household has just done, said quietly beside the list (RP.5.7). */
  protected readonly live = signal('');
  /** Entries with a change on their way, by their oldest line, so a second press waits for the first. */
  protected readonly pending = signal<ReadonlySet<string>>(new Set());

  /** What the cook is typing onto the list (RP.5.6), and Catalog's ingredients those words begin. */
  protected readonly typed = signal('');
  /** Catalog's answer and the words it was for: offered only while the field still says exactly those words. */
  private readonly offer = signal<{ readonly words: string; readonly items: readonly IngredientMatch[] }>({
    words: '',
    items: [],
  });
  protected readonly matches = computed(() => {
    const offer = this.offer();
    return offer.words !== '' && offer.words === tidy(this.typed()) ? offer.items : [];
  });
  protected readonly addBusy = signal(false);
  /** Why the last add was refused, said under the field: what was typed is kept to be tried again. */
  protected readonly addError = signal('');
  protected readonly typedLimit = TYPED_LIMIT;
  private attempt: TypedAttempt | null = null;

  /** The household's stores, or null while they have not been read (or could not be): the list still reads. */
  protected readonly stores = signal<Stores | null>(null);
  protected readonly draft = signal<StoreDraft | null>(null);
  protected readonly draftName = signal('');
  protected readonly draftOrder = signal<readonly Aisle[]>([]);
  protected readonly draftProblem = signal<Problem | null>(null);
  protected readonly draftBusy = signal(false);
  /** The drawer is asking whether to take the store away. */
  protected readonly confirmingRemoval = signal(false);
  /** Said after an aisle moves, so a screen reader hears where it went. */
  protected readonly moved = signal('');
  protected readonly nameLimit = 60;

  /** Each aisle with what is in it, in the server's order: the server placed every item, this page only draws them. */
  protected readonly groups = computed(() => {
    const list = this.list();
    return list
      ? list.aisles.map((aisle) => ({ aisle, items: list.items.filter((item) => item.aisle === aisle.key) }))
      : [];
  });

  protected readonly storeOptions = computed<readonly PcMenuSelectOption[]>(() => [
    { value: NO_STORE, label: 'No particular store' },
    ...(this.stores()?.stores ?? []).map((store) => ({ value: store.id, label: store.name })),
  ]);

  protected readonly storeActions = computed<readonly PcMenuSelectAction[]>(() => {
    const chosen = this.list()?.store;
    const stores = this.stores();
    return [
      ...(chosen && stores ? [{ id: 'edit', label: `Aisle order at ${chosen.name}…` }] : []),
      // A store is offered once Catalog's aisles are here to order; until then the list reads in "Other" alone.
      ...(stores && stores.stores.length < stores.maxStores && stores.catalogOrder.length > 1
        ? [{ id: 'new', label: 'New store…' }]
        : []),
    ];
  });

  protected readonly drawerHeading = computed(() => {
    const draft = this.draft();
    return draft?.mode === 'edit' ? draft.store.name : 'A new store';
  });

  protected readonly summary = computed(() => {
    const list = this.list();
    if (!list) return '';
    const toBuy = list.toBuy === 1 ? '1 thing to buy' : `${list.toBuy} things to buy`;
    return list.ticked === 0 ? `${toBuy}.` : `${toBuy}, ${list.ticked} ticked off.`;
  });

  /** A change gathered but not yet read, and when this page last wrote something of its own. */
  private coalescing: ReturnType<typeof setTimeout> | null = null;
  private waiting: Gathered | null = null;
  private wroteAt = 0;
  /** Which read this page is waiting on: an older answer that lands later is dropped rather than drawn (PC-454). */
  private reads = 0;

  constructor() {
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      this.slug = params.get('slug') ?? '';
      this.listId = params.get('listId');
      this.list.set(null);
      this.householdName.set('');
      this.live.set('');
      void this.load();
    });

    // The household's live changes (RP.5.7), for whichever household the address names; a move to another replaces the
    // connection, because a page watches one household at a time.
    this.route.paramMap
      .pipe(
        map((params) => params.get('slug') ?? ''),
        distinctUntilChanged(),
        switchMap((slug) => this.liveUpdates.watch(slug)),
        takeUntilDestroyed(),
      )
      .subscribe((change) => this.changedElsewhere(change));

    // A notice gathered but not yet read when the page goes: nothing to read it for.
    inject(DestroyRef).onDestroy(() => {
      if (this.coalescing !== null) clearTimeout(this.coalescing);
      this.coalescing = null;
    });

    // Catalog's ingredients for what is typed, once the cook pauses; an answer for words since changed is dropped, and a
    // Catalog that does not answer leaves the words to go on as they are.
    toObservable(this.typed)
      .pipe(map(tidy), debounceTime(250), distinctUntilChanged(), takeUntilDestroyed())
      .subscribe((words) => void this.suggest(words));
  }

  /**
   * Somebody else in the household changed something (RP.5.7). The notice carries no content, so the page reads again —
   * through the same authorised reads it always uses, which is where the household's membership is checked — and draws
   * whatever the server answers.
   *
   * Notices are gathered for a moment first, so a member adding a recipe's twelve lines is one read rather than twelve.
   * They are **gathered, not replaced**: a change to this list followed by one to another list still reads this list,
   * because dropping the earlier notice would leave it stale with nothing to correct it.
   */
  private changedElsewhere(change: HouseholdChange): void {
    // The household's plan is not this page's (MP-01, RP.5.8): nothing here reads it, so there is nothing to re-read.
    if (change.change === 'plan') return;

    const open = this.list()?.id ?? null;
    const everything = change.change === 'reconnect';

    this.waiting = {
      openList:
        (this.waiting?.openList ?? false) ||
        everything ||
        change.change === 'stores' ||
        (change.change === 'list' && (change.listId === null || change.listId === open)),
      lists: (this.waiting?.lists ?? false) || everything || change.change !== 'stores',
      stores: (this.waiting?.stores ?? false) || everything || change.change === 'stores',
      // The sentence is the last notice's; a reconnect says nothing, because nobody did anything.
      said: everything ? '' : this.liveWords(change),
    };

    if (this.coalescing !== null) return;
    this.coalescing = setTimeout(() => {
      this.coalescing = null;
      const gathered = this.waiting;
      this.waiting = null;
      if (gathered) void this.readAgain(gathered);
    }, COALESCE_MS);
  }

  /**
   * Reads what the gathered changes touched, and says who did it unless this page's own write is the likeliest cause.
   * Only the newest read this page asked for is drawn, so two that cross cannot put the older answer on screen.
   */
  private async readAgain(gathered: Gathered): Promise<void> {
    const open = this.list();
    if (!open) return;

    const said = Date.now() - this.wroteAt > OWN_ECHO_MS ? gathered.said : '';
    const mine = ++this.reads;

    if (gathered.stores) void this.loadStores();

    if (gathered.lists) {
      const lists = await this.lists.lists(this.slug);
      if (mine !== this.reads) return;
      if (lists.ok) {
        this.summaries.set(lists.value);

        // The list this page has open is no longer one of the household's: somebody deleted it while it was open, and
        // the page's own path says so and opens the first list left.
        if (!lists.value.some((one) => one.id === open.id)) {
          await this.load();
          return;
        }
      }
    }

    if (gathered.openList) {
      const read = await this.lists.get(this.slug, open.id);
      if (mine !== this.reads) return;
      if (read.ok) {
        this.show(read.value);
      } else if (read.problem.code === 'household.shopping_list.not_found') {
        // Deleted by somebody else while it was open: the page's own path says so and opens the first list left.
        await this.load();
        return;
      } else {
        // Refused for any other reason — the household left behind, a session gone: the page says nothing about
        // somebody it may no longer be told about, and leaves what it has.
        return;
      }
    }

    if (said && mine === this.reads) this.live.set(said);
  }

  /** What a live change is said as. The notice names no content, so neither does this. */
  private liveWords(change: HouseholdChange): string {
    const who = change.by ?? 'Somebody in the household';
    if (change.change === 'lists') return `${who} changed the household’s lists.`;
    if (change.change === 'stores') return `${who} changed where the household shops.`;
    if (change.change === 'reconnect') return '';
    return change.listId === null || change.listId === this.list()?.id
      ? `${who} changed this list.`
      : `${who} changed another of the household’s lists.`;
  }

  /**
   * A write of this page's own, remembered by the moment it was sent (RP.5.7): the notice it causes comes back on the
   * household's connection too, and a page does not tell its own cook that somebody changed the list. Only the sentence
   * is held back — the read still happens, so a change somebody else made at that moment is never lost.
   */
  private wrote(): void {
    this.wroteAt = Date.now();
  }

  protected onTyped(words: string): void {
    this.typed.set(words);
    this.addError.set('');
  }

  /**
   * Puts what was typed on the list (RP.5.6): as the words alone, or — only when the cook pressed one of the offered
   * ingredients — as that ingredient, the words kept beside it.
   */
  protected async addTyped(match: IngredientMatch | null): Promise<void> {
    const list = this.list();
    if (!list || this.addBusy()) return;

    const text = tidy(this.typed());
    if (!text) {
      this.addError.set('Type what to add: anything at all, food or not.');
      this.focusTyped();
      return;
    }

    // A match is the cook's choice for these words and no others: one offered for words since changed is not sent.
    if (match && !this.matches().some((offered) => offered.key === match.key)) return;

    const ingredientKey = match?.key ?? null;
    const same = this.attempt && this.attempt.text === text && this.attempt.ingredientKey === ingredientKey;
    const attempt: TypedAttempt = same ? this.attempt! : { text, ingredientKey, key: pressKey() };
    this.attempt = attempt;

    this.addBusy.set(true);
    this.addError.set('');
    this.clearWords();
    this.wrote();
    const answer = await this.lists.addItem(this.slug, list.id, text, ingredientKey, attempt.key);
    this.addBusy.set(false);

    if (!answer.ok) {
      const problem = answer.problem;
      if (problem.fieldErrors['text'] || problem.code === 'household.shopping_list.ingredient_unknown.unprocessable') {
        this.addError.set(problem.fieldErrors['text']?.[0] ?? problem.title);
        this.focusTyped();
        return;
      }

      // A full list, a list gone: said above the list, as a refused tick is; the words stay to try elsewhere.
      this.refusedBy(problem);
      return;
    }

    this.attempt = null;
    this.show(answer.value.list);
    this.summaries.update((all) =>
      all.map((one) =>
        one.id === answer.value.list.id
          ? { ...one, toBuy: answer.value.list.toBuy, ticked: answer.value.list.ticked }
          : one,
      ),
    );
    this.typed.set('');
    this.offer.set({ words: '', items: [] });
    this.notice.set(match ? `Added ${text}, as ${match.name}.` : `Added ${text}.`);
    this.focusTyped();
  }

  private async suggest(words: string): Promise<void> {
    if (words.length < 2) {
      this.offer.set({ words: '', items: [] });
      return;
    }

    const answer = await this.catalog.suggest(words, MATCHES);
    if (tidy(this.typed()) !== words) return;
    this.offer.set({ words, items: answer.ok ? answer.value.items.slice(0, MATCHES) : [] });
  }

  /** Back to the field for the next thing: a list is typed in one thing after another. */
  private focusTyped(): void {
    this.host.nativeElement.querySelector<HTMLInputElement>('#typed-item')?.focus();
  }

  protected async load(): Promise<void> {
    this.listState.set('loading');
    this.problem.set(null);
    const mine = ++this.reads;

    // Its name for the head, read beside the list; a list that cannot be named is still a list.
    const slug = this.slug;
    void this.households
      .get(slug)
      .then((answer) => answer.ok && slug === this.slug && this.householdName.set(answer.value.name));

    void this.loadStores();
    const lists = await this.lists.lists(this.slug);
    if (!lists.ok) {
      this.problem.set(lists.problem);
      this.listState.set('error');
      return;
    }

    this.summaries.set(lists.value);

    // No list named: the household's first, at its own address, so the menu, a reload and a link all say which.
    if (this.listId === null && lists.value[0]) {
      void this.router.navigate(['/households', this.slug, 'shopping-lists', lists.value[0].id], { replaceUrl: true });
      return;
    }

    const read = this.listId ? await this.lists.get(this.slug, this.listId) : null;
    if (mine !== this.reads) return;

    // A list deleted since its address was kept: the household's first, said so rather than a dead end.
    const first = lists.value.find((one) => one.id !== this.listId);
    if (read && !read.ok && read.problem.code === 'household.shopping_list.not_found' && first) {
      this.notice.set(`That list is not here any more. This is ${first.name}.`);
      void this.router.navigate(['/households', this.slug, 'shopping-lists', first.id], { replaceUrl: true });
      return;
    }

    if (!read?.ok) {
      this.problem.set(read && !read.ok ? read.problem : null);
      this.listState.set('error');
      return;
    }

    this.show(read.value);
  }

  /** Another of the household's lists, at its own address. */
  protected chooseList(listId: string): void {
    if (listId !== this.list()?.id) void this.router.navigate(['/households', this.slug, 'shopping-lists', listId]);
  }

  protected async listAction(id: string): Promise<void> {
    const draft: ListDraft = id === 'delete' ? 'delete' : id === 'rename' ? 'rename' : 'new';
    const list = this.list();

    // What a delete takes is said from the list as it is now: somebody may have added to it since the page read it.
    if (draft === 'delete' && list) {
      const fresh = await this.lists.get(this.slug, list.id);
      if (fresh.ok) this.show(fresh.value);
    }

    this.listDraft.set(draft);
    this.listName.set(draft === 'rename' ? (this.list()?.name ?? '') : '');
    this.listProblem.set(null);
  }

  protected closeListDrawer(): void {
    if (!this.listBusy()) this.listDraft.set(null);
  }

  protected listNameError(): string {
    return this.listProblem()?.fieldErrors['name']?.[0] ?? '';
  }

  /** Names a new list and opens it, or renames this one. */
  protected async saveList(): Promise<void> {
    const draft = this.listDraft();
    const list = this.list();
    if ((draft !== 'new' && draft !== 'rename') || !list || this.listBusy()) return;

    const name = this.listName().trim();
    if (!name) {
      this.listProblem.set({
        status: 400,
        code: 'household.shopping_list.invalid',
        title: 'Give the list a name.',
        fieldErrors: { name: [`Give the list a name of at most ${LIST_NAME_LIMIT} characters.`] },
        retry: 'none',
      });
      return;
    }

    this.listBusy.set(true);
    this.listProblem.set(null);
    this.wrote();
    const answer =
      draft === 'new'
        ? await this.lists.createList(this.slug, name)
        : await this.lists.renameList(this.slug, list.id, name);
    this.listBusy.set(false);
    if (!answer.ok) {
      // A make that reached the server and whose answer was lost is refused, when tried again, as a taken name: when the
      // list by that name is new since the page read the lists, it is the one the cook made, and it is opened.
      if (draft === 'new' && answer.problem.code === 'household.shopping_list.name_taken.conflict') {
        const known = new Set(this.summaries().map((one) => one.id));
        const now = await this.lists.lists(this.slug);
        const made = now.ok
          ? now.value.find((one) => !known.has(one.id) && one.name.toLowerCase() === name.toLowerCase())
          : undefined;
        if (made) {
          this.listDraft.set(null);
          this.clearWords();
          this.notice.set(`${made.name} is made. Add a recipe to it from the recipe’s page.`);
          void this.router.navigate(['/households', this.slug, 'shopping-lists', made.id]);
          return;
        }
      }

      this.listProblem.set(answer.problem);
      return;
    }

    this.listDraft.set(null);
    this.clearWords();
    if (draft === 'new') {
      this.notice.set(`${answer.value.name} is made. Add a recipe to it from the recipe’s page.`);
      void this.router.navigate(['/households', this.slug, 'shopping-lists', answer.value.id]);
      return;
    }

    this.list.update((was) => (was ? { ...was, name: answer.value.name } : was));
    this.summaries.update((all) => all.map((one) => (one.id === answer.value.id ? answer.value : one)));
    this.notice.set(`The list is ${answer.value.name} now.`);
  }

  /** Deletes this list, once asked, and opens the household's first remaining one. */
  protected async deleteList(): Promise<void> {
    const list = this.list();
    if (this.listDraft() !== 'delete' || !list || this.listBusy()) return;

    this.listBusy.set(true);
    this.listProblem.set(null);
    this.wrote();
    const answer = await this.lists.deleteList(this.slug, list.id);
    this.listBusy.set(false);

    // Deleted already by somebody else is as deleted as the cook wanted.
    if (!answer.ok && answer.problem.code !== 'household.shopping_list.not_found') {
      this.listProblem.set(answer.problem);
      return;
    }

    this.listDraft.set(null);
    this.clearWords();
    this.notice.set(`${list.name} is deleted.`);
    const next = this.summaries().find((one) => one.id !== list.id);
    void this.router.navigate(
      next ? ['/households', this.slug, 'shopping-lists', next.id] : ['/households', this.slug, 'shopping-list'],
    );
  }

  /** The household's stores, for the "Shopping at" menu. A store that cannot be read leaves the list as it is. */
  protected async loadStores(): Promise<void> {
    const slug = this.slug;
    const answer = await this.storesApi.list(slug);
    if (slug === this.slug) this.stores.set(answer.ok ? answer.value : null);
  }

  /** The store the list is being shopped at: the server reads the list in its order and answers it. */
  protected async chooseStore(value: string): Promise<void> {
    const list = this.list();
    if (!list || value === (list.store?.id ?? NO_STORE)) return;

    this.clearWords();
    this.wrote();
    const answer = await this.lists.chooseStore(this.slug, list.id, value === NO_STORE ? null : value);
    if (!answer.ok) {
      this.refusedBy(answer.problem);
      if (answer.problem.status === 404) void this.loadStores();
      return;
    }

    this.show(answer.value);
    this.notice.set(answer.value.store ? `Shopping at ${answer.value.store.name}.` : 'In the catalogue’s aisle order.');
  }

  protected storeAction(id: string): void {
    const stores = this.stores();
    const chosen = this.list()?.store;
    if (!stores) return;

    const store = id === 'edit' && chosen ? stores.stores.find((candidate) => candidate.id === chosen.id) : undefined;
    this.draft.set(store ? { mode: 'edit', store } : { mode: 'new' });
    this.draftName.set(store?.name ?? '');
    this.draftOrder.set(store?.aisles ?? stores.catalogOrder);
    this.draftProblem.set(null);
    this.confirmingRemoval.set(false);
    this.moved.set('');
  }

  protected closeDrawer(): void {
    if (!this.draftBusy()) this.draft.set(null);
  }

  /** Moves an aisle one place up or down the draft, and keeps the focus on the button pressed, or its partner at an end. */
  protected move(index: number, by: -1 | 1): void {
    const order = [...this.draftOrder()];
    const to = index + by;
    if (to < 0 || to >= order.length) return;

    [order[index], order[to]] = [order[to], order[index]];
    this.draftOrder.set(order);
    this.moved.set(`${order[to].name} moved to ${to + 1} of ${order.length}.`);

    this.changes.detectChanges();
    const row = this.host.nativeElement.ownerDocument.querySelector<HTMLElement>(`[data-aisle="${order[to].key}"]`);
    const atEnd = (by === -1 && to === 0) || (by === 1 && to === order.length - 1);
    row?.querySelector<HTMLButtonElement>(`[data-move="${atEnd ? -by : by}"]`)?.focus();
  }

  protected nameError(): string {
    return this.draftProblem()?.fieldErrors['name']?.[0] ?? '';
  }

  /** Saves the drawer: a new store is made, ordered and chosen for the list; a store changed is saved against its version. */
  protected async saveStore(): Promise<void> {
    const draft = this.draft();
    const list = this.list();
    if (!draft || !list || this.draftBusy()) return;

    const name = this.draftName().trim();
    if (!name) {
      this.draftProblem.set({
        status: 400,
        code: 'household.store.invalid',
        title: 'Give the store a name.',
        fieldErrors: { name: ['Give the store a name of at most 60 characters.'] },
        retry: 'none',
      });
      return;
    }

    this.draftBusy.set(true);
    this.draftProblem.set(null);
    const order = this.draftOrder().map((aisle) => aisle.key);

    let store: Store | null = draft.mode === 'edit' ? draft.store : null;
    if (!store) {
      this.wrote();
      const made = await this.storesApi.create(this.slug, name);
      if (!made.ok) return this.draftRefused(made.problem);
      store = made.value;

      // Made: a retry after a refusal below changes this store rather than making a second.
      this.draft.set({ mode: 'edit', store });
    }

    this.wrote();
    const saved = await this.storesApi.update(this.slug, store.id, name, order, store.version);
    if (!saved.ok) return this.draftRefused(saved.problem);

    this.wrote();
    const read = await this.lists.chooseStore(this.slug, list.id, saved.value.id);
    this.draftBusy.set(false);
    this.draft.set(null);
    void this.loadStores();
    if (read.ok) this.show(read.value);
    this.notice.set(`${saved.value.name}’s aisle order is saved.`);
  }

  /** Takes the store away, once asked; a list shopped at it goes back to the catalogue's order. */
  protected async removeStore(): Promise<void> {
    const draft = this.draft();
    const list = this.list();
    if (draft?.mode !== 'edit' || !list || this.draftBusy()) return;

    this.draftBusy.set(true);
    this.wrote();
    const answer = await this.storesApi.remove(this.slug, draft.store.id);
    if (!answer.ok && answer.problem.code !== 'household.store.not_found') return this.draftRefused(answer.problem);

    this.draftBusy.set(false);
    this.draft.set(null);
    void this.loadStores();
    const read = await this.lists.get(this.slug, list.id);
    if (read.ok) this.show(read.value);
    this.notice.set(`${draft.store.name} is taken away. The list is in the catalogue’s aisle order.`);
  }

  private draftRefused(problem: Problem): void {
    this.draftBusy.set(false);
    this.draftProblem.set(problem);

    // Somebody changed the store meanwhile: their order is read in, and the cook decides again from it.
    if (problem.retry === 'reread') {
      void this.storesApi.list(this.slug).then((answer) => {
        const draft = this.draft();
        if (!answer.ok || draft?.mode !== 'edit') return;
        this.stores.set(answer.value);
        const fresh = answer.value.stores.find((candidate) => candidate.id === draft.store.id);
        if (fresh) {
          this.draft.set({ mode: 'edit', store: fresh });
          this.draftOrder.set(fresh.aisles);
        }
      });
    }
  }

  /** An entry's place on the page: its oldest line, which a tick does not change, so the row keeps its focus. */
  protected place(entry: ShoppingListEntry): string {
    return entry.from[0].lineId;
  }

  /** The row's words: the line's own, when its amount is in them, or the item's name. */
  protected words(item: ShoppingListItem, entry: ShoppingListEntry): string {
    return entry.words ?? item.name;
  }

  /** The server's amount, with its "about" when the server rounded a total far. */
  protected amount(entry: ShoppingListEntry): string {
    return entry.amount === null ? '' : entry.about ? `about ${entry.amount}` : entry.amount;
  }

  protected isPending(entry: ShoppingListEntry): boolean {
    return this.pending().has(this.place(entry));
  }

  protected async check(entry: ShoppingListEntry, checked: boolean): Promise<void> {
    const list = this.list();
    if (!list || this.isPending(entry)) return;

    this.clearWords();
    const focused = this.holdsFocus(entry);
    this.mark(entry, checked, list);
    this.hold(entry, true);

    // Drawn now, so a refusal that comes back before the next frame still moves the box back: the box was ticked by the
    // press itself, and a value the page never drew is one it cannot take back.
    this.changes.detectChanges();
    this.wrote();
    const answer = await this.lists.checkLines(this.slug, list.id, this.lineIds(entry), checked);
    this.hold(entry, false);

    if (!answer.ok) {
      this.mark(entry, entry.checked, this.list()!);
      this.refusedBy(answer.problem);
    } else {
      this.show(answer.value);
    }

    // The box is disabled while its change is on its way, which takes the focus off it; a keyboard user ticking down the
    // list gets it back on the same row, which a tick does not move.
    if (focused) this.focusRow(this.place(entry), 0);
  }

  protected async remove(item: ShoppingListItem, entry: ShoppingListEntry): Promise<void> {
    const list = this.list();
    if (!list || this.isPending(entry)) return;

    this.clearWords();
    const focused = this.holdsFocus(entry);
    const at = this.rows().findIndex((row) => row.dataset['entry'] === this.place(entry));
    this.hold(entry, true);
    this.wrote();
    const answer = await this.lists.removeLines(this.slug, list.id, this.lineIds(entry));
    this.hold(entry, false);

    // A line somebody else took off first is as gone as it was meant to be; the server says so by answering the list.
    // A refusal — the household left, the list gone — is said, and the page is read again.
    if (!answer.ok) {
      this.refusedBy(answer.problem);
      return;
    }

    // A total came from several recipes, and every one of their lines went with it: said, so nobody wonders where the
    // other recipe's milk went.
    this.show(answer.value);
    const recipes = new Set(entry.from.map((source) => source.recipe?.recipeId ?? source.lineId)).size;
    this.notice.set(
      recipes > 1
        ? `${this.words(item, entry)} is off the list, for all ${recipes} recipes.`
        : `${this.words(item, entry)} is off the list.`,
    );

    // The row and its button are gone: the focus goes to the row that took its place, or the one above the end.
    if (focused) this.focusRow(null, at);
  }

  /** Whether the focus is on this entry's row — its box or its remove button. */
  private holdsFocus(entry: ShoppingListEntry): boolean {
    const row = this.rows().find((candidate) => candidate.dataset['entry'] === this.place(entry));
    const active = row?.ownerDocument.activeElement ?? null;
    return !!row && !!active && row.contains(active);
  }

  /** Focuses a row's box once the page has drawn the answer: the row named, or the one at `at`, or the last. */
  private focusRow(place: string | null, at: number): void {
    this.changes.detectChanges();
    const rows = this.rows();
    const row =
      (place === null ? null : rows.find((candidate) => candidate.dataset['entry'] === place)) ??
      rows[Math.min(at, rows.length - 1)];
    row?.querySelector<HTMLInputElement>('input')?.focus();
  }

  private rows(): HTMLElement[] {
    return [...this.host.nativeElement.querySelectorAll<HTMLElement>('li[data-entry]')];
  }

  private show(list: ShoppingList): void {
    this.list.set(list);
    this.listState.set(list.items.length === 0 ? 'empty' : 'ready');
  }

  private lineIds(entry: ShoppingListEntry): readonly string[] {
    return entry.from.map((source) => source.lineId);
  }

  /** Puts an entry's tick where it should be, and the counts with it: a count of what the list shows, not arithmetic. */
  private mark(target: ShoppingListEntry, checked: boolean, list: ShoppingList): void {
    const items = list.items.map((item) => ({
      ...item,
      entries: item.entries.map((entry) => (entry.key === target.key ? { ...entry, checked } : entry)),
    }));
    const entries = items.flatMap((item) => item.entries);
    const ticked = entries.filter((entry) => entry.checked).length;
    this.list.set({ ...list, items, ticked, toBuy: entries.length - ticked });
  }

  private hold(entry: ShoppingListEntry, on: boolean): void {
    this.pending.update((was) => {
      const next = new Set(was);
      if (on) next.add(this.place(entry));
      else next.delete(this.place(entry));
      return next;
    });
  }

  private refusedBy(problem: Problem): void {
    this.refused.set(problem.title);
    if (problem.status === 404) void this.load();
  }

  private clearWords(): void {
    this.refused.set('');
    this.notice.set('');
    this.live.set('');
  }
}
