import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcBadgeComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCardGridComponent,
  PcChipComponent,
  PcChipGroupComponent,
  PcChoiceGroupComponent,
  PcChoiceOption,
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
  PcSelectFieldComponent,
  PcStatusPillComponent,
  PcToolbarComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../../models/account.models';
import {
  EDITORIAL_KINDS,
  EDITORIAL_STATES,
  EditorialItem,
  EditorialItemDetail,
  EditorialKind,
  EditorialMove,
  EditorialState,
} from '../../../../models/editorial.models';
import { EditorialApiService } from '../../../../services/editorial-api.service';
import { KIND_WORDS, STATE_WORDS, VERB_SENTENCES, VERB_WORDS, deskRefusal, kindTone, stateTone } from '../cms-words';

/**
 * The editorial desk (AD-01, RP.4.1), a library: the head, a toolbar to choose a state and a kind, and the pieces a
 * page at a time, newest change first, with "Load more". Opening one, and writing a new one, open a drawer — a piece
 * is not part of this page's own form (`.claude/rules/frontend.md`, "Page shapes").
 *
 * **Every button here is the server's answer.** Each piece arrives with `available` — what this caller may do to it
 * next, worked out from the workflow and their own roles — and `editable`. The page draws them and decides nothing:
 * a page that worked out for itself which moves a state allows would be a second copy of the workflow, and the second
 * copy is the one a writer would be judged by.
 *
 * A piece's own page arrives with its body: an article's blocks are RP.4.4's, and three fields do not need a page.
 */
@Component({
  selector: 'pc-cms-desk',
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
    PcChoiceGroupComponent,
    PcDrawerComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcFieldComponent,
    PcFormSectionComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSelectFieldComponent,
    PcStatusPillComponent,
    PcToolbarComponent,
  ],
  templateUrl: './cms-desk.component.html',
  styleUrl: './cms-desk.component.scss',
})
export class CmsDeskComponent {
  private readonly api = inject(EditorialApiService);

  protected readonly states = EDITORIAL_STATES;
  protected readonly kinds = EDITORIAL_KINDS;
  protected readonly kindWords = KIND_WORDS;
  protected readonly stateWords = STATE_WORDS;
  protected readonly verbWords = VERB_WORDS;
  protected readonly verbSentences = VERB_SENTENCES;
  protected readonly kindTone = kindTone;
  protected readonly stateTone = stateTone;

  protected readonly state = signal<EditorialState | null>(null);
  protected readonly kind = signal<EditorialKind | null>(null);
  protected readonly items = signal<readonly EditorialItem[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);

  protected readonly loadingMore = signal(false);
  protected readonly moreProblem = signal<Problem | null>(null);
  /** Said once a page has arrived: how many are shown, and whether there are more. */
  protected readonly summary = signal('');
  /** What the page just did, said once in its one place for it. */
  protected readonly notice = signal('');

  /** The piece open in the drawer, or null when it is shut. */
  protected readonly open = signal<EditorialItemDetail | null>(null);
  /** The move being taken — the server's own row, requirements and all — or null while the drawer only shows the piece. */
  protected readonly move = signal<EditorialMove | null>(null);
  protected readonly note = signal('');
  protected readonly publishAt = signal('');
  protected readonly working = signal(false);
  protected readonly moveProblem = signal<Problem | null>(null);
  /**
   * Why the drawer could not read the piece in full, where it could not. The list's own row is still drawn, so this
   * is the degraded state: without it a writer would be shown a piece with no editor's note and no way to tell that
   * from a piece nobody has asked anything of.
   */
  protected readonly detailProblem = signal<Problem | null>(null);

  /** The new piece's drawer, which has no piece behind it yet. */
  protected readonly writing = signal(false);
  protected readonly newKind = signal<EditorialKind>('article');
  protected readonly title = signal('');
  protected readonly slug = signal('');
  protected readonly standfirst = signal('');

  /**
   * What has been typed about a piece and not yet sent, by piece id: the editor's words, and the fields of a draft
   * being changed. Kept so that closing the drawer — by Escape, by the scrim or by Close — destroys nothing the
   * server cannot answer again (`.claude/rules/frontend.md`: unsaved edits survive a recoverable error).
   *
   * The drawer does not yet *ask* before discarding, which `DESIGN-SYSTEM.md` wants through `ConfirmService`; that
   * service does not exist in this workspace, so no page can, and the prompt that builds it takes this over.
   */
  private readonly typed = new Map<string, { title: string; slug: string; standfirst: string; note: string }>();

  /** The new piece's own fields, kept while its drawer is shut so a cancelled draft is not retyped. */
  private newPiece: { title: string; slug: string; standfirst: string } | null = null;

  protected readonly filtered = computed(() => this.state() !== null || this.kind() !== null);
  protected readonly errorMessage = computed(() => deskRefusal(this.problem(), 'The desk could not be loaded.'));
  protected readonly moveMessage = computed(() => deskRefusal(this.moveProblem(), 'That could not be done.'));
  protected readonly moreMessage = computed(() => deskRefusal(this.moreProblem(), 'The next page could not be read.'));
  protected readonly detailMessage = computed(() =>
    deskRefusal(this.detailProblem(), 'The rest of this piece could not be read.'),
  );

  /** The moves the server offered, as the library's choice group takes them. */
  protected readonly moveOptions = computed<readonly PcChoiceOption[]>(() =>
    (this.open()?.item.available ?? []).map((move) => ({
      value: move.verb,
      label: VERB_WORDS[move.verb],
      hint: VERB_SENTENCES[move.verb],
    })),
  );

  /** Which of them is picked, as the choice group reports it: one value, or none. */
  protected readonly chosen = computed<readonly string[]>(() => {
    const move = this.move();
    return move ? [move.verb] : [];
  });
  protected readonly fieldError = computed(() => (field: string) => this.moveProblem()?.fieldErrors[field]?.[0] ?? '');

  /**
   * What is wrong with the fields as a whole, where the server refused the piece itself rather than one field — and
   * nothing while a move is being taken, because then the refusal is about the move and is said beside its button.
   */
  protected readonly sectionProblem = computed(() => {
    const refused = this.moveProblem();
    if (!refused || this.move() !== null) return '';
    return Object.keys(refused.fieldErrors).length > 0 ? '' : deskRefusal(refused, 'That could not be saved.');
  });

  /** Newest request wins: an answer to a filter the desk has since changed is dropped. */
  private generation = 0;

  constructor() {
    void this.load();
  }

  protected showState(state: EditorialState | null): void {
    if (this.state() === state) return;
    this.state.set(state);
    void this.load();
  }

  protected showKind(kind: string): void {
    this.kind.set(kind === '' ? null : (kind as EditorialKind));
    void this.load();
  }

  protected clearFilters(): void {
    this.state.set(null);
    this.kind.set(null);
    void this.load();
  }

  protected write(): void {
    // What was typed before and not written comes back, rather than being retyped.
    const kept = this.newPiece;
    this.title.set(kept?.title ?? '');
    this.slug.set(kept?.slug ?? '');
    this.standfirst.set(kept?.standfirst ?? '');
    this.moveProblem.set(null);
    this.notice.set('');
    this.writing.set(true);
  }

  protected closeWriting(): void {
    const title = this.title().trim();
    const slug = this.slug().trim();
    const standfirst = this.standfirst().trim();

    this.newPiece =
      title === '' && slug === '' && standfirst === ''
        ? null
        : { title: this.title(), slug: this.slug(), standfirst: this.standfirst() };

    this.writing.set(false);
    this.moveProblem.set(null);
  }

  protected async create(): Promise<void> {
    if (this.working()) return;

    this.working.set(true);
    this.moveProblem.set(null);

    const standfirst = this.standfirst().trim();
    const created = await this.api.create(
      this.newKind(),
      this.title().trim(),
      this.slug().trim(),
      standfirst === '' ? null : standfirst,
    );

    this.working.set(false);

    if (!created.ok) {
      this.moveProblem.set(created.problem);
      return;
    }

    this.newPiece = null;
    this.writing.set(false);
    this.notice.set(`Draft written: ${created.value.item.title}.`);
    void this.load();
  }

  protected async show(item: EditorialItem): Promise<void> {
    this.move.set(null);
    this.moveProblem.set(null);
    this.detailProblem.set(null);
    this.notice.set('');
    this.publishAt.set('');

    // What was typed about this piece and not sent comes back with it; otherwise the fields start as the piece
    // stands, so a draft can be changed in the drawer it is read in. A piece the server says is not editable shows
    // them as facts instead.
    const kept = this.typed.get(item.id);
    this.note.set(kept?.note ?? '');
    this.title.set(kept?.title ?? item.title);
    this.slug.set(kept?.slug ?? item.slug);
    this.standfirst.set(kept?.standfirst ?? item.summary ?? '');

    // Opened with what the list already holds, so the drawer draws at once; the editor's note arrives beside it.
    this.open.set({ item, reviewNote: null });
    await this.readDetail(item.id);
  }

  /** Reads the piece in full into the drawer, and says so where it could not. */
  private async readDetail(id: string): Promise<void> {
    const detail = await this.api.get(id);
    if (this.open()?.item.id !== id) return;

    if (detail.ok) {
      this.detailProblem.set(null);
      this.open.set(detail.value);
      return;
    }

    this.detailProblem.set(detail.problem);
  }

  protected retryDetail(): void {
    const open = this.open();
    if (open) void this.readDetail(open.item.id);
  }

  protected closeDrawer(): void {
    const open = this.open();

    if (open !== null) {
      const changed =
        this.note().trim().length > 0 ||
        this.title() !== open.item.title ||
        this.slug() !== open.item.slug ||
        this.standfirst() !== (open.item.summary ?? '');

      if (changed) {
        this.typed.set(open.item.id, {
          title: this.title(),
          slug: this.slug(),
          standfirst: this.standfirst(),
          note: this.note(),
        });
      } else {
        this.typed.delete(open.item.id);
      }
    }

    this.open.set(null);
    this.move.set(null);
    this.moveProblem.set(null);
    this.detailProblem.set(null);
  }

  /** The choice group reports a value; the move itself — requirements and all — is the server's own row for it. */
  protected chooseByVerb(picked: readonly string[]): void {
    const verb = picked[0];
    this.move.set(this.open()?.item.available.find((move) => move.verb === verb) ?? null);
    this.moveProblem.set(null);
  }

  protected async take(): Promise<void> {
    const open = this.open();
    const move = this.move();
    if (!open || !move || this.working()) return;

    const note = this.note().trim();

    this.working.set(true);
    this.moveProblem.set(null);

    const moved = await this.api.move(
      open.item.id,
      open.item.version,
      move.verb,
      note === '' ? null : note,
      move.needsInstant ? this.instant() : null,
    );

    this.working.set(false);

    if (!moved.ok) {
      await this.refuse(moved.problem, open.item.id);
      return;
    }

    const item = moved.value.item;

    this.typed.delete(item.id);
    this.note.set('');
    this.publishAt.set('');
    this.open.set(null);
    this.move.set(null);
    this.notice.set(`${this.verbWords[move.verb]}: ${item.title} is now ${this.stateWords[item.state].toLowerCase()}.`);

    this.items.update((items) => items.map((row) => (row.id === item.id ? item : row)));
    void this.reload();
  }

  /**
   * The instant the field holds, as an instant: a local time from a `datetime-local`, sent as the moment the
   * browser is in. Null where the field is empty or holds something that is not a time, so the server answers on
   * its own field rather than the page throwing.
   */
  private instant(): string | null {
    const at = this.publishAt().trim();
    if (at === '') return null;

    const when = new Date(at);
    return Number.isNaN(when.getTime()) ? null : when.toISOString();
  }

  /**
   * Says why a write was refused and, where the server says to read the record again, does so — so a stale version
   * is a sentence *and* a way forward rather than a dead end (`.claude/rules/api-contract.md`, the `retry` advice).
   */
  private async refuse(problem: Problem, id: string): Promise<void> {
    this.moveProblem.set(problem);

    if (problem.retry === 'reread') {
      await this.readDetail(id);
      this.move.set(null);
      void this.reload();
    }
  }

  protected async save(): Promise<void> {
    const open = this.open();
    if (!open || this.working()) return;

    this.working.set(true);
    this.moveProblem.set(null);

    const standfirst = this.standfirst().trim();
    const saved = await this.api.save(
      open.item.id,
      open.item.version,
      this.title().trim(),
      this.slug().trim(),
      standfirst === '' ? null : standfirst,
    );

    this.working.set(false);

    if (!saved.ok) {
      await this.refuse(saved.problem, open.item.id);
      return;
    }

    this.typed.delete(saved.value.item.id);
    this.open.set(saved.value);
    this.notice.set(`Saved: ${saved.value.item.title}.`);
    this.items.update((items) => items.map((row) => (row.id === saved.value.item.id ? saved.value.item : row)));
  }

  /** Reads the page again without emptying it: the piece that just moved stays on screen rather than becoming a skeleton. */
  private reload(): Promise<void> {
    return this.load(true);
  }

  protected async load(quiet = false): Promise<void> {
    const generation = ++this.generation;
    if (!quiet || this.items().length === 0) this.listState.set('loading');
    this.problem.set(null);
    this.moreProblem.set(null);

    const page = await this.api.list(this.state(), this.kind(), null);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.problem.set(page.problem);
      this.listState.set('error');
      return;
    }

    this.items.set(page.value.items);
    this.nextCursor.set(page.value.nextCursor);
    this.listState.set(page.value.items.length === 0 ? 'empty' : 'ready');
    this.summarise();
  }

  protected async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor || this.loadingMore()) return;
    const generation = this.generation;

    this.loadingMore.set(true);
    this.moreProblem.set(null);
    const page = await this.api.list(this.state(), this.kind(), cursor);
    this.loadingMore.set(false);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.moreProblem.set(page.problem);
      return;
    }

    this.items.update((items) => [...items, ...page.value.items]);
    this.nextCursor.set(page.value.nextCursor);
    this.summarise();
  }

  private summarise(): void {
    const count = this.items().length;
    const noun = count === 1 ? 'piece' : 'pieces';
    this.summary.set(this.nextCursor() ? `Showing the first ${count} ${noun}.` : `Showing ${count} ${noun}.`);
  }
}
