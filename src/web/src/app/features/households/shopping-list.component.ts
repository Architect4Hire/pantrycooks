import { ChangeDetectionStrategy, ChangeDetectorRef, Component, computed, inject, signal } from '@angular/core';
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
import { ShoppingList, ShoppingListLine } from '../../models/shopping-list.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';

/** The answer for a line somebody else has already taken off. */
const LINE_GONE = 'household.shopping_list.line.not_found';

/**
 * A household's shopping list (SL-01, RP.5.2), a **library**: every line, with the amount the recipe page showed and the
 * recipe it came from, to tick off as it goes in the basket or take off altogether. Everybody in the household may do
 * both. Grouping by aisle (RP.5.4), typed items (RP.5.6) and live updates (RP.5.7) arrive with their own prompts.
 *
 * A tick shows at once and is put back if the server refuses it, because a cook in a shop does not wait for a network
 * to see their own tick; what the server answers is what stays.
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
  /** The household in the address. A move to another household's list reuses this page, so it is read again then. */
  protected slug = '';

  protected readonly list = signal<ShoppingList | null>(null);
  protected readonly householdName = signal('');
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);
  /** What a tick or a removal came to, when it was refused. */
  protected readonly refused = signal('');
  protected readonly notice = signal('');
  /** Lines with a change on its way, so a second press waits for the first. */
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

    this.list.set(read.value);
    this.listState.set(read.value.lines.length === 0 ? 'empty' : 'ready');
  }

  protected isPending(line: ShoppingListLine): boolean {
    return this.pending().has(line.id);
  }

  protected async check(line: ShoppingListLine, checked: boolean): Promise<void> {
    const list = this.list();
    if (!list || this.isPending(line)) return;

    this.clearWords();
    this.place(line.id, checked, list);
    this.hold(line.id, true);

    // Drawn now, so a refusal that comes back before the next frame still moves the box back: the box was ticked by the
    // press itself, and a value the page never drew is one it cannot take back.
    this.changes.detectChanges();
    const answer = await this.lists.check(this.slug, list.id, line.id, checked);
    this.hold(line.id, false);

    if (!answer.ok) {
      this.place(line.id, line.checked, this.list()!);
      this.refusedBy(answer.problem);
      return;
    }

    this.place(line.id, answer.value.checked, this.list()!);
  }

  protected async remove(line: ShoppingListLine): Promise<void> {
    const list = this.list();
    if (!list || this.isPending(line)) return;

    this.clearWords();
    this.hold(line.id, true);
    const answer = await this.lists.remove(this.slug, list.id, line.id);
    this.hold(line.id, false);

    // Taken off already, by somebody else: what was asked for is done. Any other refusal — the household left, the list
    // gone — is said, and the page is read again.
    if (!answer.ok && answer.problem.code !== LINE_GONE) {
      this.refusedBy(answer.problem);
      return;
    }

    const lines = this.list()!.lines.filter((kept) => kept.id !== line.id);
    this.list.set(this.counted({ ...this.list()!, lines }));
    this.notice.set(`${line.label} is off the list.`);
    if (lines.length === 0) this.listState.set('empty');
  }

  /** Puts a line's tick where it should be, and the counts with it. The counts are of what the list holds. */
  private place(lineId: string, checked: boolean, list: ShoppingList): void {
    this.list.set(
      this.counted({ ...list, lines: list.lines.map((line) => (line.id === lineId ? { ...line, checked } : line)) }),
    );
  }

  /** The two figures, as the list on screen has them: a count of lines, not arithmetic about any of them. */
  private counted(list: ShoppingList): ShoppingList {
    const ticked = list.lines.filter((line) => line.checked).length;
    return { ...list, ticked, toBuy: list.lines.length - ticked };
  }

  private hold(lineId: string, on: boolean): void {
    this.pending.update((was) => {
      const next = new Set(was);
      if (on) next.add(lineId);
      else next.delete(lineId);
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
