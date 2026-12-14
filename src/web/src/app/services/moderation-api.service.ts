import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  ModerationDecision,
  ModerationItemDetail,
  ModerationKind,
  ModerationQueue,
  ModerationStateFilter,
  decodeModerationItem,
  decodeModerationQueue,
} from '../models/moderation.models';
import { call } from './gateway-call';

const QUEUE = '/api/v1/admin/moderation/items';

/**
 * Community's moderation routes, through the gateway (RP.3.2, AD-02). The server answers them only for the
 * `Moderator` role; the page never decides who may moderate, and a refusal is the server's.
 *
 * There is no route that puts something in the queue: a service submits an item by publishing its own event.
 */
@Injectable({ providedIn: 'root' })
export class ModerationApiService {
  private readonly http = inject(HttpClient);

  /** One page of the queue, oldest first. */
  list(
    state: ModerationStateFilter,
    kind: ModerationKind | null,
    cursor: string | null,
  ): Promise<Outcome<ModerationQueue>> {
    let params = new HttpParams().set('state', state);
    if (kind) params = params.set('kind', kind);
    if (cursor) params = params.set('cursor', cursor);
    return call(this.http.get<unknown>(QUEUE, { params }), decodeModerationQueue);
  }

  /** One item and every decision ever taken on it. */
  get(id: string): Promise<Outcome<ModerationItemDetail>> {
    return call(this.http.get<unknown>(`${QUEUE}/${encodeURIComponent(id)}`), decodeModerationItem);
  }

  /**
   * Records a decision, from the version the item was read at. A refusal and a request for changes are refused
   * without a reason; a decision from an older version, or one already taken, is refused and nothing is written.
   */
  decide(
    id: string,
    version: number,
    decision: ModerationDecision,
    reason: string | null,
  ): Promise<Outcome<ModerationItemDetail>> {
    return call(
      this.http.post<unknown>(`${QUEUE}/${encodeURIComponent(id)}/decisions`, { version, decision, reason }),
      decodeModerationItem,
    );
  }
}
