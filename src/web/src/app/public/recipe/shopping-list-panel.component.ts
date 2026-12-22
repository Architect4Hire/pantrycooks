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
import { ShoppingList } from '../../models/shopping-list.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { SessionService } from '../../services/session.service';
import { ShoppingListsApiService } from '../../services/shopping-lists-api.service';
import { SIGN_IN_HREF } from './kitchen-panel.component';

type PanelState = 'idle' | 'loading' | 'failed' | 'ready';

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
  protected readonly slug = signal<string | null>(null);
  protected readonly list = signal<ShoppingList | null>(null);
  protected readonly notice = signal('');

  protected readonly household = computed(() => this.mine().find((one) => one.slug === this.slug()) ?? null);
  protected readonly listHref = computed(() => {
    const slug = this.slug();
    return slug ? `/app/households/${encodeURIComponent(slug)}/shopping-list` : null;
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
    const remembered = this.last.get();
    const start = answer.value.households.find((one) => one.slug === remembered) ?? answer.value.households[0];
    if (!start) {
      this.state.set('failed');
      return;
    }

    this.state.set((await this.openHousehold(start.slug)) ? 'ready' : 'failed');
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
    this.picked.update((was) => {
      const next = new Set(was);
      if (on) next.add(lineId);
      else next.delete(lineId);
      return next;
    });
  }

  protected async choose(slug: string): Promise<void> {
    if (slug === this.slug()) return;

    // The drawer says the household chosen, at once: no list is offered until that household's has been read, so Add
    // can never write to the one the cook has just turned away from.
    this.slug.set(slug);
    this.list.set(null);
    this.switching.set(true);
    this.problem.set(null);
    const opened = await this.openHousehold(slug);
    this.switching.set(false);
    if (!opened && this.slug() === slug) {
      this.problem.set({
        status: 0,
        code: 'household.unavailable',
        title: 'That household’s list could not be opened. Try again, or choose another.',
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
    this.last.set(slug);
    this.open.set(false);
    const name = this.household()?.name ?? 'your household';
    this.notice.set(`Added ${answer.value.added} to the list for ${name}.`);
  }

  /** Reads the household's list, and makes it the panel's. False when it could not be read. */
  private async openHousehold(slug: string): Promise<boolean> {
    const lists = await this.lists.lists(slug);
    const first = lists.ok ? lists.value[0] : undefined;
    if (!first) return false;

    const read = await this.lists.get(slug, first.id);

    // A slower answer for a household the cook has since turned away from is not shown.
    if (!read.ok || (this.slug() !== null && this.slug() !== slug)) return false;

    this.slug.set(slug);
    this.list.set(read.value);
    return true;
  }
}
