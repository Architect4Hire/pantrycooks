import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  EditorialDesk,
  EditorialItemDetail,
  EditorialKind,
  EditorialState,
  EditorialVerb,
  decodeEditorialDesk,
  decodeEditorialItem,
} from '../models/editorial.models';
import { call } from './gateway-call';

const DESK = '/api/v1/admin/cms/items';

/**
 * Editorial's CMS routes, through the gateway (AD-01, RP.4.1). The server answers them only for the four editorial
 * roles, and what each of them may do to a given piece is the server's too; the page never decides, and a refusal is
 * the server's.
 */
@Injectable({ providedIn: 'root' })
export class EditorialApiService {
  private readonly http = inject(HttpClient);

  /** One page of the desk, newest change first. */
  list(
    state: EditorialState | null,
    kind: EditorialKind | null,
    cursor: string | null,
  ): Promise<Outcome<EditorialDesk>> {
    let params = new HttpParams();
    if (state) params = params.set('state', state);
    if (kind) params = params.set('kind', kind);
    if (cursor) params = params.set('cursor', cursor);
    return call(this.http.get<unknown>(DESK, { params }), decodeEditorialDesk);
  }

  /** One piece, and the words an editor last sent it back with. */
  get(id: string): Promise<Outcome<EditorialItemDetail>> {
    return call(this.http.get<unknown>(`${DESK}/${encodeURIComponent(id)}`), decodeEditorialItem);
  }

  /** Creates a draft. Its writer is the session's account and its kind never changes. */
  create(
    kind: EditorialKind,
    title: string,
    slug: string,
    summary: string | null,
  ): Promise<Outcome<EditorialItemDetail>> {
    return call(this.http.post<unknown>(DESK, { kind, title, slug, summary }), decodeEditorialItem);
  }

  /**
   * Saves a draft's own fields, from the version it was read at. An omitted slug keeps the current one, so this
   * sends the one on screen and never a blank.
   */
  save(
    id: string,
    version: number,
    title: string,
    slug: string,
    summary: string | null,
  ): Promise<Outcome<EditorialItemDetail>> {
    return call(
      this.http.put<unknown>(`${DESK}/${encodeURIComponent(id)}`, { version, title, slug, summary }),
      decodeEditorialItem,
    );
  }

  /**
   * Takes one move through the workflow, from the version the piece was read at. A move this caller's roles do not
   * include, one the piece is not in a state for, and one taken from an older version are all the server's refusals.
   */
  move(
    id: string,
    version: number,
    verb: EditorialVerb,
    note: string | null,
    publishAt: string | null,
  ): Promise<Outcome<EditorialItemDetail>> {
    return call(
      this.http.post<unknown>(`${DESK}/${encodeURIComponent(id)}/transitions`, { version, verb, note, publishAt }),
      decodeEditorialItem,
    );
  }
}
