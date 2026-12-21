import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  AffiliateLinkCreate,
  AffiliateLinkSave,
  AffiliateStateFilter,
  AffiliateSubject,
  AffiliateSubjectKind,
  DeskAffiliateLink,
  DeskAffiliatePage,
  decodeAffiliateSubjects,
  decodeDeskAffiliateLink,
  decodeDeskAffiliatePage,
} from '../models/affiliate.models';
import { call } from './gateway-call';

const LINKS = '/api/v1/admin/commerce/affiliate-links';

/**
 * The desk's affiliate links (GR-09, RP.4.6), through the gateway. The server answers the reads for the four editorial
 * roles and the changes for an editor alone; a refusal is its own, and the page says it. There is no delete.
 */
@Injectable({ providedIn: 'root' })
export class AffiliateDeskApiService {
  private readonly http = inject(HttpClient);

  /** One page, newest change first. A null `kind` is both; `limit` is for a picker, which wants a handful. */
  list(
    state: AffiliateStateFilter,
    kind: AffiliateSubjectKind | null,
    query: string,
    cursor: string | null,
    limit?: number,
  ): Promise<Outcome<DeskAffiliatePage>> {
    let params = new HttpParams().set('state', state);
    if (kind) params = params.set('kind', kind);
    if (query.trim()) params = params.set('q', query.trim());
    if (cursor) params = params.set('cursor', cursor);
    if (limit) params = params.set('limit', limit);
    return call(this.http.get<unknown>(LINKS, { params }), decodeDeskAffiliatePage);
  }

  get(id: string): Promise<Outcome<DeskAffiliateLink>> {
    return call(this.http.get<unknown>(this.path(id)), decodeDeskAffiliateLink);
  }

  /** What a link may be for: what the catalogue offers of this kind, by name. */
  subjects(kind: AffiliateSubjectKind, query: string): Promise<Outcome<readonly AffiliateSubject[]>> {
    let params = new HttpParams().set('kind', kind);
    if (query.trim()) params = params.set('q', query.trim());
    return call(this.http.get<unknown>(`${LINKS}/subjects`, { params }), decodeAffiliateSubjects);
  }

  create(link: AffiliateLinkCreate): Promise<Outcome<DeskAffiliateLink>> {
    return call(this.http.post<unknown>(LINKS, link), decodeDeskAffiliateLink);
  }

  save(id: string, link: AffiliateLinkSave): Promise<Outcome<DeskAffiliateLink>> {
    return call(this.http.put<unknown>(this.path(id), link), decodeDeskAffiliateLink);
  }

  turnOff(id: string, version: number): Promise<Outcome<DeskAffiliateLink>> {
    return call(this.http.post<unknown>(`${this.path(id)}/turn-off`, { version }), decodeDeskAffiliateLink);
  }

  turnOn(id: string, version: number): Promise<Outcome<DeskAffiliateLink>> {
    return call(this.http.post<unknown>(`${this.path(id)}/turn-on`, { version }), decodeDeskAffiliateLink);
  }

  private path(id: string): string {
    return `${LINKS}/${encodeURIComponent(id)}`;
  }
}
