# Messaging (Azure Service Bus)

Services talk asynchronously through Azure Service Bus. Locally it runs as the **Service Bus emulator**, orchestrated
by Aspire, so development uses the same topics, subscriptions, queues and filters as Azure.

## Topology

- **One topic per publishing service**: `identity-events`, `catalog-events`, `recipes-events`, `search-events`,
  `community-events`, `editorial-events`, `household-events`, `commerce-events`, `ai-events`, `media-events`,
  `notifications-events`.
- **One subscription per consuming service** on each topic it reads, named for the consumer (`recipes-events/search`),
  with a SQL or correlation filter on the event type so it receives only what it handles. Recipes is Editorial's first
  subscriber beyond Identity: the test kitchen's verdict on a recipe reaches it as `Editorial.RecipeTested`, which is
  the one thing that sets a recipe's mark (RP.4.2).
- **One queue per service that accepts commands**: `ai-requests`, `media-requests`, `notifications-requests`,
  `search-indexing`. A command has exactly one handler. Community is the first producer on `ai-requests`: it asks for
  a moderation score when it queues an item (RP.3.4) — a submitted recipe, since RP.3.7 a review's own words, and
  since RP.3.8 an "I made it" check-in's note and photographs, each of its own queued in the thing's own transaction
  (PC-326). Recipes is the second: it asks for a member's own draft to be read over when that member asks (RP.3.6).
- Topics, subscriptions, queues and filters are declared in the AppHost (and the emulator's configuration it
  generates), never created at runtime by application code.
- Message sessions (session id = aggregate id) are used where a consumer needs per-aggregate ordering (a shopping
  list's lines, a pantry item's deltas). Everything else is unordered and consumers are written to tolerate it.

Check the emulator's current quotas and unsupported features in Microsoft's documentation before adding topology; the
emulator is for development only.

## Envelope

Every message carries, as application properties: `MessageId` (a GUID, stable across retries), `EventType`
(`<Service>.<Name>.v<N>`), `OccurredAt` (UTC), `CorrelationId`, `CausationId`, `Producer`, and `HouseholdId` or
`AccountId` when the event is about owner data. The body is the JSON event, defined in the producer's `*.Contracts`.

Events carry **ids and the facts consumers need**, not whole aggregates. They never carry secrets, tokens, prompt
bodies, receipts, free-text reviews beyond what a consumer must index, or a member's diets and allergens unless the
consumer is listed as allowed to hold them in `.claude/rules/tenancy.md`.

## Publishing (outbox)

- A service writes the event to its own `<schema>.OutboxMessages` **in the same transaction** as the state change.
  The outbox dispatcher (BuildingBlocks.Messaging) publishes it and marks it sent. Publishing straight from a request
  after `SaveChanges` is a defect.
- Dispatch is at-least-once. The `MessageId` is the outbox row id, so a re-send is recognizable downstream.

## Consuming (inbox)

- Every handler is idempotent. The consumer host records each handled `MessageId` in `<schema>.InboxMessages` in the
  same transaction as the handler's changes; a message already in the inbox is completed without re-running.
- A handler resolves and validates the household or account it acts for through the ordinary path before reading
  anything (`.claude/rules/tenancy.md`); an id in a message is trusted only because the producer's outbox wrote it,
  and is still checked to exist.
- Projections apply an event only when it is newer than what they hold (version or `OccurredAt`).
- Transient failures are retried with Service Bus delivery counts and backoff; a poison message goes to the
  dead-letter queue with a reason. Dead-letter queues are monitored and every service has a documented replay path.
- Handlers never call another service synchronously to finish handling an event unless the rule in
  `.claude/rules/services.md` (one hop) allows it.

## Versioning

- Events are contracts. Adding an optional field is compatible. Renaming, removing, changing meaning or type is a new
  event version (`...v2`); the producer publishes both versions until every consumer has moved, then retires v1 by a
  decision record.
- Each service keeps a reviewed snapshot of the events it publishes, `events-v1.json`, beside its OpenAPI snapshot.
  `EventContractTests` fails on any change until the snapshot is regenerated (`UPDATE_EVENT_SNAPSHOT=1`) and the diff
  is read.
- A consumer must ignore unknown fields and unknown event types on its subscription.

## Testing

- Unit-test handlers with the inbox and a fake bus.
- Every event has a producer test (written to the outbox with the state change, rolled back with it) and a consumer
  test (duplicate delivery, out-of-order delivery, unknown fields, poison input to dead-letter).
- Cross-service journeys run in `tests/PantryCooks.EndToEnd` against the AppHost with the emulator.
