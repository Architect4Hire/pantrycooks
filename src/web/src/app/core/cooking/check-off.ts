import { isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject, signal } from '@angular/core';

const PREFIX = 'pc-checked:';

/**
 * The ingredient lines a cook has ticked off while prepping (RP.2.5, CK-05): **purely local** — kept per recipe in
 * session storage for the tab, shared by the recipe page and cook mode, and never sent anywhere.
 *
 * The server renders every line unchecked, because it has no tab to read; a page calls {@link load} after render,
 * so the checks come back once the page is in the browser. A recipe's lines are its own ids, so a check survives a
 * change of serving count or measuring system, which rewrite a line's amount but not the line.
 */
@Injectable({ providedIn: 'root' })
export class CheckOff {
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly checked = signal<Readonly<Record<string, readonly string[]>>>({});

  /** Reads the tab's checks for a recipe. After render only; on the server it does nothing. */
  load(recipeId: string): void {
    if (!this.browser || recipeId in this.checked()) return;
    let saved: unknown = [];
    try {
      saved = JSON.parse(sessionStorage.getItem(PREFIX + recipeId) ?? '[]');
    } catch {
      saved = [];
    }
    const lines = Array.isArray(saved) ? saved.filter((line): line is string => typeof line === 'string') : [];
    this.checked.update((all) => ({ ...all, [recipeId]: lines }));
  }

  isChecked(recipeId: string, lineId: string): boolean {
    return this.checked()[recipeId]?.includes(lineId) ?? false;
  }

  /** How many of the recipe's lines are ticked off. */
  count(recipeId: string): number {
    return this.checked()[recipeId]?.length ?? 0;
  }

  set(recipeId: string, lineId: string, checked: boolean): void {
    // Never write over checks this page has not read: a recipe reached by an in-app link may not be loaded yet.
    this.load(recipeId);
    const now = this.checked()[recipeId] ?? [];
    const next = checked ? [...now.filter((line) => line !== lineId), lineId] : now.filter((line) => line !== lineId);
    this.write(recipeId, next);
  }

  clear(recipeId: string): void {
    this.write(recipeId, []);
  }

  private write(recipeId: string, lines: readonly string[]): void {
    this.checked.update((all) => ({ ...all, [recipeId]: lines }));
    if (!this.browser) return;
    try {
      if (lines.length === 0) sessionStorage.removeItem(PREFIX + recipeId);
      else sessionStorage.setItem(PREFIX + recipeId, JSON.stringify(lines));
    } catch {
      // Storage refused: the checks still hold for this page.
    }
  }
}
