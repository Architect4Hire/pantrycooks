import {
  ChangeDetectionStrategy,
  ChangeDetectorRef,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCheckRowComponent,
  PcEmptyStateComponent,
  PcIconComponent,
  PcListShellComponent,
  PcListShellState,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcRuledListComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../models/account.models';
import { ShoppingList, ShoppingListEntry, ShoppingListItem } from '../../models/shopping-list.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';

/**
 * A household's shopping list (SL-01, RP.5.2), a **library**: everything to buy, with the amount the recipe page showed
 * and the recipe it came from, to tick off as it goes in the basket or take off altogether. Everybody in the household
 * may do both. The same ingredient from several recipes is one line, its total the server's (SL-02, RP.5.3), with each
 * recipe's own amount beside it; amounts that cannot be added up are lines of their own under the same name. Grouping by
 * aisle (RP.5.4), typed items (RP.5.6) and live updates (RP.5.7) arrive with their own prompts.
 *
 * A tick shows at once and is put back if the server refuses it, because a cook in a shop does not wait for a network
 * to see their own tick; what the server answers — the whole list, re-added — is what stays.
 */
@Component({
  selector: 'pc-shopping-list',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCheckRowComponent,
    PcEmptyStateComponent,
    PcIconComponent,
    PcListShellComponent,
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
  private readonly changes = inject(ChangeDetectorRef);
  private readonly route = inject(ActivatedRoute);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** The household in the address. A move to another household's list reuses this page, so it is read again then. */
  protected slug = '';

  protected readonly list = signal<ShoppingList | null>(null);
  protected readonly householdName = signal('');
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);
  /** What a tick or a removal came to, when it was refused. */
  protected readonly refused = signal('');
  protected readonly notice = signal('');
  /** Entries with a change on their way, by their oldest line, so a second press waits for the first. */
  protected readonly pending = signal<ReadonlySet<string>>(new Set());

  protected readonly summary = computed(() => {
    const list = this.list();
    if (!list) return '';
    const toBuy = list.toBuy === 1 ? '1 thing to buy' : `${list.toBuy} things to buy`;
    return list.ticked === 0 ? `${toBuy}.` : `${toBuy}, ${list.ticked} ticked off.`;
  });

  constructor() {
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      this.slug = params.get('slug') ?? '';
      this.list.set(null);
      this.householdName.set('');
      void this.load();
    });
  }

  protected async load(): Promise<void> {
    this.listState.set('loading');
    this.problem.set(null);

    // Its name for the head, read beside the list; a list that cannot be named is still a list.
    const slug = this.slug;
    void this.households
      .get(slug)
      .then((answer) => answer.ok && slug === this.slug && this.householdName.set(answer.value.name));

    const lists = await this.lists.lists(this.slug);
    const first = lists.ok ? lists.value[0] : undefined;
    const read = first ? await this.lists.get(this.slug, first.id) : null;
    if (!read?.ok) {
      this.problem.set(!lists.ok ? lists.problem : read && !read.ok ? read.problem : null);
      this.listState.set('error');
      return;
    }

    this.show(read.value);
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
  }
}
