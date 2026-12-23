import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  AddedToList,
  ShoppingList,
  ShoppingListLine,
  ShoppingListSummary,
  decodeAddedToList,
  decodeShoppingLine,
  decodeShoppingList,
  decodeShoppingListSummary,
  decodeShoppingLists,
} from '../models/shopping-list.models';
import { anyBody, call } from './gateway-call';

const lists = (slug: string): string => `/api/v1/households/${encodeURIComponent(slug)}/shopping-lists`;
const list = (slug: string, listId: string): string => `${lists(slug)}/${encodeURIComponent(listId)}`;

/** What a recipe page sends to put a recipe's lines on a list: the page's own count and system, and the chosen lines. */
export interface RecipeToAdd {
  readonly recipeId: string;
  readonly servings: number | null;
  readonly units: string | null;
  readonly lineIds: readonly string[];
}

/** A household's shopping lists, through the gateway (SL-01, RP.5.2). The household is the route's; nothing else is sent. */
@Injectable({ providedIn: 'root' })
export class ShoppingListsApiService {
  private readonly http = inject(HttpClient);

  /** The household's lists, made the first time anybody asks. */
  lists(slug: string): Promise<Outcome<readonly ShoppingListSummary[]>> {
    return call(this.http.get<unknown>(lists(slug)), decodeShoppingLists);
  }

  /** A new, empty list by a name no other list in the household has (RP.5.5). */
  createList(slug: string, name: string): Promise<Outcome<ShoppingListSummary>> {
    return call(this.http.post<unknown>(lists(slug), { name }), decodeShoppingListSummary);
  }

  renameList(slug: string, listId: string, name: string): Promise<Outcome<ShoppingListSummary>> {
    return call(this.http.put<unknown>(list(slug, listId), { name }), decodeShoppingListSummary);
  }

  /** The list and everything on it; the household's only list is refused, because one always stays. */
  deleteList(slug: string, listId: string): Promise<Outcome<true>> {
    return call(this.http.delete<unknown>(list(slug, listId)), anyBody);
  }

  get(slug: string, listId: string): Promise<Outcome<ShoppingList>> {
    return call(this.http.get<unknown>(list(slug, listId)), decodeShoppingList);
  }

  /** `key` is the press's own: a second press, or a retry, with the same key adds nothing more. */
  addRecipe(slug: string, listId: string, recipe: RecipeToAdd, key: string): Promise<Outcome<AddedToList>> {
    return call(
      this.http.post<unknown>(`${list(slug, listId)}/recipes`, recipe, {
        headers: new HttpHeaders({ 'Idempotency-Key': key }),
      }),
      decodeAddedToList,
    );
  }

  /**
   * Something the cook typed, as they wrote it (RP.5.6). `ingredientKey` is Catalog's ingredient only when the cook chose
   * one for those words; otherwise the words stand alone. `key` is the press's own, as for a recipe.
   */
  addItem(
    slug: string,
    listId: string,
    text: string,
    ingredientKey: string | null,
    key: string,
  ): Promise<Outcome<AddedToList>> {
    return call(
      this.http.post<unknown>(
        `${list(slug, listId)}/lines`,
        ingredientKey === null ? { text } : { text, ingredientKey },
        { headers: new HttpHeaders({ 'Idempotency-Key': key }) },
      ),
      decodeAddedToList,
    );
  }

  check(slug: string, listId: string, lineId: string, checked: boolean): Promise<Outcome<ShoppingListLine>> {
    return call(
      this.http.put<unknown>(`${list(slug, listId)}/lines/${encodeURIComponent(lineId)}`, { checked }),
      decodeShoppingLine,
    );
  }

  remove(slug: string, listId: string, lineId: string): Promise<Outcome<true>> {
    return call(this.http.delete<unknown>(`${list(slug, listId)}/lines/${encodeURIComponent(lineId)}`), anyBody);
  }

  /** Ticks off, or puts back, every line one entry was made of (RP.5.3); answers the list as it now reads. */
  checkLines(
    slug: string,
    listId: string,
    lineIds: readonly string[],
    checked: boolean,
  ): Promise<Outcome<ShoppingList>> {
    return call(this.http.post<unknown>(`${list(slug, listId)}/lines/check`, { lineIds, checked }), decodeShoppingList);
  }

  /** The store the list is being shopped at, or none for Catalog's order (RP.5.4); answers the list as it now reads. */
  chooseStore(slug: string, listId: string, storeId: string | null): Promise<Outcome<ShoppingList>> {
    return call(this.http.put<unknown>(`${list(slug, listId)}/store`, { storeId }), decodeShoppingList);
  }

  /** Takes every line one entry was made of off the list (RP.5.3); answers the list as it now reads. */
  removeLines(slug: string, listId: string, lineIds: readonly string[]): Promise<Outcome<ShoppingList>> {
    return call(this.http.post<unknown>(`${list(slug, listId)}/lines/remove`, { lineIds }), decodeShoppingList);
  }
}
