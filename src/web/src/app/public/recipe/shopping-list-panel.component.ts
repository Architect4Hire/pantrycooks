import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  PLATFORM_ID,
  afterNextRender,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  PcButtonComponent,
  PcCheckboxComponent,
  PcDrawerComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcSkeletonComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { LastHousehold } from '../../core/household/last-household';
import { Problem } from '../../models/account.models';
import { HouseholdSummary } from '../../models/household.models';
import { MeasuringSystem, RecipeLine } from '../../models/recipe.models';
import { ShoppingList, ShoppingListSummary } from '../../models/shopping-list.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { SessionService } from '../../services/session.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';
import { SIGN_IN_HREF } from './kitchen-panel.component';

type PanelState = 'idle' | 'loading' | 'failed' | 'ready';

/** One list the drawer may add to, with the household it is in: its value is `slug/listId` (RP.5.5). */
interface ListChoice {
  readonly value: string;
  readonly slug: string;
  readonly listId: string;
  readonly name: string;
}

/** A household's lists, as the drawer groups them. */
interface HouseholdLists {
  readonly household: HouseholdSummary;
  readonly lists: readonly ListChoice[];
}

/** The line as the page shows it: the scaled measure and the rest of the author's words, or the author's text. */
export function shownWords(line: RecipeLine): string {
  return line.scaled?.state === 'scaled' && line.scaled.amount !== null
    ? `${line.scaled.amount} ${line.scaled.rest ?? ''}`.trim()
    : line.text;
}

/**
 * A press's idempotency key. `randomUUID` exists only on a secure origin, and a phone on a local address is not one, so
 * random bytes stand in for it there.
 */
export function pressKey(): string {
  const crypto = globalThis.crypto;
  if (typeof crypto.randomUUID === 'function') return crypto.randomUUID();
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) => byte.toString(16).padStart(2, '0')).join('');
}

/** "Nothing to buy yet", "1 thing to buy", "12 things to buy": the server's count in words. */
export function toBuyWords(count: number): string {
  return count === 0 ? 'Nothing to buy yet' : `${count} ${count === 1 ? 'thing' : 'things'} to buy`;
}

/**
 * The recipe page's shopping list card (SL-01, RP.5.2): how much is on the household's list, whether this recipe is on
 * it already, and a drawer that puts the recipe's lines on it — every line ticked but the ones the author marked
 * optional, at the serving count and in the units the page shows (PC-414).
 *
 * **Nothing personal on the server.** The server draws the signed-out card for everyone (`.claude/rules/seo-ssr.md`);
 * the household and its list are read in the browser, after render. The lines are never sent: the page sends which
 * ones, and Household reads them from Recipes, so nothing the browser says becomes a line.
 */
@Component({
  selector: 'pc-shopping-list-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    PcButtonComponent,
    PcCheckboxComponent,
    PcDrawerComponent,
    PcFieldComponent,
    PcNoticeComponent,
    PcSkeletonComponent,
    PcTopicCardComponent,
  ],
  templateUrl: './shopping-list-panel.component.html',
  styleUrl: './shopping-list-panel.component.scss',
})
export class ShoppingListPanelComponent {
  readonly recipeId = input.required<string>();
  readonly title = input.required<string>();
  /** The ingredient lines as the page shows them now. */
  readonly lines = input.required<readonly RecipeLine[]>();
  /** The serving count on screen when it is not the recipe's own; null otherwise. */
  readonly servings = input<number | null>(null);
  /** The measuring system on screen when it is not the recipe's own; null otherwise. */
  readonly units = input<MeasuringSystem | null>(null);

  private readonly sessions = inject(SessionService);
  private readonly households = inject(HouseholdsApiService);
  private readonly lists = inject(ShoppingListsApiService);
  private readonly last = inject(LastHousehold);

  protected readonly signInHref = SIGN_IN_HREF;
  protected readonly shownWords = shownWords;
  protected readonly toBuyWords = toBuyWords;

  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly state = signal<PanelState>('idle');

  /** Signed out until the session says otherwise, whatever was read before: a session that ends takes the list with it. */
  protected readonly mode = computed(() =>
    this.sessions.session().status !== 'signed-in' ? 'signed-out' : this.state() === 'idle' ? 'loading' : this.state(),
  );
  protected readonly mine = signal<readonly HouseholdSummary[]>([]);
  /** Every list in every household the cook is in, grouped by household (RP.5.5). */
  protected readonly choices = signal<readonly HouseholdLists[]>([]);
  /** The list the drawer adds to, as `slug/listId`. */
  protected readonly chosen = signal<string | null>(null);
  protected readonly list = signal<ShoppingList | null>(null);
  protected readonly notice = signal('');
  /** Some household's lists could not be read, so the choice is short of them; said rather than hidden. */
  protected readonly partial = signal(false);

  protected readonly slug = computed(() => this.chosen()?.split('/')[0] ?? null);
  protected readonly household = computed(() => this.mine().find((one) => one.slug === this.slug()) ?? null);
  protected readonly listCount = computed(() => this.choices().reduce((count, group) => count + group.lists.length, 0));
  protected readonly listHref = computed(() => {
    const [slug, listId] = this.chosen()?.split('/') ?? [];
    return slug && listId
      ? `/app/households/${encodeURIComponent(slug)}/shopping-lists/${encodeURIComponent(listId)}`
      : null;
  });
  /** How many of this recipe's lines are on the list already: the server's count. */
  protected readonly alreadyOn = computed(
    () => this.list()?.recipes.find((recipe) => recipe.recipeId === this.recipeId())?.lines ?? 0,
  );

  // ---- The drawer ---------------------------------------------------------------------------------------------------

  protected readonly open = signal(false);
  protected readonly picked = signal<ReadonlySet<string>>(new Set());
  protected readonly adding = signal(false);
  protected readonly switching = signal(false);
  protected readonly problem = signal<Problem | null>(null);
  /** The press's own key, made when the drawer opens: a second press adds nothing more. */
  private key = '';

  protected readonly count = computed(() => this.lines().filter((line) => this.picked().has(line.id)).length);
  protected readonly addWords = computed(() => {
    const count = this.count();
    return count === 0 ? 'Choose something to add' : `Add ${count} to the list`;
  });

  constructor() {
    // Only in the browser: the server has no session, so it draws the signed-out card for everyone. The list is read the
    // first time the session is known to be signed in, which may be after this card was drawn.
    afterNextRender(() => void this.sessions.ensureChecked());
    effect(() => {
      if (this.browser && this.sessions.session().status === 'signed-in' && untracked(() => this.state() === 'idle')) {
        void this.load();
      }
    });
  }

  protected async load(): Promise<void> {
    this.state.set('loading');
    const answer = await this.households.list();
    if (!answer.ok) {
      this.state.set('failed');
      return;
    }

    this.mine.set(answer.value.households);

    // Each household's lists, side by side; a household whose lists cannot be read is left out of the choice.
    const groups = await Promise.all(
      answer.value.households.map(async (household) => {
        const lists = await this.lists.lists(household.slug);
        return {
          household,
          lists: lists.ok ? lists.value.map((list) => this.choiceOf(household.slug, list)) : [],
        };
      }),
    );
    this.choices.set(groups.filter((group) => group.lists.length > 0));
    this.partial.set(groups.some((group) => group.lists.length === 0));

    // The list used last on this browser; one remembered from before named lists, or since deleted, is its household's
    // first, and only a household nothing is remembered of starts on the first household's.
    const remembered = this.last.get();
    const rememberedSlug = remembered?.split('/')[0];
    const all = this.choices().flatMap((group) => group.lists);
    const start =
      all.find((choice) => choice.value === remembered) ??
      all.find((choice) => choice.slug === rememberedSlug) ??
      all[0];
    if (!start) {
      this.state.set('failed');
      return;
    }

    this.state.set((await this.openList(start)) ? 'ready' : 'failed');
  }

  protected startAdding(): void {
    if (this.lines().length === 0) return;
    this.picked.set(
      new Set(
        this.lines()
          .filter((line) => !line.optional)
          .map((line) => line.id),
      ),
    );
    this.problem.set(null);
    this.notice.set('');
    this.key = pressKey();
    this.open.set(true);
  }

  protected toggle(lineId: string, on: boolean): void {
    // What would be sent has changed, so a press after this is a new one: the key of a failed earlier press would be
    // refused by the server as the same key for a different request.
    this.key = pressKey();
    this.picked.update((was) => {
      const next = new Set(was);
      if (on) next.add(lineId);
      else next.delete(lineId);
      return next;
    });
  }

  protected async choose(value: string): Promise<void> {
    const choice = this.choices()
      .flatMap((group) => group.lists)
      .find((one) => one.value === value);
    if (!choice || value === this.chosen()) return;

    // The drawer says the list chosen, at once: nothing is offered until that list has been read, so Add can never
    // write to the one the cook has just turned away from.
    this.chosen.set(value);
    this.list.set(null);
    this.key = pressKey();
    this.switching.set(true);
    this.problem.set(null);
    const opened = await this.openList(choice);
    this.switching.set(false);
    if (!opened && this.chosen() === value) {
      this.problem.set({
        status: 0,
        code: 'household.unavailable',
        title: 'That list could not be opened. Try again, or choose another.',
        fieldErrors: {},
        retry: 'later',
      });
    }
  }

  protected async add(): Promise<void> {
    const slug = this.slug();
    const list = this.list();
    if (!slug || !list || this.adding() || this.switching() || this.count() === 0) return;

    this.adding.set(true);
    this.problem.set(null);
    const answer = await this.lists.addRecipe(
      slug,
      list.id,
      {
        recipeId: this.recipeId(),
        servings: this.servings(),
        units: this.units(),
        lineIds: this.lines()
          .filter((line) => this.picked().has(line.id))
          .map((line) => line.id),
      },
      this.key,
    );
    this.adding.set(false);

    if (!answer.ok) {
      this.problem.set(answer.problem);
      return;
    }

    this.list.set(answer.value.list);
    this.last.set(`${slug}/${list.id}`);
    this.open.set(false);
    this.notice.set(`Added ${answer.value.added} to ${answer.value.list.name}.`);
  }

  private choiceOf(slug: string, list: ShoppingListSummary): ListChoice {
    return { value: `${slug}/${list.id}`, slug, listId: list.id, name: list.name };
  }

  /** Reads one list, and makes it the panel's. False when it could not be read. */
  private async openList(choice: ListChoice): Promise<boolean> {
    const read = await this.lists.get(choice.slug, choice.listId);

    // A slower answer for a list the cook has since turned away from is not shown.
    if (!read.ok || (this.chosen() !== null && this.chosen() !== choice.value)) return false;

    this.chosen.set(choice.value);
    this.list.set(read.value);
    return true;
  }
}
