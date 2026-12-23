# RP.5.7 — Shared lists in real time

*Requirements SL-06 and NF-05. Builds on RP.5.1 (AC-02, the household and its people) and RP.5.2 (SL-01, a recipe's
lines on a list), and reaches RP.5.3's merged entries, RP.5.4's aisle orders, RP.5.5's named lists and RP.5.6's typed
items, because all of them are read on the page a notice makes read again.*

Decisions taken while making a household's lists live across its members' devices. The rules the prompt exists for are
that **a change reaches other members in under 2 s**, that **two members checking one line leave it checked once**, and
that **another household never receives an update**. They continue the numbering of
[`rp-5-6-typed-items.md`](rp-5-6-typed-items.md). The owner was shown the transport, the conflict rules and the latency
test before implementation and chose on three questions.

Date: 2026-12-23.

| ID | Decision | Status |
| --- | --- | --- |
| PC-450 | SignalR over one WebSocket, through the gateway, with Redis as the backplane | Decided by the owner |
| PC-451 | A notice carries no content; the page re-reads through its ordinary authorised reads | Decided by the owner |
| PC-452 | A notice is the facade's, after the write: a refusal and a replay announce nothing | Decided |
| PC-453 | Who added a line is on the line, by the name they chose in that household | Decided by the owner |
| PC-454 | The conflict rules: first tick wins, a removal beats a tick, one server answer on every page | Decided |
| PC-455 | Reconnecting re-reads, and that is the merge; there is no offline write queue | Decided |
| PC-456 | An open connection's membership is checked again, and closed the moment it is gone | Decided |
| PC-457 | A hub's upgrade is opened only by a page this gateway served | Decided |

```text
Household  /hubs/household/{householdSlug}   HouseholdHub   → listChanged { change, listId, by }
             change: list | lists | stores        group: household:{householdId:N}, from the household entered
           Realtime:ConnectionMinutes = 10   a connection is closed, and the page connects again
           Realtime:RecheckSeconds = 30      membership is read again; a connection whose member has gone is closed
           Realtime:AnnounceMilliseconds = 1500   a notice given up on, so a stalled backplane holds no write open
           GET …/shopping-lists/{listId}   each line and each entry source + addedBy
Gateway    household-hub   /hubs/household/{**catch-all} → household, account limit, user token
             BrowserSession.UsesSession now covers /hubs, so the upgrade is authenticated at the edge
             an Origin that is not this gateway's own is refused: session.foreign_origin
AppHost    household.Api .WithReference(cache)   the SignalR backplane
Web        core/household/household-live.ts   HouseholdLiveService   the list page watches its household
```

## PC-450 One hub, over the gateway, with Redis behind it

**The owner's decision:** SignalR over a WebSocket at `/hubs/household/{householdSlug}`, proxied by the gateway to
Household's own hub, with Redis as the backplane. `.claude/rules/gateway.md` had reserved `/hubs/household` for this
and `.claude/rules/aspire.md` had already called Redis "the backplane for list and pantry sync"; this is the prompt that
makes both true. It costs one npm dependency (`@microsoft/signalr`, which has no dependencies of its own and is loaded
in a lazy chunk, so no public page pays for it) and one NuGet package, and buys reconnection and cross-instance fan-out
rather than hand-written versions of both.

The alternative shown was server-sent events and no new packages: an `EventSource` on a `text/event-stream` route. It
would have left reconnection, coalescing and the cross-instance fan-out to be written here, and would have left the
path the rules already name unused.

**The household is entered, exactly as a route enters it.** `HouseholdHub.OnConnectedAsync` calls
`IHouseholdAccessFacade.EnterAsAsync` with the slug in the path and the account the gateway's own user token names, and
the group is `household:{householdId:N}` — built from the household that was **entered**, never from the slug the client
sent. That is what makes "another household never receives an update" a property of the code rather than a rule to
remember, and `LiveListTests` keeps a page open on each of two households while every change is made in one of them.
A refusal is one sentence for every case, as the route answers one 404 for a household that is not there and one the
caller is not in.

`EnterAsAsync` is new beside `EnterAsync`: the form for work with no HTTP request of its own to read the caller from,
which is what `.claude/rules/tenancy.md` means by "a consumer or a job enters one the same way". It answers an
`EnteredHousehold` — the household id and the caller's name there — and not the scope, which stays inside the domain.

**No negotiation.** The browser opens one WebSocket with `skipNegotiation`, so there is no unsafe request to carry an
antiforgery token on and nothing pinning a cook to one instance of the service. The cost is that there is no fallback
transport: a browser or a network that will not hold a WebSocket open gets no live updates, and sees changes on its next
read instead. That is an acceptable loss because **nothing on the page depends on the connection** — every action reads
the list again anyway.

**A connection is authorised at its handshake and not afterwards**, so it is closed after
`Realtime:ConnectionMinutes` (10) and the page connects again, which revalidates the session. Membership is not left
to that: it is checked again every `Realtime:RecheckSeconds` (PC-456), because a notice names a member.

## PC-451 A notice, not the list

**The owner's decision:** the socket says only *which list changed and who changed it*. The page then re-reads through
`GET …/shopping-lists` and `GET …/shopping-lists/{listId}` — the same authorised reads it already used.

The reason is isolation. Every byte a member sees still comes through the household filter on the read path, so what
is on a list is checked in exactly one place rather than once at a socket's handshake and never again. The re-read
that follows a notice answers an ex-member 404, and the page then gives up on the connection rather than knocking for
ever. It also keeps read-model work out of the write path.

It does **not**, on its own, make an ex-member's socket harmless: the notice carries `by`, a current member's chosen
name, and `listId`. That is what PC-456 is for, and the first draft of this record was wrong to claim otherwise.

The cost is one extra round trip, which the measured latency leaves ample room for, and one redundant read after a
member's own write, which the page coalesces.

**It is structural, not a convention.** `HouseholdLiveNotice` has three fields — a kind from a closed list, a list id and
a name — and there is nowhere in it for a line, a label, an amount or an account id to travel.
`LiveNoticeTests.A_notice_carries_no_part_of_the_list_and_no_account_id` fails a fourth field.

## PC-452 Announced by the facade, after the write

A notice is sent from the **facade**, after the Business has answered, and only when it succeeded: a refused write
changed nothing, so there is nobody to tell. An idempotent replay announces nothing either — the household was told the
first time and nothing has changed since — which falls out of announcing in the same branch the analytics event is
recorded in.

Announcing never fails a request. `SignalRHouseholdLive` swallows what the broker does to it and logs a warning: a
cook's tick is saved whether or not the other devices hear of it, and the next read is what puts them right. So a
broker that is down costs liveness and never a write.

The transport is a **Gateway** (`IHouseholdLive`, `Gateways/Realtime/`), because the connected browsers are an external
system (`.claude/rules/backend.md`, "Repository and Gateway"). The default is `SilentHouseholdLive`, for a host with no
real-time surface — the domain test host, and any later worker — because nothing is connected to it. The Api replaces it
with the hub's own.

## PC-453 Who added it, on the line

**The owner's decision:** attribution is durable, not only a sentence that flashes past. Every line of the read, and
every source of a merged entry, carries `addedBy`: the name that person chose **in that household** (PC-410), resolved
from the household's own membership. It is never an account id, which no answer carries, and it is null where they have
left the household or their account is gone — the line stays for the people still there and loses whom it names, as a
recipe keeps its place and loses its byline (PC-137's rule). The column it comes from,
`ShoppingListLine.AddedByAccountId`, has been written since RP.5.2 and read by nobody; this is the prompt it was kept
for.

The alternative was the live sentence alone. Reload the page and nobody would know who put the milk on.

The live notice names the same person the same way, from `HouseholdScope.DisplayName`, which `EnterAsync` now carries so
no facade has to ask.

## PC-454 The conflict rules

1. **The server is the only writer.** No page ever applies another page's change: a notice is followed by a re-read, so
   every member is looking at one server answer.
2. **A tick is first wins**, and keeps its time and its ticker: `CheckedAt = CheckedAt ?? now` in one arithmetic
   `UPDATE` (`ShoppingListDataLayer`), so two phones ticking one line in the same instant cannot lose each other's tick,
   whichever order the two land in. Putting a line back is last wins.
3. **A removal beats a tick.** A line that is gone stays gone, and a press naming it changes nothing; the answer is the
   list as it now reads.
4. **An entry press acts only on the lines the page read** (PC-426): a line added since is left as it is.
5. **Two re-reads can cross**, so the page applies only the newest answer it asked for.
6. A notice arriving within a second of this page's own **write** says nothing, because it is almost certainly that
   write's own echo and a page does not tell its own cook that somebody changed the list. It still reads, so a change
   somebody else made in that moment is never lost — only left unattributed. A plain *read* does not start that window:
   a notice a moment after the page loaded is somebody else's and is said.
7. Notices arriving in one moment are **gathered, not replaced**. A change to this list followed within the coalescing
   window by one to another list still reads this list; a `stores` notice behind a `list` one still reloads the stores.
   Keeping only the last would leave whatever the earlier one was about stale with nothing left to correct it.

Rules 5, 6 and 7 are the page's, and each has a spec that fails without it. Rule 2 is the one the restriction names,
and `LiveListTests.Two_members_ticking_one_line_at_once_leave_it_ticked_once`
sends both presses at once and asserts one tick, one count and one entry. That test needs two requests in flight at
once, which the test host's in-memory SQLite — one connection — cannot serve, so the live tests run on a file-backed
SQLite in WAL instead (`HouseholdApiFactory.OnDisk()`). A live page holds a request open for the life of its
connection, which is the same reason.

## PC-455 Reconnecting is the merge

A page that reconnects reads again, and that read is the merge: whatever happened while it was away is in the server's
answer. That is the service's own doing, not something the page has to notice — `HouseholdLiveService` emits a
`reconnect` to the page when a socket it had open comes back, and the page reads everything and names nobody, because
nobody did anything. The server closes every connection at `ConnectionMinutes`, so this is an ordinary event and not an
outage: without it every routine reconnection would leave a gap in which a notice was lost and nothing read again. **There is no offline write queue.** `.claude/rules/frontend.md` and `.claude/rules/pantry.md` describe one
("an offline edit is queued and merged on reconnect"), and it is neither in this prompt's scope nor in its restriction;
a write the page cannot send is refused and said, as it was before. Building the queue — holding ticks and adds while
the network is gone, and reconciling them against a list that moved — is its own prompt, and is recorded here rather
than left to be discovered.

## PC-456 Membership is checked while the connection is open

A notice names a member by the name they chose in the household, so somebody removed from it, or who left it, must
stop being told — and their page is not to be trusted to hang up on itself. Every `Realtime:RecheckSeconds` (30) the
hub enters the household again, in a scope of its own, and aborts the connection the moment it is refused. A check
that could not be made at all leaves the connection standing and tries again, because a database briefly away is not a
removal.

This is what makes PC-451's claim true. Without it an ex-member's socket would go on naming the people still there for
up to the ten minutes a connection lives, and the first draft of this record said otherwise; a review of the tests
found it. The alternative — a registry of connection ids per account, aborted when membership ends — needs to be
shared between instances to work at all, which is a Redis structure of its own; re-entering the household is one read
of data the service already owns and is correct on every instance without anything being shared.
`LiveListTests.A_page_of_somebody_removed_from_the_household_stops_being_told_anything` leaves the household with a
page open and asserts the connection closes and the next change does not reach it.

## PC-457 Only a page this gateway served opens a connection

A hub's upgrade is a `GET`, so the antiforgery token every unsafe request carries is not asked of it, and the session
cookie is `SameSite=Strict`, which stops a cross-site page but not a sibling host under the same site. So the gateway
refuses a `/hubs` upgrade whose `Origin` is present and is not its own (`session.foreign_origin`). A caller that sends
no `Origin` at all is not a browser — a mobile app has no page to be tricked through — and is left to the token it
carries.

## What the gateway does and does not need

YARP "enables proxying WebSocket and SPDY connections by default"
([Microsoft Learn](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/yarp/websockets), read for this
prompt), so the gateway registers no WebSocket middleware and the `household-hub` route is an ordinary one. The same
page notes YARP's default cluster `ActivityTimeout` of 100 seconds; SignalR's own server-to-client ping is every 15
seconds by default, well inside it, so an idle connection is not torn down for being quiet.

## What was measured

`LiveListTests.A_change_reaches_the_other_members_page_in_under_two_seconds_and_says_who_made_it` times a change from
the moment the writing member's request is sent to the moment the other member's page is told, over a real WebSocket on
the test host, and asserts it against the 2 s budget. It prints the figure as well, so a run says what the budget was
met by: **7–81 ms** across runs on this machine — the high end is a cold first connection — which includes the write
itself, the facade's notice and the socket. That is the transport and not a network — the budget is what a shop's connection has to meet — and what the
measurement shows is that the hop itself is not where the two seconds would be spent.
