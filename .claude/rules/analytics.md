# Analytics and Experiments

First-party measurement only (NF-11, RP.0.11). There is no third-party tracker, no tag manager and no analytics
SDK anywhere in PantryCooks; the funnel is a table in each service's own schema, written by the building blocks.

## The event catalogue

- Every event is declared in `AnalyticsCatalogue` (`BuildingBlocks/Analytics`) with its name, its version and its
  fields. A service records one with `IAnalyticsLog.Record(AnalyticsEventNames.X, …)` from a **Facade**, never from a
  controller, a repository, a model's tool call or the browser.
- A field is one of six kinds and nothing else: `Id`, `Count`, `Duration`, `Flag`, `Choice` (a value from the
  catalogue's own closed list) and `Token` (a configured lower-case token, such as an experiment's key). **There is no
  text kind**, so a search term, a review body, a note, a title or an address cannot be recorded, however the call is
  written. A question about text becomes a count or a flag: `termCount`, `hasText`.
- A field whose name reads as sensitive or as content (`diet`, `allergen`, `health`, `query`, `text`, `name`,
  `email`, `household`, …) fails `AnalyticsCatalogueTests`. Only a `Flag` is exempt, because one bit carries nothing.
- An undeclared event, an undeclared field, the wrong kind, a value out of range, a choice the field does not offer
  or a token that is not one throws `AnalyticsContractException`. Nothing is recorded.
- Adding an optional field is compatible. Renaming one, removing one or changing its kind is a new version (`v2`)
  declared beside the old one, as an integration event's change is.
- A new surface, a new choice value or a new event is a reviewed change to the catalogue, in the change that needs
  it — never a literal at a call site.

## Consent and identity

- The only identity a row may hold is `AccountId`, and it is set **only** when both hold: the gateway's user token
  carries the `analytics` consent claim (RP.0.8's purpose, PC-47), and the recording service has declared
  `ErasesAnalyticsAccounts()` — which it may do only if it really erases those rows when the account is deleted
  (PC-82). Unset and denied behave the same, and a service that has not declared the erasure records anonymous
  counts whatever the caller consented to.
- Identity reports the answer with the session; the gateway keeps it in its ticket and stamps it on the user token it
  mints for each service, and refreshes the ticket when a consent write succeeds. A service therefore needs no
  consent projection, makes no call of its own, and never reads consent from a request.
- A visitor who is not signed in is **never** identified: no visitor id, no cookie id, no fingerprint. A service
  token carries no consent claim, so work done for an account by a consumer, a job or a worker is anonymous.
- No event carries a household id, a member, an address, a network address, a user agent, a URL or a referrer
  string, and none carries diets, allergens or anything health-related (NF-09, `.claude/rules/tenancy.md`).
- A row's request handle is the server's own span id. Never the correlation id or the trace id: a caller chooses
  both, so either would be the caller's characters in the store and, repeated, an identifier for a visitor who is
  not signed in (PC-83).
- An account's rows are deleted with the account, through its service's account-data list. The account is dropped
  from a row at `Analytics:SubjectRetention` (90 days), leaving an anonymous count, and the row goes at
  `Analytics:RowRetention` (400 days).

## Recording

- Recording never slows or fails what the person asked for: the row goes into a bounded buffer and a background
  writer saves batches into the service's own schema. A full buffer drops rows and counts the drops
  (`pantrycooks.analytics.dropped`) — the funnel is approximate by design, and never a reason to refuse a request.
- Only a successful operation is recorded. A refused request did nothing worth measuring.
- The retention sweep runs when the host starts and then on its interval, in bounded batches: a service that
  restarts often must still keep its 90-day and 400-day promises, and a long-neglected table is cleared in steps.
- Nothing is recorded per keystroke: a type-ahead is noise, a deliberate action is not.
- The store is queried inside the owning service. A funnel that spans services is joined by the reporting path
  (RP.12.21, RP.13.x), not by a cross-schema query, which `SchemaOwnershipTests` refuses.

## Experiments (A/B flags)

- An experiment lives in configuration (`Experiments:<key>`: `State`, `Salt`, `Control`, `Winner`, `Variants` with
  weights). There is no experiment in code and no assignment row in any database.
- Assignment is deterministic — `SHA-256(salt | experiment | accountId)` into buckets — so one account always gets
  the same variant and two hosts agree without talking.
- Only a consenting signed-in account is assigned; everyone else gets the control. A public page must stay identical
  for every visitor, or the edge cannot cache it (`.claude/rules/gateway.md`).
- An exposure (`experiment_exposed`) is recorded for an assigned subject only, never for people a rollout or an
  off switch simply handed a variant.
- A flag read is server-side. There is no browser-facing flag route until a prompt designs one, and no page varies
  on a flag the server did not decide.
