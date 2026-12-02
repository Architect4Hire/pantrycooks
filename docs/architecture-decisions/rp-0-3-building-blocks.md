# RP.0.3 Building Blocks and Messaging Decisions

Decisions taken while building the shared building blocks and the Service Bus messaging every service uses
(RP.0.3). They extend [`baseline.md`](baseline.md) and [`rp-0-2-solution-skeleton.md`](rp-0-2-solution-skeleton.md)
and continue their numbering. Where the owner chose, the record says so.

Date: 2026-12-02.

| ID | Decision | Status |
| --- | --- | --- |
| PC-19 | The gateway mints service tokens, on an internal endpoint | Decided by the owner |
| PC-20 | The envelope, the outbox and the dispatcher's policy | Decided |
| PC-21 | The consumer host: inbox, backoff then abandon, dead-letter reasons | Decided by the owner (retry) |
| PC-22 | Subscriptions filter with one correlation rule per event type | Forced by Aspire 17's API |
| PC-23 | Idempotency keys arrive with the building blocks | Decided by the owner |
| PC-24 | Two throwaway sample services, always on, until RP.0.5 | Decided by the owner |
| PC-25 | `PantryCooks.BuildingBlocks.Testing`, and services' tests on SQLite | Decided |

## PC-19 The gateway mints service tokens, on an internal endpoint

`baseline.md` listed the service-to-service token issuer as **proposed**, to be confirmed before this prompt. The
owner confirmed the proposal on 2026-12-02: the **gateway's internal token endpoint** issues every
`token_use=service` token.

- `POST /internal/v1/tokens` is served on a second gateway endpoint, `internal`, which the AppHost declares
  **not external**. Services reach it by service discovery (`http://_internal.gateway`); the browser cannot reach it.
  On the public port the same path is a 404 like every other `/internal/` path. The port is checked on the
  connection, not on a `Host` header a caller writes.
- A service authenticates with HTTP Basic: its name and its `service-credential-<service>` (a generated, persisted
  Aspire secret, one per service). The gateway is given every credential and mints only for an audience that has one,
  so it never mints for something that is not a PantryCooks service.
- **Only along a declared edge.** The AppHost lists the synchronous reads services make of one another
  (`internalCalls`); each entry is both the caller's reference to the callee and an
  `InternalTokens:AllowedAudiences:<caller>` entry at the gateway. A caller asking for any other audience is refused
  (`tokens.audience_not_allowed`, 403), so one leaked credential reaches one service's internal API, not all of them.
- A call made on a user's behalf sends the user token the caller received; the gateway validates it with the rules a
  service applies, **for the caller's own audience only** (a service cannot borrow a user token minted for another),
  and copies its subject into a signed `acct` claim. Nothing else of the user token travels.
- Tokens: ES256, issuer `pantrycooks-gateway`, audience `pantrycooks-<service>`, 60 s (a two-minute cap every
  service enforces). Callers cache per audience (and per user token, by hash) and refresh 20 s before expiry.
- Every service validates only its own audience. Which **kind** of token a route takes is decided by the route, not
  the controller: `/internal/**` takes only service tokens, every product route only user tokens; both are the
  default policy, and a public read opts out with `[AllowAnonymous]`. Internal session routes, `/api/v1/internal/**`,
  count as internal too. A service refuses to start if an internal route allows anonymous callers or carries no
  authorization at all.

**Consequences:** the gateway is a dependency of every service-to-service call, as `baseline.md` foresaw. A token is
cached for most of its minute, so a gateway restart is felt as a delay of at most one fetch. User tokens for browser
requests arrive with sessions in RP.0.5; the issuer can already mint them.

## PC-20 The envelope, the outbox and the dispatcher's policy

**Envelope** (application properties): `MessageId` (the outbox row id, also the Service Bus `MessageId`, stable
across retries), `EventType` (`<Service>.<Name>.v<N>`), `OccurredAt` (UTC, round-trip format), `CorrelationId`
(the gateway's `X-Correlation-Id`, or the inbound message's), `CausationId` (the inbound message's id, when one is
being handled), `Producer`, `HouseholdId` or `AccountId` when the contract implements `IHouseholdMessage` or
`IAccountMessage`, and `traceparent`. The session id is the contract's `IOrderedMessage.OrderingKey`. The body is
the JSON contract; readers skip fields they do not know.

The outbox, inbox and idempotency entities and their sets are **internal** to the building blocks, so a service
cannot name them, let alone add a row that skips `IOutbox`'s producer check. Tests read them through
`ServiceTestHost.OutboxAsync()` and `InboxCountAsync()`. `BannedSymbols.ServiceBus.txt` bans the Service Bus client,
sender, processor and receiver everywhere but `BuildingBlocks.Messaging`, though the client is in DI.

**Contracts** are `<Name>V<N>` records in a service's `*.Contracts`, marked `[IntegrationEvent("Service.Name", N)]`
or `[IntegrationCommand("Service.Name", N, "queue")]`. An event goes to `<service>-events`; the first segment of its
name is its producer, and the outbox refuses to publish another service's event.

**Outbox** (`<schema>.OutboxMessages`): `IOutbox.Enqueue` adds a row through the service's own `DbContext`, so it
commits or rolls back with the state change. There is no other public way to publish: the Service Bus sender is
internal to `BuildingBlocks.Messaging`, and the only assembly that names the SDK (`ServiceBoundaryTests`,
`ServiceBoundaryShapeTests`).

**Dispatcher** (a hosted service in each Api): woken at once by a commit that wrote outbox rows, and polling every
2 s regardless. A pass claims up to 50 due rows under a two-minute lease (`Status` and `LeasedBy` are concurrency
tokens, so two instances never both claim a row), sends each, and records each outcome on its own:

- accepted → `Sent` (deleted after 7 days);
- refused → back to `Pending`, retried after 5 s, 10 s, 20 s … capped at 5 minutes;
- refused 10 times, or refused once with an error the broker marks permanent (no such entity, a message too large)
  → `Failed`: a metric (`pantrycooks.outbox.failed`) and an error log, and never sent again on its own.
- An ordered message is sent only when it is the earliest unsent message of its session, at most one per session
  per pass, so a refusal holds back the rest of its stream rather than letting a later message overtake it.

**Replay** of a `Failed` message is setting its row back to `Pending` with `Attempts = 0` once the cause is fixed;
the next pass sends it with its original id, and consumers' inboxes absorb any duplicate. An ops route for it belongs
to the first prompt that needs a replay by hand.

**Tracing:** the outbox row keeps the request's trace context; the publish span is its child and the consumer's
span the publish span's, so one trace runs from the gateway through the request, its message and the consumer. An
idle poll runs under an unrecorded parent so its queries are not exported as a trace every two seconds.

## PC-21 The consumer host: inbox, backoff then abandon, dead-letter reasons

One processor per source (a subscription or a queue), peek-lock, completion by hand, eight messages at once (eight
sessions, one message each, for an ordered source). For each message:

1. A missing or unreadable `MessageId`, `EventType`, `OccurredAt`, `CorrelationId` or `Producer` → dead-letter
   `envelope.invalid`, naming the property.
2. A type the source does not handle → completed and ignored. An event whose `Producer` is not the service that
   owns it → dead-letter `envelope.invalid`: it did not come from that service's outbox.
3. A body that is not the contract → dead-letter `body.invalid`, naming the JSON path, never a value.
4. Otherwise, in one transaction on the service's context: a message already in `<schema>.InboxMessages` for this
   handler is completed unhandled; else the handler runs (calling the service's facade), the inbox row is added,
   and both commit. Two instances racing on one message are settled by the inbox's primary key.
5. `PoisonMessageException` → dead-letter `handler.poison` with the handler's own words.
6. Any other failure → **wait `min(2^(n-1) s, 30 s)` for delivery `n`, holding the lock, then abandon**. Service Bus
   dead-letters it itself (`MaxDeliveryCountExceeded`) after **10** deliveries, declared on every subscription and
   queue with a one-minute lock. The owner chose this over abandoning at once (ten attempts in seconds) and over
   rescheduling a copy (real backoff, but a second message to keep in step with the first).

Handled inbox rows are deleted after 30 days. Projections compare versions with `ProjectionGuard`; the inbox catches
duplicates, not stale messages, and an unordered subscription handles eight at once, so **the write itself must carry
the newer-than condition** (a conditional `UPDATE … WHERE SourceOccurredAt < @incoming`, as the sample consumer's
repository does), not only the read before it. Failed handling logs the exception's type, never its text. The
decision-to-broker mapping is one method (`ServiceBusConsumerHost.SettleAsync`) behind a seam its tests drive. Every service's dead-letter queue is read with an ordinary receiver on
`<topic>/subscriptions/<service>/$deadletterqueue`; resubmitting one is sending it again with the same
`MessageId`, which the inbox makes safe.

## PC-22 Subscriptions filter with one correlation rule per event type

`.claude/rules/messaging.md` allows a SQL or correlation filter. Aspire 17's `AzureServiceBusRule` exposes only a
correlation filter, so each subscription carries **one rule per handled event type**, matching the `EventType`
property exactly; Service Bus ORs them. `PantryServices.AddSubscriber` declares them, with `MaxDeliveryCount`, the
lock and dead-lettering on expiry. Topics are still declared with their first subscriber (PC-18), now through
`AddEventTopic`.

**Caveat for deployment:** a subscription created in Azure gets a `$Default` true-filter unless it is removed. The
emulator creates only the declared rules. Consumers ignore unknown types (PC-21, step 2), so a leftover `$Default`
costs deliveries, not correctness; the deployment prompt should remove it.

## PC-23 Idempotency keys arrive with the building blocks

RP.0.3's scope did not list them; the owner chose to include them. `IIdempotentCommandExecutor` (ported from
CreatorPantry) runs a facade's command at most once per **(account, household or none, operation, key)**: the
operation's writes, its outbox rows and the record of its result commit in one transaction; a repeat replays the
result with `Idempotent-Replayed: true`; a key reused for a different request is `idempotency.key_reused` (422); a
failure is never remembered. Keys last 24 hours. A replay does not run the operation, so **a facade authorizes before
calling the executor**, on every request. A service's `AccountDeletionRequested` handler erases the account's keys and
its sent outbox rows with `TransportDataErasure.EraseAccountAsync`; there is no ambient query filter on the table,
because every read of it is already scoped to the session's account. The request fingerprint is HMAC-SHA256 under the generated
`idempotency-fingerprint-key`, so the request itself is never stored.

## PC-24 Two throwaway sample services, always on, until RP.0.5

`SamplePublisher` and `SampleConsumer` exist to prove the building blocks end to end and to give the guard tests
real services to read. They follow the full service shape (Api, Domain, Contracts, Tests, own schema, migrations,
topic, subscription, gateway routes). The owner chose to run them under every `aspire run` rather than behind a
switch. **The first real service (RP.0.5, Identity) deletes** both, `samplepublisher-events`, their gateway routes,
their MigrationService registrations, their test projects and their `ServiceBoundaryShapeTests` and
`ApplicationModelTests` entries, and replaces the journey in `tests/PantryCooks.EndToEnd` with its own. Every such
place is marked `THROWAWAY (RP.0.3)`.

Their public routes are `[AllowAnonymous]` only because there are no sessions until RP.0.5; a real product route
never writes anonymously.

## PC-25 `PantryCooks.BuildingBlocks.Testing`, and services' tests on SQLite

A fifth building block, referenced by test projects only, holds what every service's tests share:

- `ServiceTestHost<TContext>`: the service's context on in-memory SQLite with the real outbox, dispatcher and
  consumer pipeline, a recording publisher in place of the broker, and a `TestClock`. Real transactions over a real
  relational database, with no Docker, so CI's unit job stays fast. SQLite has no schemas; instants are stored there
  as UTC ticks, exact to the tick, so ordering and comparisons behave as on SQL Server.
- The guard checks behind each service's `ServiceBoundaryTests` (compiled references: no other service's Api, Domain
  or Worker, no Service Bus SDK), `SchemaOwnershipTests` (the **SQL Server** model and migration script: every
  table, statement and the history table in the service's schema), `EventContractTests` (the reviewed
  `Api/Snapshots/events-v1.json`, regenerated with `UPDATE_EVENT_SNAPSHOT=1`, and no secret, token, prompt, diet or
  allergen field; a breaking change — a message or field removed, a type changed, a field made nullable or added as
  required — fails even while regenerating) and `ProblemCatalogTests` (every `.conflict` code classified with `[RetryAdvice]` or reviewed).
- `TestGatewayTokens`: tokens signed with a throwaway key, for a service's own API tests.

`ServiceBoundaryShapeTests.Every_service_has_its_guard_tests` fails a service test project without the three guard
classes or the snapshot. Cross-service behaviour on the real stack — SQL Server 2025 and the emulator — is
`tests/PantryCooks.EndToEnd`, whose containers are made ephemeral so a run starts from empty data and never touches a
developer's volumes.

## Smaller decisions

- **BuildingBlocks is five projects**, not the three `.claude/rules/services.md` lists: `PantryCooks.BuildingBlocks`
  (results, problems, time, tokens, message contracts, idempotency contract, the service HTTP surface),
  `.Persistence` (the context base, outbox, inbox, idempotency store; it needs EF, so the store lives here rather than
  in the core), `.Messaging`, and `.Testing` and `.Tests`.
- `ProblemRetry` and the HTTP-level problem codes moved from ServiceDefaults to BuildingBlocks
  (`ProblemCodes.ForStatus`), as RP.0.2's review asked; ServiceDefaults references BuildingBlocks for them.
  `ProblemResults.RetryFor` reads each code's `[RetryAdvice]` from the assemblies a service registers at startup.
- `IClock` is the application clock; `BannedSymbols.txt` bans the system and server-local clocks everywhere but
  test projects and the AppHost.
- The SSR resource no longer has an npm installer of its own (`WithNpm(install: false)`): two installers in one
  `node_modules` raced on the first `aspire start` of this prompt, and the loser failed the run with `ENOTEMPTY`.
  `web-build` installs, and SSR already waited for it.
- No service has an OpenAPI snapshot yet: the samples' routes are throwaway, and `OpenApiContractTests` arrives with
  the first real service's first route (RP.0.5).

## Known gaps, accepted for now

Raised by the RP.0.3 reviews and left for the prompt that owns each:

- **The internal token endpoint is plain HTTP** inside the Aspire network, so service credentials cross it
  unencrypted. A deployment prompt puts TLS on it (or a private network) before anything runs outside a developer's
  machine.
- **A long outage can exhaust `MaxDeliveryCount`.** Ten deliveries with the backoff above span about two and a half
  minutes; a database down for longer dead-letters good messages as `MaxDeliveryCountExceeded`, which is told from
  poison only by its reason. The replay is resubmitting them (PC-21); an ops route and an alert on dead-letter counts
  come with the first service whose messages matter (RP.0.5).
- **A `Failed` outbox head blocks its ordered stream** until it is replayed, by design; the replay is by hand until
  the same ops route exists.
- **Ordered streams are ordered by the producer's clock**, which across two instances writing the same aggregate at
  once can disagree with commit order. A service that needs strict order serializes writes to the aggregate (it has
  a concurrency token anyway).
- **A backoff holds a processor slot**, so eight failing messages stall a subscription for up to 30 s at a time: the
  cost of the retry policy the owner chose.
- The guard against forbidden fields reads top-level property names only.

