import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import { Store, Stores, decodeStoreAnswer, decodeStores } from '../models/shopping-list.models';
import { anyBody, call } from './gateway-call';

const stores = (slug: string): string => `/api/v1/households/${encodeURIComponent(slug)}/stores`;
const store = (slug: string, storeId: string): string => `${stores(slug)}/${encodeURIComponent(storeId)}`;

/**
 * A household's stores and the order each walks its aisles in, through the gateway (SL-04, RP.5.4). The household is the
 * route's; nothing else is sent.
 */
@Injectable({ providedIn: 'root' })
export class StoresApiService {
  private readonly http = inject(HttpClient);

  list(slug: string): Promise<Outcome<Stores>> {
    return call(this.http.get<unknown>(stores(slug)), decodeStores);
  }

  create(slug: string, name: string): Promise<Outcome<Store>> {
    return call(this.http.post<unknown>(stores(slug), { name }), decodeStoreAnswer);
  }

  /** The name and the aisle order, whole, against the version the page read. */
  update(
    slug: string,
    storeId: string,
    name: string,
    aisles: readonly string[],
    version: number,
  ): Promise<Outcome<Store>> {
    return call(this.http.put<unknown>(store(slug, storeId), { name, aisles, version }), decodeStoreAnswer);
  }

  remove(slug: string, storeId: string): Promise<Outcome<true>> {
    return call(this.http.delete<unknown>(store(slug, storeId)), anyBody);
  }
}
