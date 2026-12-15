import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  AdminIngredient,
  CatalogReference,
  IngredientCreate,
  IngredientPage,
  IngredientSave,
  IngredientStatusFilter,
  IngredientSuggestions,
  decodeAdminIngredient,
  decodeCatalogReference,
  decodeIngredientPage,
  decodeIngredientSuggestions,
  Taxonomy,
  decodeTaxonomy,
} from '../models/catalog.models';
import { call } from './gateway-call';

const PUBLIC = '/api/v1/catalog';
const ADMIN = '/api/v1/admin/catalog/ingredients';

/**
 * Catalog's routes, through the gateway (RP.0.9): the public reads anyone may make, and the editors' routes, which the
 * server answers only for the `Editor` role. The page never decides who may edit; a refusal is the server's.
 */
@Injectable({ providedIn: 'root' })
export class CatalogApiService {
  private readonly http = inject(HttpClient);

  getReference(): Promise<Outcome<CatalogReference>> {
    return call(this.http.get<unknown>(`${PUBLIC}/reference`), decodeCatalogReference);
  }

  /**
   * The managed taxonomy a recipe may be given terms from (RP.1.6, RC-06), by facet. Public, as every read here is;
   * the submission form's tags step offers exactly what this answers and invents nothing.
   */
  getTaxonomy(): Promise<Outcome<Taxonomy>> {
    return call(this.http.get<unknown>(`${PUBLIC}/taxonomy`), decodeTaxonomy);
  }

  suggest(query: string, limit = 10): Promise<Outcome<IngredientSuggestions>> {
    const params = new HttpParams().set('q', query).set('limit', limit);
    return call(this.http.get<unknown>(`${PUBLIC}/ingredients/suggestions`, { params }), decodeIngredientSuggestions);
  }

  listIngredients(
    query: string,
    status: IngredientStatusFilter,
    cursor: string | null,
  ): Promise<Outcome<IngredientPage>> {
    let params = new HttpParams().set('status', status);
    if (query.trim()) params = params.set('q', query.trim());
    if (cursor) params = params.set('cursor', cursor);
    return call(this.http.get<unknown>(ADMIN, { params }), decodeIngredientPage);
  }

  getIngredient(id: string): Promise<Outcome<AdminIngredient>> {
    return call(this.http.get<unknown>(`${ADMIN}/${encodeURIComponent(id)}`), decodeAdminIngredient);
  }

  createIngredient(ingredient: IngredientCreate): Promise<Outcome<AdminIngredient>> {
    return call(this.http.post<unknown>(ADMIN, ingredient), decodeAdminIngredient);
  }

  /** Replaces the whole ingredient. A save from an old version is refused as stale, and nothing is written. */
  saveIngredient(id: string, ingredient: IngredientSave): Promise<Outcome<AdminIngredient>> {
    return call(this.http.put<unknown>(`${ADMIN}/${encodeURIComponent(id)}`, ingredient), decodeAdminIngredient);
  }

  /** Merges `id` into `intoId`; the answer is the ingredient that now answers for both. */
  mergeIngredient(id: string, version: number, intoId: string, intoVersion: number): Promise<Outcome<AdminIngredient>> {
    return call(
      this.http.post<unknown>(`${ADMIN}/${encodeURIComponent(id)}/merge`, {
        version,
        intoIngredientId: intoId,
        intoVersion,
      }),
      decodeAdminIngredient,
    );
  }

  retireIngredient(id: string, version: number): Promise<Outcome<AdminIngredient>> {
    return call(
      this.http.post<unknown>(`${ADMIN}/${encodeURIComponent(id)}/retire`, { version }),
      decodeAdminIngredient,
    );
  }

  reinstateIngredient(id: string, version: number): Promise<Outcome<AdminIngredient>> {
    return call(
      this.http.post<unknown>(`${ADMIN}/${encodeURIComponent(id)}/reinstate`, { version }),
      decodeAdminIngredient,
    );
  }
}
