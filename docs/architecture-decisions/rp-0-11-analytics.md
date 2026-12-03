# RP.0.11 Event Tracking and A/B Flags Decisions

Decisions taken while building the first-party funnel and the A/B flag service (RP.0.11, NF-11). They continue
[`rp-0-10-shared-schema.md`](rp-0-10-shared-schema.md)'s numbering and answer the question
[`rp-0-8-data-rights.md`](rp-0-8-data-rights.md) left open under PC-47: *"RP.0.11 decides how analytics learns it."*
Where the owner chose, the record says so.

Date: 2026-12-03.

| ID | Decision | Status |
| --- | --- | --- |
| PC-73 | Analytics is a building block in every service's own schema, not a twelfth service | Decided by the owner |
| PC-74 | A field can only be an id, a count, a duration, a flag, a declared choice or a configured token | Decided |
| PC-75 | Consent travels as a signed claim on the gateway's user token | Decided by the owner |
| PC-76 | A consent write refreshes the session before its response is written | Decided |
| PC-77 | Recording is buffered, lossy and off the request path | Decided by the owner |
| PC-78 | Catalog's ingredient lookup is the first producer; nothing is recorded in the browser | Decided by the owner |
| PC-79 | Experiments are configuration, assignment is computed, and only a consenting account is assigned | Decided |
| PC-80 | A row keeps its account for ninety days and its count for four hundred | Decided |
| PC-81 | How a cross-service funnel is read, and where the dashboards come from | Proposed |
| PC-82 | A service names an account only if it has declared that it erases those rows | Decided (review) |
| PC-83 | A row's request handle is the server's span, never the caller's correlation or trace id | Decided (review) |

## PC-73 Analytics is a building block in every service's own schema, not a twelfth service

The prompt's constraint says *"service: BuildingBlocks (analytics events)"*. **The owner chose the per-service
table** over a new Analytics service:

- `BuildingBlocks/Analytics` holds the catalogue, the recorder's contract, the consent-gated subject and the flags;
  `BuildingBlocks.Persistence/Analytics` holds the row, the buffer, the writer and the retention sweep.
- `ServiceDbContext` maps `<schema>.AnalyticsEvents` into every service's own schema, exactly as it maps the outbox,
  the inbox and the idempotency records. The entity is internal to the building blocks, so a service cannot write a
  row except through `IAnalyticsLog`, which is held to the catalogue.
- A service reads its own funnel with plain SQL inside its own schema. No join crosses a schema
  (`SchemaOwnershipTests`), and no service reads another's rows.
- Nothing new is deployed, nothing new is orchestrated, and no decision record for a new service is needed. The
  alternative — one `analytics` schema behind an `analytics-ingest` queue and an internal query API — would have
  answered a cross-service funnel on day one at the cost of a full service skeleton, against the prompt's own
  constraint. PC-81 says how that funnel is read instead.

## PC-74 A field can only be an id, a count, a duration, a flag, a declared choice or a configured token

The restriction is *"no event carries diet, allergen, health or free text"*. Rather than check what a caller passes,
**the kinds make it impossible to pass**:

| Kind | Holds | Example |
| --- | --- | --- |
| `Id` | an opaque server identifier | `recipeId`, `partnerId` |
| `Count` | a whole non-negative number, bounded per field | `resultCount`, `rating` (0..5) |
| `Duration` | whole seconds, bounded per field | `durationSeconds` |
| `Flag` | one bit | `pantryOnly`, `hasPhoto`, `hasText` |
| `Choice` | one value from the catalogue's own closed list | `surface`, `slot`, `origin` |
| `Token` | a configured `^[a-z][a-z0-9-]*$` of at most 40 characters | `experiment`, `variant` |

**There is no text kind**, so no call site can carry a search term, a review body, a note, a title or an address:
a search records `termCount` and `resultCount`, a review records `rating` and `hasText`. A grocery partner is its
integration record's id, not its name, so even a provider's name cannot ride in as words
(`.claude/rules/external.md`).

The ten events, their fields and when each is recorded are `AnalyticsCatalogue`, which is the catalogue: `recipe_viewed`,
`search_performed`, `recipe_saved`, `recipe_planned`, `list_lines_added`, `cart_handed_off`, `cook_started`,
`cook_completed`, `review_submitted`, `experiment_exposed` — the funnel NF-11 names, plus the exposure PC-79 needs.

Two further rules, both guard tests rather than review:

- **A field whose name reads as sensitive or as content fails the catalogue.** The key is split into its camel-case
  words and each is compared whole, so `termCount` and `recipeId` pass while `searchQuery`, `reviewText`,
  `memberName`, `diets`, `allergenCount` and `householdId` do not. A `Flag` is exempt, and only a flag: `hasText`
  says a review had words and cannot say what they were.
- **Nothing identifies anyone but `AccountId`** (PC-75): no household id, no visitor id, no network address, no user
  agent, no URL and no referrer string. "How did you get here" is a `Choice` of nine values, not a URL.

An undeclared event, an undeclared field, the wrong kind, a value out of range, a choice the field does not offer, a
token that is not one, a field set twice and a missing required field each throw `AnalyticsContractException` and
record nothing. A refusal never echoes the value it refused unless that value is a harmless token — the thing a
field refused may be the very text no event may carry — only its length.

Adding an optional field is compatible; renaming one, removing one or changing its kind is a new version declared
beside the old one, as `.claude/rules/messaging.md` requires of an integration event.

## PC-75 Consent travels as a signed claim on the gateway's user token

PC-47 left this open. **The owner chose the gateway-stamped claim** over an Identity event with a projection per
service, and over a synchronous hop with a cache:

- Identity answers its internal session routes with `SessionAccount.AnalyticsConsent` — at sign-in and at every
  session check, which the gateway already makes every five minutes.
- The gateway keeps it in its own session ticket and, when it mints a user token for the service a route belongs to,
  adds the claim `ana=1` **only when it is true**. A token without the claim is a token that may not name the
  account, so unset behaves as denied all the way down.
- `ICurrentCaller.HasAnalyticsConsent` reads it, and `IAnalyticsSubject` turns it into the row's `AccountId` or
  nothing. **A service needs no consent projection and makes no call of its own**, and the browser cannot assert
  consent: the claim is signed and anything the caller sent is stripped at the edge.
- A **service token carries no consent claim**, even when it acts for an account, so an event consumer, a job or a
  worker records an action without naming anyone. The safe direction.
- A visitor who is not signed in is never identified — no visitor id, no cookie id — which also keeps PC-48's rule
  that the server never makes an identifier to hold an answer about not being identified.

**Where the answer is read.** Identity's consent record is account-owned and query-filtered to the caller's own
account (PC-45), and the gateway's session calls act as the *gateway*, not as the account: a read of
`identity.ConsentRecords` there finds nothing, by design. Rather than widen `IgnoreQueryFilters` to a path
`.claude/rules/tenancy.md` does not list, the account's current answer is kept **on the account row**
(`Accounts.AnalyticsConsentVersion`, `Accounts.AnalyticsConsentGranted`), written in the same transaction as the
decision that changed it. `ConsentRecords` stays the record; the two columns are what the session reads, and they
count only while the version is the wording's current one, so raising a purpose's version asks again here as
everywhere else. Neither column is exported: `identity/consent-history.json` already carries every decision in full.

## PC-76 A consent write refreshes the session before its response is written

The claim would otherwise be up to `RevalidationInterval` — five minutes — out of date, and the unsafe direction of
that staleness is a withdrawal that is not yet honoured. So the gateway reads the session from Identity again inside
the request that changed it:

- A route asks for it with `Metadata.RefreshSession` in the route table, so no path is named in code; today only
  `/api/v1/me/consent` does.
- It runs as a **YARP response transform**: the proxied answer's status is known and the response has not started,
  which is the last moment a new session cookie may still be set. The ticket is renewed under the same key — the
  same session, with the new answer — and nothing reaches the browser but that cookie.
- It runs only for an unsafe method with a 2xx answer and an authenticated session, and only when the answer
  actually differs, so an ordinary request pays nothing and a refused write changes nothing.
- Identity unreachable at that moment loses the refresh, not the session: the ordinary check picks the change up
  within its interval. A session Identity now refuses is not ended here either — the next request's check ends it,
  with its own reason.

This is session management, not business logic: the gateway asks the same question it asks on every session check and
keeps the answer in its own ticket. It reads nothing from the response body and decides nothing about consent.

## PC-77 Recording is buffered, lossy and off the request path

**The owner chose** the buffered writer over writing in the action's transaction:

- `IAnalyticsLog.Record` validates against the catalogue, resolves the subject and puts the row in a bounded channel
  (2 048 by default). A background writer saves batches with its own scope and context.
- A full buffer **drops the event and counts it** (`pantrycooks.analytics.dropped`). `TryWrite` on a `Wait` channel
  is used rather than a `Drop*` mode precisely so the drop is counted rather than silent.
- A batch that cannot be written is logged and dropped, not retried forever: a database that is unwell must not grow
  an unbounded queue behind it, and nothing in a batch belongs to a request that is still waiting.
- So **measurement is approximate by design**, and never a reason to refuse or delay a request. Search's 300 ms
  budget and the recipe page's Core Web Vitals do not pay for the funnel.
- A contract mistake still throws: an undeclared field is a bug at a call site, caught by that service's tests, not a
  runtime condition. The validation runs even when `Analytics:Enabled` is false, so a wrong call cannot pass review
  in a host that records nothing.
- The writer also sweeps (PC-80), and on shutdown it is given `ShutdownGrace` to save what is buffered.

**The `add-background-job` skill's shape is deliberately not used.** That skill is for durable work: a job row, an
attempt count, a lease, a heartbeat, a `NeedsAttention` state. None of it fits work that is allowed to be lost and
that no one is waiting for — a job row per recorded event would cost more than the event is worth, and a dead-letter
path for a view count has nothing to recover. The writer is a hosted service in the shape of the outbox dispatcher,
which is the nearest thing in the building blocks.

## PC-78 Catalog's ingredient lookup is the first producer; nothing is recorded in the browser

No service that produces a funnel event exists yet — Recipes, Search, Household, Commerce and Community are later
phases. **The owner chose** one live producer over infrastructure nothing exercises:

- Catalog's public ingredient lookup records `search_performed` with `surface=ingredient-lookup`, `termCount` and
  `resultCount` (0 or 1). The words typed are never recorded, and the asker only with consent.
- The **type-ahead is deliberately not recorded**: it answers every keystroke, and an event per keystroke would be
  noise that says nothing a lookup does not.
- A refused lookup records nothing: it did nothing worth measuring.
- **There is no browser event endpoint in this prompt.** A client-posted event is unauthenticated input, and every
  event in the catalogue is recorded by the service that performed or served the action. The browser-only events —
  cook mode's start and finish — get a decided route in the prompt that builds cook mode, with its own rate limit.
- Each later prompt records its own events as it builds the surface: the recipe page's view, search's queries, the
  recipe box's saves, the plan, the list, the cart, the review.

## PC-79 Experiments are configuration, assignment is computed, and only a consenting account is assigned

- An experiment is `Experiments:<key>` in configuration: `State` (`off`, `running`, `done`), `Salt`, `Control`,
  `Winner` and `Variants` with weights. There is no experiment in code and **no assignment row in any database**.
- Assignment is `SHA-256(salt | experiment | accountId)` into 10 000 buckets against the cumulative weights, so one
  account always gets the same variant, two hosts agree without talking, and a new salt reshuffles a re-run.
- **Only a consenting signed-in account is assigned.** A visitor has no identifier to bucket by, and a public page
  that varied per visitor could not be cached at the edge (`.claude/rules/gateway.md`): they get the control.
- An exposure is recorded **only for an assigned subject** — never for the people an off switch or a rollout simply
  handed a variant, who were never in the experiment. Dedup and aggregation are the reporting path's.
- Configuration that could not be read back is refused at startup: a key or variant that is not a token, a running
  experiment with fewer than two weighted arms or a salt under eight characters, a finished one with no winner, an
  unknown state, a negative weight.
- A flag read is server-side. There is no browser-facing flag route, and no experiment is configured yet: the first
  one arrives with the surface it tests.

## PC-80 A row keeps its account for ninety days and its count for four hundred

Two stages, both configuration, swept by the writer every six hours:

- At `Analytics:SubjectRetention` (90 days) the account is dropped from the row, which stays as an anonymous count.
  Measurement outlives the identity it was measured with.
- At `Analytics:RowRetention` (400 days) the row is deleted — longer than a year, so a season can be compared with
  the last.
- `RowRetention` shorter than `SubjectRetention` is refused at startup: a row would be deleted before its account was
  dropped.
- Two instances sweeping at once is harmless: both passes are bounded set-based statements against the same
  predicate, so there is no lease, no claim and nothing to lose — unlike the outbox, where two senders would send a
  message twice.
- An account's deletion deletes the rows **of a service that names accounts at all**, at once, through that
  service's account-data list (`AnalyticsDataErasure`): Identity does, in its erasure's own transaction. Catalog
  names nobody (PC-82), so it has nothing of an account's to delete.
  `AnalyticsEvents` is on both services' lists as `Delete`, and is not exported:
  the rows are counts of actions with no content, and a service that records an account's actions adds its own file
  to the archive when it joins the export (PC-53).

## PC-81 How a cross-service funnel is read, and where the dashboards come from

Proposed, for the first prompt that needs to follow one person's path across services — RP.1.17's trending and "for
you" rows, RP.12.21's creator analytics, RP.13.x's operational views.

Each service holds its own rows (PC-73), so a question that spans services is answered by a reporting path, not a
query: a read model each service feeds from its own table, or an export into a warehouse. Which one, and who owns
it, is that prompt's decision with the owner. Until then, every funnel question is answered inside one service.

## Review

`@architecture-reviewer` read the change after it was built; its findings and what was done about them are recorded
here when they are applied.

## Known gaps, accepted for now

- **Nothing reads the store yet.** There is no report, no dashboard and no query API: the first is RP.1.17's
  trending, computed in Search's worker from Search's own rows.
- **A cross-service funnel cannot be joined** (PC-81).
- **No browser events** (PC-78), so cook mode's and the recipe page's client-side steps are not measured until their
  prompts arrive.
- **A withdrawal is honoured within one request** for the person who made it (PC-76), but an event recorded in the
  seconds before it still names the account until that account's rows are erased or the subject retention drops
  them. Nothing is at stake today: Identity is the only service that may name an account at all (PC-82), and it
  records no event of its own.
- **No service but Identity may name an account** until PC-53's choreography exists (PC-82). The first service to
  need an identified funnel builds that, declares the erasure and proves it in the same change.
- **`SessionValidator` keeps RP.0.5's narrow catch**: an answer from Identity that cannot be read is a 500 there
  rather than a kept session. It is pre-existing, it is not in this prompt's path, and changing a fail-closed
  session check is RP.0.5's decision to revisit.
- **`Analytics:Enabled` is a switch, not a kill switch**: it stops rows being written, not the catalogue being
  enforced.
- **No `[OperationLimit]`** on anything here: nothing in this prompt is a route, and `LimitedOperation` does not
  exist yet (the same gap RP.0.8 recorded).
- **The drop counters are metrics, not an alert.** A buffer that overflows regularly shows in the dashboard's
  `pantrycooks.analytics.dropped`; who is told about it is RP.13.x's.

## PC-82 A service names an account only if it has declared that it erases those rows

The review found the hole this closes: Catalog recorded a consenting account's lookups, and **nothing in Catalog
erases them**. Identity's deletion erases only the `identity` schema, and the choreography that would tell Catalog to
erase is PC-53's, still proposed — the emulator refuses `identity-events` until something subscribes (PC-18), and
Identity's deletion is immediate and complete by the owner's decision (PC-51). An erased account's rows would have
sat in `catalog.AnalyticsEvents` for up to ninety days.

Rather than build another service's deletion workflow inside this prompt — a cross-service change that would also
reopen PC-51 — the rule is now that **the right to name an account is tied to the duty to erase it**:

- `IAnalyticsSubject` names an account only when its service has called `ErasesAnalyticsAccounts()`. The method's
  name is the promise, and its documentation says what the service must have: an erasure in its own deletion path,
  as Identity has, or a handler for `AccountDeletionRequested` that answers with its own `AccountDataErased`.
- Without that call a service records **anonymous counts only**, whatever the caller consented to. Identity declares
  it (`IdentityDomain.AddAccounts`); Catalog does not, so every row it writes names nobody.
- It is registered in code, not bound from configuration, so a deployment cannot switch identifying on for a service
  whose code cannot erase.
- The day Catalog joins the deletion workflow it declares the erasure in the same change, and its lookups may name
  the consenting account from then on. Its account-data list says exactly that.

The cost is honest: the live producer no longer demonstrates the consent path end to end. It demonstrates the
stricter rule instead, and the consent path is proven in the building blocks' own tests and at the gateway.

## PC-83 A row's request handle is the server's span, never the caller's correlation or trace id

The review's second blocker. The row carried `CorrelationId`, and the gateway accepts an `X-Correlation-Id` from the
caller (up to 64 characters of letters, digits, `-` and `_`) and forwards it; a caller can choose a trace id too, by
sending `traceparent`. Either would have let a visitor:

- write characters of their own into a store whose whole design is that it holds no text (PC-74); and
- **make themselves an identifier** by sending the same value on every request — exactly what PC-75 forbids for a
  visitor who is not signed in, and what erasure could never undo, since erasure matches on `AccountId`.

So the column is `SpanId`: `Activity.Current.SpanId`, which the server generates per request even when the trace id
came from the caller, or a fresh random span id where there is no activity (a job, a test). Rows of one request
still share a handle and can be found in the trace; nothing a caller sent reaches the row. The gateway's echo of the
correlation id, and the logs, are unchanged — a log line is not the funnel.

## Review

`@architecture-reviewer` read the change after it was built and found three blockers, three warnings and four
suggestions. Every blocker and warning is fixed:

- **B1**, the one that mattered most: Catalog named accounts it cannot erase. Fixed by PC-82, with a test that every
  row Catalog writes names nobody, and a test that a service which has not declared the erasure names nobody even
  with consent.
- **B2**: the caller's correlation id reached the row. Fixed by PC-83, with a test that a chosen
  `X-Correlation-Id` reaches neither the handle nor the fields, and that two rows of one visitor do not share it.
- **B3**: the sweep was deliberately skipped on the first pass, so a host restarting more often than the six-hour
  interval never enforced the retention. The skip is gone — the sweep runs at startup — and a test starts the writer
  on a fresh host and waits for the account to be dropped.
- **W1**: the two new `Accounts` columns were not backfilled, so an account that consented under RP.0.8 would have
  read as denied. The migration now copies the latest `analytics` decision per account, written with fully qualified
  names so `SchemaOwnershipTests` can still see that it names nothing outside the schema, and a guard test reads it
  out of the migration script.
- **W2**: a malformed answer from Identity would have escaped the refresh transform as a 500 **after** the consent
  write had committed. `JsonException` is caught with the rest. (`SessionValidator` has the same narrow catch, from
  RP.0.5; it is left as it is, and noted below.)
- **W3**: the sweep ran inline in the write loop and retried on every flush when it failed. It now runs in its own
  loop, in bounded batches (`SweepBatchSize`, `SweepBatchesPerPass`), and a failure waits for the next turn.
- **S1**: a batch lost to shutdown or to a failure before the save was neither written nor counted. Everything after
  the rows leave the buffer is inside the `try`, and every loss is counted.
- **S2**: a route-table test now fails if a route that writes consent does not ask for the refresh.
- **S3**: an experiment's key and its variants are held to the catalogue's sensitive-name rule too, since an
  exposure records both.
- **S4**: PC-80's text and Catalog's account-data comment, which described an erasure that does not run there, are
  corrected above.
