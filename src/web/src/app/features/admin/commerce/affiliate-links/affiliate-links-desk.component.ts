import { DOCUMENT, DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
} from '@angular/core';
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
  PcComboboxComponent,
  PcComboboxOption,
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
  PcSearchFieldComponent,
  PcSelectFieldComponent,
  PcStatusPillComponent,
  PcToolbarComponent,
} from '@pantry-cooks/ui';
import { debounceTime, distinctUntilChanged, skip } from 'rxjs';

import { Outcome, Problem } from '../../../../models/account.models';
import {
  AFFILIATE_LIMITS,
  AFFILIATE_SUBJECT_KINDS,
  AffiliateLinkCreate,
  AffiliateStateFilter,
  AffiliateSubject,
  AffiliateSubjectKind,
  DeskAffiliateLink,
} from '../../../../models/affiliate.models';
import { AffiliateDeskApiService } from '../../../../services/affiliate-desk-api.service';
import { KIND_WORDS, affiliateRefusal, whereShown } from './affiliate-words';

const FILTERS: readonly { readonly value: AffiliateStateFilter; readonly label: string }[] = [
  { value: 'all', label: 'All' },
  { value: 'active', label: 'On' },
  { value: 'off', label: 'Off' },
];

/** What has been typed about one link and not yet sent. */
interface Typed {
  readonly kind: AffiliateSubjectKind;
  readonly subject: PcComboboxOption | null;
  readonly product: string;
  readonly retailer: string;
  readonly url: string;
}

const EMPTY: Typed = { kind: 'equipment', subject: null, product: '', retailer: '', url: '' };

/**
 * The affiliate links (GR-09, RP.4.6), a **library**: the products recipe pages and articles link to, each for one piece
 * of equipment or one ingredient, a page at a time. Adding one and changing one open a drawer, because neither is part of
 * this page's own form.
 *
 * Any of the four editorial roles reads it, because an article's writer picks a link; only an editor changes one. Which
 * link a recipe page shows, whether this person may change one and whether what it is for is still offered are the
 * server's answers (`onRecipes`, `editable`, `subjectOffered`).
 */
@Component({
  selector: 'pc-affiliate-links-desk',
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
    PcComboboxComponent,
    PcDrawerComponent,
    PcEmptyStateComponent,
    PcFactComponent,
    PcFactsComponent,
    PcFieldComponent,
    PcFormSectionComponent,
    PcListShellComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSearchFieldComponent,
    PcSelectFieldComponent,
    PcStatusPillComponent,
    PcToolbarComponent,
  ],
  templateUrl: './affiliate-links-desk.component.html',
  styleUrl: './affiliate-links-desk.component.scss',
})
export class AffiliateLinksDeskComponent {
  private readonly api = inject(AffiliateDeskApiService);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);

  protected readonly filters = FILTERS;
  protected readonly kinds = AFFILIATE_SUBJECT_KINDS;
  protected readonly kindWords = KIND_WORDS;
  protected readonly limits = AFFILIATE_LIMITS;
  protected readonly whereShown = whereShown;

  // ---- The library ---------------------------------------------------------------------------------------------

  protected readonly query = signal('');
  protected readonly kind = signal<AffiliateSubjectKind | null>(null);
  protected readonly state = signal<AffiliateStateFilter>('all');
  protected readonly links = signal<readonly DeskAffiliateLink[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  /** Whether this person may add a link: the server's answer with the list. */
  protected readonly editable = signal(false);
  protected readonly listState = signal<PcListShellState>('loading');
  protected readonly problem = signal<Problem | null>(null);
  protected readonly loadingMore = signal(false);
  protected readonly moreProblem = signal<Problem | null>(null);
  /** Said once a page has arrived: how many are shown, and whether there are more. */
  protected readonly summary = signal('');
  /** What the page just did, said once in its one place for it. */
  protected readonly notice = signal('');

  protected readonly filtered = computed(
    () => this.query().trim() !== '' || this.kind() !== null || this.state() !== 'all',
  );
  protected readonly errorMessage = computed(() => affiliateRefusal(this.problem(), 'The links could not be loaded.'));
  protected readonly moreMessage = computed(() =>
    affiliateRefusal(this.moreProblem(), 'The next page could not be read.'),
  );

  // ---- The drawer: a new link, or the one that is open -----------------------------------------------------------

  protected readonly drawer = signal<'shut' | 'new' | 'link'>('shut');
  protected readonly open = signal<DeskAffiliateLink | null>(null);

  protected readonly subjectKind = signal<AffiliateSubjectKind>('equipment');
  protected readonly subject = signal<PcComboboxOption | null>(null);
  protected readonly subjectQuery = signal('');
  protected readonly subjects = signal<readonly AffiliateSubject[]>([]);
  protected readonly subjectsFailed = signal(false);
  protected readonly product = signal('');
  protected readonly retailer = signal('');
  protected readonly url = signal('');

  protected readonly subjectOptions = computed<readonly PcComboboxOption[]>(() =>
    this.subjects().map((subject) => ({ id: subject.id, label: subject.name, detail: subject.key })),
  );

  /** Which change is on its way, so its own button is the busy one and no other can be pressed meanwhile. */
  protected readonly working = signal<'save' | 'state' | null>(null);
  protected readonly writeProblem = signal<Problem | null>(null);
  protected readonly writeMessage = computed(() => affiliateRefusal(this.writeProblem(), 'That could not be saved.'));
  protected readonly mayWrite = computed(() =>
    this.drawer() === 'new' ? this.editable() : this.open()?.editable === true,
  );

  /**
   * What has been typed about a link and not yet sent, by link id, with the new one under ''. Kept so that closing a
   * drawer — by Escape, by the scrim or by Close — destroys nothing (`.claude/rules/frontend.md`).
   */
  private readonly typed = new Map<string, Typed>();

  /** Newest request wins: an answer to a filter or a word the editor has since changed is dropped. */
  private listGeneration = 0;
  private subjectGeneration = 0;

  constructor() {
    const destroyRef = inject(DestroyRef);
    toObservable(this.query)
      .pipe(skip(1), debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(destroyRef))
      .subscribe(() => void this.load());
    toObservable(this.subjectQuery)
      .pipe(skip(1), debounceTime(250), distinctUntilChanged(), takeUntilDestroyed(destroyRef))
      .subscribe((words) => {
        if (this.drawer() !== 'shut' && words !== this.subject()?.label) void this.findSubjects(words);
      });

    void this.load();
  }

  protected fieldError(path: string): string {
    return this.writeProblem()?.fieldErrors[path]?.[0] ?? '';
  }

  // ---- The library ---------------------------------------------------------------------------------------------

  protected filterByKind(value: string): void {
    this.kind.set(value === 'equipment' || value === 'ingredient' ? value : null);
    void this.load();
  }

  protected filterByState(state: AffiliateStateFilter): void {
    if (this.state() === state) return;
    this.state.set(state);
    void this.load();
  }

  protected clearFilters(): void {
    this.query.set('');
    this.kind.set(null);
    this.state.set('all');
    void this.load();
  }

  /** Reads the first page again. `quiet` keeps the cards on screen while it does, after a change made here. */
  protected async load(quiet = false): Promise<void> {
    const generation = ++this.listGeneration;
    if (!quiet || this.links().length === 0) this.listState.set('loading');
    this.problem.set(null);
    this.moreProblem.set(null);

    const page = await this.api.list(this.state(), this.kind(), this.query(), null);
    if (generation !== this.listGeneration) return;

    if (!page.ok) {
      this.problem.set(page.problem);
      this.listState.set('error');
      return;
    }

    this.links.set(page.value.links);
    this.nextCursor.set(page.value.nextCursor);
    this.editable.set(page.value.editable);
    this.listState.set(page.value.links.length === 0 ? 'empty' : 'ready');
    this.summarise();
  }

  protected async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor || this.loadingMore()) return;
    const generation = this.listGeneration;
    const firstNew = this.links().length;

    this.loadingMore.set(true);
    this.moreProblem.set(null);
    const page = await this.api.list(this.state(), this.kind(), this.query(), cursor);
    this.loadingMore.set(false);
    if (generation !== this.listGeneration) return;

    if (!page.ok) {
      this.moreProblem.set(page.problem);
      return;
    }

    this.links.update((links) => [...links, ...page.value.links]);
    this.nextCursor.set(page.value.nextCursor);
    this.summarise();

    // The first new card takes focus, once it has been drawn, so the editor carries on reading where the list grew.
    afterNextRender(() => this.document.querySelectorAll<HTMLElement>('.link-open')[firstNew]?.focus(), {
      injector: this.injector,
    });
  }

  private summarise(): void {
    const count = this.links().length;
    const noun = count === 1 ? 'link' : 'links';
    this.summary.set(this.nextCursor() ? `Showing the first ${count} ${noun}.` : `Showing ${count} ${noun}.`);
  }

  // ---- Opening and closing ---------------------------------------------------------------------------------------

  protected add(event: Event): void {
    this.start(event, null);
    this.fill(this.typed.get('') ?? EMPTY);
    this.drawer.set('new');
    void this.findSubjects(this.subjectQuery());
  }

  protected openLink(link: DeskAffiliateLink, event: Event): void {
    this.start(event, link);
    this.fill(this.typed.get(link.id) ?? typedFrom(link));
    this.drawer.set('link');
    if (link.editable) void this.findSubjects('');
  }

  protected closeDrawer(): void {
    if (this.working()) return;
    const open = this.open();
    this.keep(open);
    this.shut();
  }

  private start(event: Event, link: DeskAffiliateLink | null): void {
    // A click does not focus a button in every browser; the drawer gives focus back to whatever held it.
    (event.currentTarget as HTMLElement | null)?.focus();
    this.notice.set('');
    this.writeProblem.set(null);
    this.subjects.set([]);
    this.open.set(link);
  }

  private shut(): void {
    this.subjectGeneration++;
    this.drawer.set('shut');
    this.writeProblem.set(null);
  }

  /** Remembers what was typed where it differs from what the server holds, and forgets it where it does not. */
  private keep(link: DeskAffiliateLink | null): void {
    const typed = this.current();
    if (same(typed, link ? typedFrom(link) : EMPTY)) this.typed.delete(link?.id ?? '');
    else this.typed.set(link?.id ?? '', typed);
  }

  // ---- What it is for ----------------------------------------------------------------------------------------------

  protected chooseKind(value: string): void {
    const kind = value === 'ingredient' ? 'ingredient' : 'equipment';
    if (kind === this.subjectKind()) return;
    this.subjectKind.set(kind);
    this.subject.set(null);
    this.subjectQuery.set('');
    this.subjects.set([]);
    void this.findSubjects('');
  }

  /** What the catalogue offers for what was typed: a picker, so nothing that is not offered can be sent. */
  private async findSubjects(words: string): Promise<void> {
    const generation = ++this.subjectGeneration;
    const found = await this.api.subjects(this.subjectKind(), words);
    if (generation !== this.subjectGeneration) return;
    this.subjectsFailed.set(!found.ok);
    this.subjects.set(found.ok ? found.value : []);
  }

  // ---- Changes ---------------------------------------------------------------------------------------------------

  protected async save(): Promise<void> {
    const open = this.open();
    const link: AffiliateLinkCreate = {
      subjectKind: this.subjectKind(),
      subjectId: this.subject()?.id ?? null,
      product: this.product(),
      retailer: this.retailer(),
      url: this.url(),
    };

    const saved = await this.run('save', () =>
      open ? this.api.save(open.id, { ...link, version: open.version }) : this.api.create(link),
    );
    if (!saved) return;

    this.typed.delete(open?.id ?? '');
    this.shut();
    this.notice.set(open ? `Saved ${saved.product}.` : `Added ${saved.product}. ${whereShown(saved)}`);
    void this.load(true);
  }

  protected async setState(to: 'active' | 'off'): Promise<void> {
    const open = this.open();
    if (!open) return;

    const changed = await this.run('state', () =>
      to === 'off' ? this.api.turnOff(open.id, open.version) : this.api.turnOn(open.id, open.version),
    );
    if (!changed) return;

    // What was typed and not saved stays typed: turning a link off is not a decision about its words.
    this.keep(changed);
    this.shut();
    this.notice.set(
      to === 'off'
        ? `Turned off ${changed.product}. No recipe or article shows it from now on.`
        : `${changed.product} is on again. ${whereShown(changed)}`,
    );
    void this.load(true);
  }

  /**
   * One change at a time, answered with what the server now holds, or null when it refused — said in the drawer, with
   * everything typed still there. A link somebody else changed first is read again, so the next try is from what it is.
   */
  private async run(
    what: 'save' | 'state',
    change: () => Promise<Outcome<DeskAffiliateLink>>,
  ): Promise<DeskAffiliateLink | null> {
    if (this.working()) return null;

    this.working.set(what);
    this.writeProblem.set(null);
    const outcome = await change();
    this.working.set(null);
    if (outcome.ok) return outcome.value;

    this.writeProblem.set(outcome.problem);
    const open = this.open();
    if (outcome.problem.retry === 'reread' && open) {
      const latest = await this.api.get(open.id);
      if (latest.ok && this.open()?.id === open.id) this.open.set(latest.value);
    }
    return null;
  }

  private current(): Typed {
    return {
      kind: this.subjectKind(),
      subject: this.subject(),
      product: this.product(),
      retailer: this.retailer(),
      url: this.url(),
    };
  }

  private fill(typed: Typed): void {
    this.subjectKind.set(typed.kind);
    this.subject.set(typed.subject);
    this.subjectQuery.set(typed.subject?.label ?? '');
    this.product.set(typed.product);
    this.retailer.set(typed.retailer);
    this.url.set(typed.url);
  }
}

const typedFrom = (link: DeskAffiliateLink): Typed => ({
  kind: link.subjectKind,
  subject: { id: link.subjectId, label: link.subject },
  product: link.product,
  retailer: link.retailer,
  url: link.url,
});

const same = (one: Typed, other: Typed): boolean =>
  one.kind === other.kind &&
  one.subject?.id === other.subject?.id &&
  one.product === other.product &&
  one.retailer === other.retailer &&
  one.url === other.url;
