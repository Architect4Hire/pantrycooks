import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  RecipeTest,
  RecipeTestDesk,
  RecipeTestState,
  RecipeTestSubject,
  decodeRecipeTest,
  decodeRecipeTestDesk,
  decodeRecipeTestSubject,
} from '../models/recipe-test.models';
import { call } from './gateway-call';

const TESTS = '/api/v1/admin/cms/recipe-tests';

/**
 * The test kitchen's routes, through the gateway (ED-01, RP.4.2). The server answers the reads for the four editorial
 * roles and the writes for the test kitchen alone; the page never decides, and a refusal is the server's.
 */
@Injectable({ providedIn: 'root' })
export class RecipeTestsApiService {
  private readonly http = inject(HttpClient);

  /** One page of the kitchen's verdicts, newest change first. */
  list(state: RecipeTestState | null, cursor: string | null): Promise<Outcome<RecipeTestDesk>> {
    let params = new HttpParams();
    if (state) params = params.set('state', state);
    if (cursor) params = params.set('cursor', cursor);
    return call(this.http.get<unknown>(TESTS, { params }), decodeRecipeTestDesk);
  }

  /** Which recipe the slug on a page names, and the verdict the kitchen has already recorded about it. */
  findRecipe(slug: string): Promise<Outcome<RecipeTestSubject>> {
    return call(this.http.get<unknown>(`${TESTS}/recipes/${encodeURIComponent(slug)}`), decodeRecipeTestSubject);
  }

  /**
   * Records the kitchen's verdict, from the version it was read at — 0 for a recipe the kitchen has never recorded
   * anything about. The date is the server's.
   */
  record(recipeId: string, version: number, notes: string | null): Promise<Outcome<RecipeTest>> {
    return call(
      this.http.put<unknown>(`${TESTS}/${encodeURIComponent(recipeId)}`, { version, notes }),
      decodeRecipeTest,
    );
  }

  /** Takes the verdict back: the badge comes off the recipe and the notes go with it. */
  withdraw(recipeId: string, version: number): Promise<Outcome<RecipeTest>> {
    return call(
      this.http.delete<unknown>(`${TESTS}/${encodeURIComponent(recipeId)}`, {
        params: new HttpParams().set('version', version),
      }),
      decodeRecipeTest,
    );
  }
}
