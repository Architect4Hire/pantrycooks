import { isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, computed, inject, signal } from '@angular/core';

import { Problem } from '../../models/account.models';
import { RecipeBoxEntry, RecipeBoxSaveState } from '../../models/recipe-box.models';
import { RecipeBoxApiService } from '../../services/recipe-box-api.service';
import { SessionService } from '../../services/session.service';

/** What a page knows about one recipe's place in the box. */
export interface SaveState {
  readonly saved: boolean;
  readonly folderId: string | null;
  readonly hasNote: boolean;
}

/**
 * What the pages with save buttons on them know about the account's recipe box (RP.1.19, BR-03): the recipe page's
 * panel and every `pc-recipe-card` on the home, hub and search pages read it, and the save toggles write through it.
 *
 * **The state is the server's.** A card's `saved` is `null` until the server has answered — which is what hides the
 * toggle for a visitor who is not signed in, and for everyone during the server's render, since the SSR host never
 * has a session (`.claude/rules/seo-ssr.md`). A page asks about the recipes it is showing in one call, through
 * `watch`, and a toggle's answer is what sets the new state: nothing is assumed and then corrected.
 *
 * One store for the application, so two cards for one recipe — a search result and the rail — never disagree, and
 * a page already asked about does not ask again.
 */
@Injectable({ providedIn: 'root' })
export class RecipeBoxStore {
  private readonly api = inject(RecipeBoxApiService);
  private readonly session = inject(SessionService);

  /**
   * Whether this is the browser. On the server there is no session to ask about and no box to read
   * (`.claude/rules/seo-ssr.md`), so the store answers `null` for everything and asks nothing — which is what keeps
   * a public page's server HTML the same for every visitor.
   */
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));

  /** What the server has said about each recipe asked about; absent means not answered for yet. */
  private readonly states = signal<ReadonlyMap<string, SaveState>>(new Map());
  private readonly working = signal<ReadonlySet<string>>(new Set());
  private readonly lastProblem = signal<Problem | null>(null);

  /** Which recipes have been asked about, so a second page does not ask again. */
  private readonly asked = new Set<string>();
  private reading: Promise<void> | null = null;

  /** Whether a save button may be drawn at all: only for a signed-in person, and only in the browser. */
  readonly signedIn = computed(() => this.browser && this.session.session().status === 'signed-in');

  /** What went wrong with the last save or removal, for the page to say. Cleared when the next one starts. */
  readonly problem = this.lastProblem.asReadonly();

  /**
   * Whether this account has saved the recipe: `null` while nobody knows — not signed in, or not answered for yet —
   * which is what `pc-recipe-card`'s `saved` hides its toggle on.
   */
  saved(recipeId: string): boolean | null {
    if (!this.signedIn()) return null;
    const state = this.states().get(recipeId);
    return state ? state.saved : this.asked.has(recipeId) ? false : null;
  }

  /** Whether a save or a removal of this recipe is in flight, for a button's `busy`. */
  busy(recipeId: string): boolean {
    return this.working().has(recipeId);
  }

  /** What the server said about one recipe, or null while nobody knows. */
  state(recipeId: string): SaveState | null {
    return this.signedIn() ? (this.states().get(recipeId) ?? null) : null;
  }

  /**
   * Asks the server about the recipes a page is showing, in one call, skipping any it has asked about already.
   * Does nothing for a visitor who is not signed in: there is no box to ask about, and no identity to ask with.
   */
  async watch(recipeIds: readonly string[]): Promise<void> {
    if (!this.browser || recipeIds.length === 0) return;

    await this.session.ensureChecked();
    if (!this.signedIn()) return;

    const wanted = [...new Set(recipeIds)].filter((recipeId) => !this.asked.has(recipeId));
    if (wanted.length === 0) return;

    // One read at a time, so two rows of cards arriving together make one call each rather than racing.
    const previous = this.reading ?? Promise.resolve();
    this.reading = previous.then(() => this.read(wanted));
    await this.reading;
  }

  /**
   * Saves the recipe, or takes it out of the box — whichever its state is not. The answer is what sets the new
   * state; a refusal leaves the old one and is reported in `problem`.
   */
  async toggle(recipeId: string, folderId: string | null = null): Promise<void> {
    if (!this.signedIn() || this.busy(recipeId)) return;

    const saved = this.saved(recipeId) === true;
    this.lastProblem.set(null);
    this.mark(recipeId, true);

    if (saved) {
      const removed = await this.api.unsave(recipeId);
      this.mark(recipeId, false);

      if (!removed.ok) {
        this.lastProblem.set(removed.problem);
        return;
      }

      this.asked.add(recipeId);
      this.write(recipeId, { saved: false, folderId: null, hasNote: false });
      return;
    }

    const put = await this.api.save(recipeId, folderId);
    this.mark(recipeId, false);

    if (!put.ok) {
      this.lastProblem.set(put.problem);
      return;
    }

    this.asked.add(recipeId);
    this.write(recipeId, fromEntry(put.value));
  }

  /** Records an entry a page read for itself — the box page's own list — so its cards agree with the rail's. */
  remember(entries: readonly RecipeBoxEntry[]): void {
    const next = new Map(this.states());
    for (const entry of entries) {
      this.asked.add(entry.recipeId);
      next.set(entry.recipeId, fromEntry(entry));
    }
    this.states.set(next);
  }

  /** Records that a recipe is no longer in the box — the box page removed it. */
  forget(recipeId: string): void {
    this.asked.add(recipeId);
    this.write(recipeId, { saved: false, folderId: null, hasNote: false });
  }

  private async read(recipeIds: readonly string[]): Promise<void> {
    const answer = await this.api.getSaveStates(recipeIds);
    if (!answer.ok) return;

    // Every recipe asked about is now answered for: the ones the server named are saved, and the rest are not.
    for (const recipeId of recipeIds) this.asked.add(recipeId);

    const next = new Map(this.states());
    for (const recipeId of recipeIds) next.set(recipeId, { saved: false, folderId: null, hasNote: false });
    for (const state of answer.value) next.set(state.recipeId, fromState(state));
    this.states.set(next);
  }

  private write(recipeId: string, state: SaveState): void {
    const next = new Map(this.states());
    next.set(recipeId, state);
    this.states.set(next);
  }

  private mark(recipeId: string, busy: boolean): void {
    const next = new Set(this.working());
    if (busy) next.add(recipeId);
    else next.delete(recipeId);
    this.working.set(next);
  }
}

function fromEntry(entry: RecipeBoxEntry): SaveState {
  return { saved: true, folderId: entry.folderId, hasNote: entry.note !== null };
}

function fromState(state: RecipeBoxSaveState): SaveState {
  return { saved: true, folderId: state.folderId, hasNote: state.hasNote };
}
