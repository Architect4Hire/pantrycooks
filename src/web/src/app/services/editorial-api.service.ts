import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import { DeskArticle, SaveArticle, decodeDeskArticle } from '../models/article.models';
import {
  ContributorDesk,
  CreateContributor,
  DeskContributor,
  SaveContributor,
  decodeContributorDesk,
  decodeDeskContributor,
} from '../models/contributor.models';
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

const CONTRIBUTORS = '/api/v1/admin/cms/contributors';

const ARTICLES = '/api/v1/admin/cms/articles';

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
    byline: readonly string[] | null,
  ): Promise<Outcome<EditorialItemDetail>> {
    // An omitted byline leaves the names alone and an empty list clears them, so the page sends what is on screen
    // and never leaves the field out by accident (ED-09, RP.4.3).
    return call(
      this.http.put<unknown>(`${DESK}/${encodeURIComponent(id)}`, { version, title, slug, summary, byline }),
      decodeEditorialItem,
    );
  }

  /** One article, its body, and what this caller may do to it next (ED-02, RP.4.4). */
  getArticle(id: string): Promise<Outcome<DeskArticle>> {
    return call(this.http.get<unknown>(`${ARTICLES}/${encodeURIComponent(id)}`), decodeDeskArticle);
  }

  /**
   * Saves an article's head and its whole body, from the version it was read at. An omitted body leaves the blocks
   * alone, so the page sends what is on screen and never leaves it out by accident.
   */
  saveArticle(id: string, input: SaveArticle): Promise<Outcome<DeskArticle>> {
    return call(this.http.put<unknown>(`${ARTICLES}/${encodeURIComponent(id)}`, input), decodeDeskArticle);
  }

  /**
   * One page of the desk's contributors, newest change first (ED-09, RP.4.3). `limit` is for the byline picker,
   * which wants as many names as the server will answer at once rather than one screen of them.
   */
  listContributors(
    state: EditorialState | null,
    cursor: string | null,
    limit: number | null = null,
  ): Promise<Outcome<ContributorDesk>> {
    let params = new HttpParams();
    if (state) params = params.set('state', state);
    if (cursor) params = params.set('cursor', cursor);
    if (limit) params = params.set('limit', String(limit));
    return call(this.http.get<unknown>(CONTRIBUTORS, { params }), decodeContributorDesk);
  }

  /** One contributor's page as the desk reads it, whatever state it is in. */
  getContributor(id: string): Promise<Outcome<DeskContributor>> {
    return call(this.http.get<unknown>(`${CONTRIBUTORS}/${encodeURIComponent(id)}`), decodeDeskContributor);
  }

  /**
   * Makes a contributor's page as a draft. `mine` says whether it is the caller's own byline, which is the only way
   * an account ever reaches that row: the server reads it from the session, never from the request.
   */
  createContributor(input: CreateContributor): Promise<Outcome<DeskContributor>> {
    return call(this.http.post<unknown>(CONTRIBUTORS, input), decodeDeskContributor);
  }

  /** Saves a contributor's page, from the version it was read at. */
  saveContributor(id: string, input: SaveContributor): Promise<Outcome<DeskContributor>> {
    return call(this.http.put<unknown>(`${CONTRIBUTORS}/${encodeURIComponent(id)}`, input), decodeDeskContributor);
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
