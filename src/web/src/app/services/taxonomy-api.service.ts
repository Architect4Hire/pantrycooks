import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  AdminTaxonomyTerm,
  TaxonomyStateFilter,
  TaxonomyTermCreate,
  TaxonomyTermPage,
  TaxonomyTermSave,
  decodeAdminTaxonomyTerm,
  decodeTaxonomyTermPage,
} from '../models/taxonomy.models';
import { call } from './gateway-call';

const TERMS = '/api/v1/admin/catalog/taxonomy';

/**
 * The taxonomy editors' routes (AD-04, RP.4.5), through the gateway. The server answers them only for the `Editor`
 * role; a refusal is its own, and the page says it. There is no delete: a term is retired, or merged into another.
 */
@Injectable({ providedIn: 'root' })
export class TaxonomyApiService {
  private readonly http = inject(HttpClient);

  /** One page of terms. A null `facet` is every kind; `limit` is for a picker, which wants a handful. */
  list(
    facet: string | null,
    state: TaxonomyStateFilter,
    query: string,
    cursor: string | null,
    limit?: number,
  ): Promise<Outcome<TaxonomyTermPage>> {
    let params = new HttpParams().set('state', state);
    if (facet) params = params.set('facet', facet);
    if (query.trim()) params = params.set('q', query.trim());
    if (cursor) params = params.set('cursor', cursor);
    if (limit) params = params.set('limit', limit);
    return call(this.http.get<unknown>(TERMS, { params }), decodeTaxonomyTermPage);
  }

  get(id: string): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(this.http.get<unknown>(this.path(id)), decodeAdminTaxonomyTerm);
  }

  create(term: TaxonomyTermCreate): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(this.http.post<unknown>(TERMS, term), decodeAdminTaxonomyTerm);
  }

  save(id: string, term: TaxonomyTermSave): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(this.http.put<unknown>(this.path(id), term), decodeAdminTaxonomyTerm);
  }

  retire(id: string, version: number): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(this.http.post<unknown>(`${this.path(id)}/retire`, { version }), decodeAdminTaxonomyTerm);
  }

  reinstate(id: string, version: number): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(this.http.post<unknown>(`${this.path(id)}/reinstate`, { version }), decodeAdminTaxonomyTerm);
  }

  /** Merges `id` into `intoId` for good. The answer is the term that is left. */
  merge(id: string, version: number, intoId: string, intoVersion: number): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(
      this.http.post<unknown>(`${this.path(id)}/merge`, { version, intoTermId: intoId, intoVersion }),
      decodeAdminTaxonomyTerm,
    );
  }

  private path(id: string): string {
    return `${TERMS}/${encodeURIComponent(id)}`;
  }
}
