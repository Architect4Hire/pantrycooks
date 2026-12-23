import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  AdminTaxonomyTerm,
  TaxonomyReference,
  TaxonomyTermCreate,
  TaxonomyTermPage,
  TaxonomyTermSave,
  TaxonomyTermStateFilter,
  decodeAdminTaxonomyTerm,
  decodeTaxonomyReference,
  decodeTaxonomyTermPage,
} from '../models/catalog.models';
import { call } from './gateway-call';

const ADMIN = '/api/v1/admin/catalog/taxonomy';

/**
 * The taxonomy manager's routes, through the gateway (AD-04, RP.4.5): the managed terms a recipe is described by and
 * the landing copy of the page that browses each one. The server answers them only for the `Editor` role; the page
 * never decides who may edit, and a refusal is the server's.
 *
 * There is no delete. A term in use is retired, or merged into the one it duplicates — and no route changes a term's
 * facet or its key, because the key is the address of the page that browses it.
 */
@Injectable({ providedIn: 'root' })
export class TaxonomyApiService {
  private readonly http = inject(HttpClient);

  /** The facets, the states, the locales and the lengths the form holds itself to. */
  getReference(): Promise<Outcome<TaxonomyReference>> {
    return call(this.http.get<unknown>(`${ADMIN}/reference`), decodeTaxonomyReference);
  }

  listTerms(
    facet: string | null,
    state: TaxonomyTermStateFilter,
    query: string,
    cursor: string | null,
  ): Promise<Outcome<TaxonomyTermPage>> {
    let params = new HttpParams().set('state', state);
    if (facet) params = params.set('facet', facet);
    if (query.trim()) params = params.set('q', query.trim());
    if (cursor) params = params.set('cursor', cursor);
    return call(this.http.get<unknown>(`${ADMIN}/terms`, { params }), decodeTaxonomyTermPage);
  }

  getTerm(id: string): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(this.http.get<unknown>(`${ADMIN}/terms/${encodeURIComponent(id)}`), decodeAdminTaxonomyTerm);
  }

  createTerm(term: TaxonomyTermCreate): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(this.http.post<unknown>(`${ADMIN}/terms`, term), decodeAdminTaxonomyTerm);
  }

  /** Replaces the term's words and landing copy. A save from an old version is refused as stale and writes nothing. */
  saveTerm(id: string, term: TaxonomyTermSave): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(this.http.put<unknown>(`${ADMIN}/terms/${encodeURIComponent(id)}`, term), decodeAdminTaxonomyTerm);
  }

  /**
   * Merges `id` into `intoId`: every recipe that carried this term carries the other, and the page that browsed this
   * term redirects to the other's. The answer is the term that went, pointing at its survivor.
   */
  mergeTerm(id: string, version: number, intoId: string, intoVersion: number): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(
      this.http.post<unknown>(`${ADMIN}/terms/${encodeURIComponent(id)}/merge`, {
        version,
        intoTermId: intoId,
        intoVersion,
      }),
      decodeAdminTaxonomyTerm,
    );
  }

  retireTerm(id: string, version: number): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(
      this.http.post<unknown>(`${ADMIN}/terms/${encodeURIComponent(id)}/retire`, { version }),
      decodeAdminTaxonomyTerm,
    );
  }

  reinstateTerm(id: string, version: number): Promise<Outcome<AdminTaxonomyTerm>> {
    return call(
      this.http.post<unknown>(`${ADMIN}/terms/${encodeURIComponent(id)}/reinstate`, { version }),
      decodeAdminTaxonomyTerm,
    );
  }
}
