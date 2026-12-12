import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  RecipeBoxEntry,
  RecipeBoxFolder,
  RecipeBoxFolders,
  RecipeBoxNote,
  RecipeBoxPage,
  RecipeBoxSaveState,
  decodeRecipeBoxEntry,
  decodeRecipeBoxFolder,
  decodeRecipeBoxFolders,
  decodeRecipeBoxNote,
  decodeRecipeBoxPage,
  decodeRecipeBoxSaveStates,
} from '../models/recipe-box.models';
import { anyBody, call } from './gateway-call';

const BASE = '/api/v1/me/recipe-box';

/**
 * Recipes' recipe-box routes, through the gateway (RP.1.19, BR-03). Every one is the session's account's: the
 * account is the cookie's, and nothing here sends or receives one.
 *
 * Browser only. The SSR host never has a session (`.claude/rules/seo-ssr.md`), so a public page draws its save
 * control after it hydrates and never from the server's HTML.
 */
@Injectable({ providedIn: 'root' })
export class RecipeBoxApiService {
  private readonly http = inject(HttpClient);

  /** One page of the box. `folder` is a folder's id, `unsorted`, or null for the whole box. */
  getBox(folder: string | null, cursor: string | null, limit?: number): Promise<Outcome<RecipeBoxPage>> {
    const query = new URLSearchParams();
    if (folder) query.set('folder', folder);
    if (cursor) query.set('cursor', cursor);
    if (limit !== undefined) query.set('limit', String(limit));
    const suffix = query.size === 0 ? '' : `?${query}`;
    return call(this.http.get<unknown>(`${BASE}${suffix}`), decodeRecipeBoxPage);
  }

  getFolders(): Promise<Outcome<RecipeBoxFolders>> {
    return call(this.http.get<unknown>(`${BASE}/folders`), decodeRecipeBoxFolders);
  }

  createFolder(name: string): Promise<Outcome<RecipeBoxFolder>> {
    return call(this.http.post<unknown>(`${BASE}/folders`, { name }), decodeRecipeBoxFolder);
  }

  renameFolder(folderId: string, version: number, name: string): Promise<Outcome<RecipeBoxFolder>> {
    return call(
      this.http.put<unknown>(`${BASE}/folders/${encodeURIComponent(folderId)}`, { version, name }),
      decodeRecipeBoxFolder,
    );
  }

  /** Deletes a folder. Every recipe on it stays in the box and becomes unsorted. */
  deleteFolder(folderId: string): Promise<Outcome<true>> {
    return call(this.http.delete<unknown>(`${BASE}/folders/${encodeURIComponent(folderId)}`), anyBody);
  }

  /**
   * Which of these recipes the account has saved. One call for a whole page of cards; a recipe missing from the
   * answer is one that is not in the box.
   */
  getSaveStates(recipeIds: readonly string[]): Promise<Outcome<readonly RecipeBoxSaveState[]>> {
    // Asking about no recipes is not a question for the server, which refuses an empty `recipes`.
    if (recipeIds.length === 0) return Promise.resolve({ ok: true, value: [] });

    const query = new URLSearchParams({ recipes: recipeIds.join(',') });
    return call(this.http.get<unknown>(`${BASE}/saves?${query}`), decodeRecipeBoxSaveStates);
  }

  /** Saves a recipe. Idempotent: saving one already saved answers the entry it has. */
  save(recipeId: string, folderId: string | null = null): Promise<Outcome<RecipeBoxEntry>> {
    return call(this.http.post<unknown>(`${BASE}/saves`, { recipeId, folderId }), decodeRecipeBoxEntry);
  }

  /** Moves a save onto a folder, or — with null — off the one it is on. */
  move(recipeId: string, folderId: string | null): Promise<Outcome<RecipeBoxEntry>> {
    return call(
      this.http.put<unknown>(`${BASE}/saves/${encodeURIComponent(recipeId)}`, { folderId }),
      decodeRecipeBoxEntry,
    );
  }

  /** Takes a recipe out of the box, and its note with it. */
  unsave(recipeId: string): Promise<Outcome<true>> {
    return call(this.http.delete<unknown>(`${BASE}/saves/${encodeURIComponent(recipeId)}`), anyBody);
  }

  getNote(recipeId: string): Promise<Outcome<RecipeBoxNote>> {
    return call(this.http.get<unknown>(`${BASE}/saves/${encodeURIComponent(recipeId)}/note`), decodeRecipeBoxNote);
  }

  /** Writes the note, from the version read. Blank clears it; the save stays. */
  writeNote(recipeId: string, version: number, text: string): Promise<Outcome<RecipeBoxNote>> {
    return call(
      this.http.put<unknown>(`${BASE}/saves/${encodeURIComponent(recipeId)}/note`, { version, text }),
      decodeRecipeBoxNote,
    );
  }
}
