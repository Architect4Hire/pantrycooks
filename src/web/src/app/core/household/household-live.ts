import { DestroyRef, Injectable, PLATFORM_ID, inject } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { Observable, Subject } from 'rxjs';

/**
 * What a household's live connection says has changed (SL-06, NF-05, RP.5.7). It carries **no content**: which list,
 * and who did it by the name they chose in that household — never an account id. The page re-reads through its ordinary
 * authorised reads, which is what keeps the household's membership checked in one place.
 */
export interface HouseholdChange {
  /**
   * `list` — something on or about one list; `lists` — one made or deleted; `stores` — a store or an aisle order;
   * `plan` — a recipe planned, moved or taken out of the meal plan (MP-01, RP.5.8); `reconnect` — the connection was
   * away and is back, so whatever happened meanwhile has to be read again. The server sends the first four;
   * `reconnect` is this service's own, because nobody did it.
   */
  readonly change: 'list' | 'lists' | 'stores' | 'plan' | 'reconnect';
  readonly listId: string | null;
  /** What this household calls whoever did it, or null where there is nobody left to name. */
  readonly by: string | null;
}

/**
 * The connection was away and is back (RP.5.7). A notice sent while it was down reached nobody, so the page reads
 * everything again rather than trusting what it has; nobody is named, because nobody did anything.
 */
const RECONNECTED: HouseholdChange = { change: 'reconnect', listId: null, by: null };

/** The hub's one method, as the server names it. */
const CHANGED = 'listChanged';

/** How long to wait before opening the socket again, growing to the last: a shop's signal comes and goes. */
const BACKOFF = [0, 1_000, 3_000, 10_000, 30_000];

/** The server's notice, decoded at the boundary: anything else is dropped rather than drawn. */
export function decodeHouseholdChange(value: unknown): HouseholdChange | null {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) return null;
  const body = value as Record<string, unknown>;
  const change = body['change'];
  const listId = body['listId'] ?? null;
  const by = body['by'] ?? null;
  return (change === 'list' || change === 'lists' || change === 'stores' || change === 'plan') &&
    (listId === null || typeof listId === 'string') &&
    (by === null || typeof by === 'string')
    ? { change, listId, by }
    : null;
}

/** As much of a SignalR connection as this service uses. */
interface LiveHub {
  start(): Promise<void>;
  stop(): Promise<void>;
  on(method: string, handler: (notice: unknown) => void): void;
  onclose(handler: () => void): void;
}

/**
 * A household's live lists (SL-06, NF-05, RP.5.7): one WebSocket to the gateway, which hands it to Household's own hub
 * at `/hubs/household/{slug}`. The browser sends nothing but its session cookie; the household is resolved and the
 * membership confirmed on the server, and the connection carries no data at all.
 *
 * Nothing here is required for a page to work. A browser that cannot hold a socket open — one that blocks WebSockets,
 * a shop with no signal, a cook who has been removed from the household — sees changes on its next read instead, which
 * every action makes anyway. So a connection that keeps being refused is given up on rather than retried for ever.
 */
@Injectable({ providedIn: 'root' })
export class HouseholdLiveService {
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));

  /** The household being watched, if any. A page watches one at a time; a move to another replaces it. */
  private watching: {
    readonly slug: string;
    hub: LiveHub | null;
    closed: boolean;
    /** Whether this page has had a connection open before: what tells a reconnection from the first connection. */
    opened: boolean;
    refusals: number;
    /** Whether an attempt is already on its way, so a failed start and a close cannot both make one. */
    reopening: boolean;
  } | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.close());
  }

  /**
   * Notices for one household, while something is listening. Server-side rendering never connects: the page it renders
   * has no session and nothing personal on it.
   */
  watch(slug: string): Observable<HouseholdChange> {
    return new Observable<HouseholdChange>((subscriber) => {
      if (!this.browser || slug === '') return () => undefined;

      const notices = new Subject<HouseholdChange>();
      const listening = notices.subscribe(subscriber);
      const watching = {
        slug,
        hub: null as LiveHub | null,
        closed: false,
        opened: false,
        refusals: 0,
        reopening: false,
      };
      this.close();
      this.watching = watching;
      void this.open(watching, notices);

      return () => {
        listening.unsubscribe();
        if (this.watching === watching) this.close();
      };
    });
  }

  /** Opens the socket, and opens it again when it closes, until it is given up on or the page stops listening. */
  private async open(
    watching: NonNullable<HouseholdLiveService['watching']>,
    notices: Subject<HouseholdChange>,
  ): Promise<void> {
    // Loaded in the browser, and only when a page actually watches a household: no public page pays for it.
    const signalr = await import('@microsoft/signalr');
    if (watching.closed) return;

    const hub: LiveHub = new signalr.HubConnectionBuilder()
      // No negotiation: the one GET that opens the socket carries the session cookie, so there is no unsafe request to
      // put an antiforgery token on, and nothing keeping a cook pinned to one instance of the service.
      .withUrl(`/hubs/household/${encodeURIComponent(watching.slug)}`, {
        skipNegotiation: true,
        transport: signalr.HttpTransportType.WebSockets,
        withCredentials: true,
      })
      .configureLogging(signalr.LogLevel.Warning)
      .build();

    hub.on(CHANGED, (notice: unknown) => {
      const change = decodeHouseholdChange(notice);
      if (change) notices.next(change);
    });

    // The server closes a connection once its handshake's authorisation has stood long enough (RP.5.7), so closing is
    // ordinary and the page opens another. A refusal is quiet: live updates are never what a page depends on.
    hub.onclose(() => void this.reopen(watching, notices));

    watching.hub = hub;
    try {
      await hub.start();
      // A reopened connection missed whatever was announced while it was down, so the page is told to read again. The
      // first connection of a page is not: it has just read everything.
      if (watching.opened) notices.next(RECONNECTED);
      watching.opened = true;
      watching.refusals = 0;
    } catch {
      // A failed start does not raise `onclose` (the SignalR client's docs have a start of its own to retry), so the
      // next attempt is made here; `reopening` is what keeps the two paths from both making one.
      await this.reopen(watching, notices);
    }
  }

  private async reopen(
    watching: NonNullable<HouseholdLiveService['watching']>,
    notices: Subject<HouseholdChange>,
  ): Promise<void> {
    if (watching.closed || this.watching !== watching || watching.reopening) return;

    // Given up on: somebody removed from the household is refused every time, and must not knock for ever.
    if (watching.refusals >= BACKOFF.length) return;

    watching.reopening = true;
    const wait = BACKOFF[watching.refusals];
    watching.refusals += 1;
    await new Promise((wake) => setTimeout(wake, wait));
    watching.reopening = false;
    if (!watching.closed && this.watching === watching) await this.open(watching, notices);
  }

  private close(): void {
    const watching = this.watching;
    this.watching = null;
    if (!watching) return;

    watching.closed = true;
    void watching.hub?.stop().catch(() => undefined);
  }
}
