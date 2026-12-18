import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcBadgeComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCardGridComponent,
  PcCheckboxComponent,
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
  PcStatusPillComponent,
  PcToolbarComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../../models/account.models';
import { CONTRIBUTOR_ORIGINS, ContributorOrigin, DeskContributor } from '../../../../models/contributor.models';
import { EDITORIAL_STATES, EditorialState } from '../../../../models/editorial.models';
import { EditorialApiService } from '../../../../services/editorial-api.service';
import { STATE_WORDS, deskRefusal, stateTone } from '../cms-words';
import { ORIGIN_HINTS, ORIGIN_WORDS, originTone } from './contributor-words';

/**
 * The desk's contributors (ED-09, RP.4.3), a **library**: the pages whose names go under a piece's title, a page at a
 * time, newest change first. Writing one and changing one open a drawer — a contributor's page is not part of this
 * page's own form (`.claude/rules/frontend.md`, "Page shapes").
 *
 * **This page writes a contributor's fields; the desk moves their page.** A contributor's page is a piece of
 * editorial content, so it goes through the one workflow — a writer drafts it, an editor passes it, a publisher
 * publishes it — and every move is taken on the desk, where every other piece's is. Two places to take one move
 * would be two answers to "what may happen to this next" (PC-363).
 *
 * **A page is what a byline links to, and only once it is published.** The server says so: until then a byline shows
 * the name and no link, and `/contributors/<address>` is a 404. The page draws that and decides nothing.
 */
@Component({
  selector: 'pc-cms-contributors',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe,
    RouterLink,
    PcBackLinkComponent,
    PcBadgeComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCardGridComponent,
    PcCheckboxComponent,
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
    PcStatusPillComponent,
    PcToolbarComponent,
  ],
  templateUrl: './contributors.component.html',
  styleUrl: './contributors.component.scss',
})
export class ContributorsComponent {
  private readonly api = inject(EditorialApiService);

  protected readonly states = EDITORIAL_STATES;
  protected readonly stateWords = STATE_WORDS;
  protected readonly originWords = ORIGIN_WORDS;
  protected readonly stateTone = stateTone;
  protected readonly originTone = originTone;

  /** The origins the server offers, as the library's choice group takes them. */
  protected readonly originOptions: readonly PcChoiceOption[] = CONTRIBUTOR_ORIGINS.map((origin) => ({
    value: origin,
    label: ORIGIN_WORDS[origin],
    hint: ORIGIN_HINTS[origin],
  }));

  protected readonly state = signal<EditorialState | null>(null);
  protected readonly contributors = signal<readonly DeskContributor[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);

  protected readonly loadingMore = signal(false);
  protected readonly moreProblem = signal<Problem | null>(null);
  /** Said once a page has arrived: how many are shown, and whether there are more. */
  protected readonly summary = signal('');
  /** What the page just did, said once in its one place for it. */
  protected readonly notice = signal('');

  /** The contributor open in the drawer, or null when it is shut. */
  protected readonly open = signal<DeskContributor | null>(null);
  /** The new contributor's drawer, which has no page behind it yet. */
  protected readonly writing = signal(false);

  protected readonly name = signal('');
  protected readonly slug = signal('');
  protected readonly bio = signal('');
  protected readonly origin = signal<ContributorOrigin>('staff');
  protected readonly externalUrl = signal('');
  protected readonly mine = signal(false);

  protected readonly working = signal(false);
  protected readonly writeProblem = signal<Problem | null>(null);

  /**
   * What has been typed about a contributor and not yet sent, by page id, and what was typed about a new one. Kept so
   * that closing a drawer — by Escape, by the scrim or by Close — destroys nothing
   * (`.claude/rules/frontend.md`: unsaved edits survive a recoverable error). The drawer does not yet *ask* before
   * discarding, which wants `ConfirmService`; that service does not exist in this workspace, so no page can.
   */
  private readonly typed = new Map<string, Typed>();
  private newContributor: Typed | null = null;

  protected readonly errorMessage = computed(() =>
    deskRefusal(this.problem(), 'The contributors could not be loaded.'),
  );
  protected readonly moreMessage = computed(() => deskRefusal(this.moreProblem(), 'The next page could not be read.'));
  protected readonly writeMessage = computed(() => deskRefusal(this.writeProblem(), 'That could not be saved.'));
  protected readonly fieldError = computed(() => (field: string) => this.writeProblem()?.fieldErrors[field]?.[0] ?? '');

  /** Which origin is picked, as the choice group reports it. */
  protected readonly chosenOrigin = computed<readonly string[]>(() => [this.origin()]);

  /** Whether the drawer on screen may be written: the server's answer, never a state this page reads. */
  protected readonly editable = computed(() => this.writing() || this.open()?.item.editable === true);

  /**
   * Whether this caller may change whose byline the page is. Whose it is, is **that account's own to set and to let
   * go**: a page another account holds is left exactly as it is, and the form does not offer the choice. Without
   * this, an editor fixing a colleague's title would send `mine: false` and un-claim their byline as a side effect
   * — which the server now refuses as well, so neither side is the only thing standing between a claim and a save.
   */
  protected readonly mayClaim = computed(() => {
    const open = this.open();
    return this.writing() || open === null || open.mine || !open.claimed;
  });

  /** Newest request wins: an answer to a filter the page has since changed is dropped. */
  private generation = 0;

  constructor() {
    void this.load();
  }

  protected show(state: EditorialState | null): void {
    if (this.state() === state) return;
    this.state.set(state);
    void this.load();
  }

  protected write(): void {
    this.fill(this.newContributor ?? { name: '', slug: '', bio: '', origin: 'staff', externalUrl: '', mine: false });
    this.writeProblem.set(null);
    this.notice.set('');
    this.writing.set(true);
  }

  protected openContributor(contributor: DeskContributor): void {
    this.writeProblem.set(null);
    this.notice.set('');

    const kept = this.typed.get(contributor.item.id);
    this.fill(
      kept ?? {
        name: contributor.item.title,
        slug: contributor.item.slug,
        bio: contributor.item.summary ?? '',
        origin: contributor.origin,
        externalUrl: contributor.externalUrl ?? '',
        mine: contributor.mine,
      },
    );
    this.open.set(contributor);
  }

  protected closeDrawer(): void {
    const open = this.open();

    if (open) {
      const typed = this.current();
      const unchanged =
        typed.name === open.item.title &&
        typed.slug === open.item.slug &&
        typed.bio === (open.item.summary ?? '') &&
        typed.origin === open.origin &&
        typed.externalUrl === (open.externalUrl ?? '') &&
        (!this.mayClaim() || typed.mine === open.mine);

      if (unchanged) this.typed.delete(open.item.id);
      else this.typed.set(open.item.id, typed);
    }

    if (this.writing()) {
      const typed = this.current();
      const empty = typed.name === '' && typed.slug === '' && typed.bio === '' && typed.externalUrl === '';
      this.newContributor = empty ? null : typed;
    }

    this.open.set(null);
    this.writing.set(false);
    this.writeProblem.set(null);
  }

  /** The choice group reports a value; an unknown one is ignored rather than written. */
  protected chooseOrigin(picked: readonly string[]): void {
    const origin = picked[0];
    if (origin && (CONTRIBUTOR_ORIGINS as readonly string[]).includes(origin)) {
      this.origin.set(origin as ContributorOrigin);
    }
    this.writeProblem.set(null);
  }

  protected async create(): Promise<void> {
    if (this.working()) return;

    this.working.set(true);
    this.writeProblem.set(null);

    const typed = this.current();
    const created = await this.api.createContributor({
      name: typed.name.trim(),
      slug: typed.slug.trim(),
      bio: blank(typed.bio),
      origin: typed.origin,
      externalUrl: blank(typed.externalUrl),
      mine: typed.mine,
    });

    this.working.set(false);

    if (!created.ok) {
      this.writeProblem.set(created.problem);
      return;
    }

    this.newContributor = null;
    this.writing.set(false);
    this.notice.set(`Page written: ${created.value.item.title}. An editor passes it before it is public.`);
    void this.load();
  }

  protected async save(): Promise<void> {
    const open = this.open();
    if (!open || this.working()) return;

    this.working.set(true);
    this.writeProblem.set(null);

    const typed = this.current();
    const saved = await this.api.saveContributor(open.item.id, {
      version: open.item.version,
      name: typed.name.trim(),

      // The address on screen, never a blank: an omitted slug keeps the current one, and sending nothing by accident
      // would be a URL nobody meant to keep.
      slug: typed.slug.trim(),
      bio: blank(typed.bio),
      origin: typed.origin,
      externalUrl: blank(typed.externalUrl),

      // Null leaves whose byline it is alone, which is what every save about a page that is somebody else's sends.
      mine: this.mayClaim() ? typed.mine : null,
    });

    this.working.set(false);

    if (!saved.ok) {
      this.writeProblem.set(saved.problem);
      if (saved.problem.retry === 'reread') await this.reread(open.item.id);
      return;
    }

    this.typed.delete(saved.value.item.id);
    this.open.set(saved.value);
    this.notice.set(`Saved: ${saved.value.item.title}.`);
    this.contributors.update((rows) => rows.map((row) => (row.item.id === saved.value.item.id ? saved.value : row)));
  }

  /** Reads the page again where the server said to, so a stale version is a sentence *and* a way forward. */
  private async reread(id: string): Promise<void> {
    const read = await this.api.getContributor(id);
    if (!read.ok || this.open()?.item.id !== id) return;

    this.open.set(read.value);
    this.contributors.update((rows) => rows.map((row) => (row.item.id === id ? read.value : row)));
  }

  protected async load(quiet = false): Promise<void> {
    const generation = ++this.generation;
    if (!quiet || this.contributors().length === 0) this.listState.set('loading');
    this.problem.set(null);
    this.moreProblem.set(null);

    const page = await this.api.listContributors(this.state(), null);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.problem.set(page.problem);
      this.listState.set('error');
      return;
    }

    this.contributors.set(page.value.contributors);
    this.nextCursor.set(page.value.nextCursor);
    this.listState.set(page.value.contributors.length === 0 ? 'empty' : 'ready');
    this.summarise();
  }

  protected async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor || this.loadingMore()) return;
    const generation = this.generation;

    this.loadingMore.set(true);
    this.moreProblem.set(null);
    const page = await this.api.listContributors(this.state(), cursor);
    this.loadingMore.set(false);
    if (generation !== this.generation) return;

    if (!page.ok) {
      this.moreProblem.set(page.problem);
      return;
    }

    this.contributors.update((rows) => [...rows, ...page.value.contributors]);
    this.nextCursor.set(page.value.nextCursor);
    this.summarise();
  }

  private summarise(): void {
    const shown = this.contributors().length;
    const noun = shown === 1 ? 'contributor' : 'contributors';
    this.summary.set(shown === 0 ? '' : `Showing ${shown} ${noun}${this.nextCursor() ? ', and there are more' : ''}.`);
  }

  private current(): Typed {
    return {
      name: this.name(),
      slug: this.slug(),
      bio: this.bio(),
      origin: this.origin(),
      externalUrl: this.externalUrl(),
      mine: this.mine(),
    };
  }

  private fill(typed: Typed): void {
    this.name.set(typed.name);
    this.slug.set(typed.slug);
    this.bio.set(typed.bio);
    this.origin.set(typed.origin);
    this.externalUrl.set(typed.externalUrl);
    this.mine.set(typed.mine);
  }
}

/** What has been typed about one contributor and not yet sent. */
interface Typed {
  readonly name: string;
  readonly slug: string;
  readonly bio: string;
  readonly origin: ContributorOrigin;
  readonly externalUrl: string;
  readonly mine: boolean;
}

const blank = (value: string): string | null => (value.trim() === '' ? null : value.trim());
