---
name: add-integration-event
description: Publish or consume a PantryCooks integration event or command over Azure Service Bus, through the outbox and inbox, with versioning, projections and tests.
---

# Add an Integration Event or Command

Read `.claude/rules/messaging.md` and `.claude/rules/services.md` first. The building blocks and their policies are
recorded in `docs/architecture-decisions/rp-0-3-building-blocks.md` (PC-20..PC-22).

## The building blocks to use

- Contract: a `<Name>V1` record implementing `IIntegrationEvent` (or `IIntegrationCommand`) with
  `[IntegrationEvent("Service.Name", 1)]` (or `[IntegrationCommand("Service.Name", 1, "queue")]`), from
  `PantryCooks.BuildingBlocks.Messages`. Add `IHouseholdMessage`/`IAccountMessage` for owner data and
  `IOrderedMessage` when a consumer needs per-aggregate order.
- Publish: `IOutbox.Enqueue(message)` in the DataLayer, then the same `SaveChanges` (or transaction) as the change.
- Consume: an `IIntegrationMessageHandler<T>` in the consumer's Api, registered in `Program.cs` with
  `builder.AddServiceMessaging(m => m.Subscribe<TEvent, THandler>())` (or `Receive<TCommand, THandler>()`); throw
  `PoisonMessageException` for what can never succeed. Projections use `ProjectionGuard`.
- Topology: `messaging.AddEventTopic(...)` for a topic's first subscriber, then `topic.AddSubscriber(consumer, ordered,
  "Service.Name.v1", …)` in `src/AppHost/PantryCooks.AppHost/AppHost.cs` (`PantryServices`).
- Tests: `ServiceTestHost<TContext>` from `PantryCooks.BuildingBlocks.Testing` — `DispatchAsync()` and `Published`
  for the producer test, `DeliverAsync(message, envelope => …)` for duplicate, out-of-order, unknown-field and poison
  deliveries; `EventContract.Differences` for the snapshot.

## Publishing

1. Decide it is an **event** (a fact others may react to; topic `<service>-events`) or a **command** (work exactly one
   other service must do; that service's queue). A command is owned by the receiving service's `*.Contracts`.
2. Define the type in the producer's `*.Contracts` as `<Name>V1`: ids and the facts consumers need, UTC timestamps,
   the owner id (`HouseholdId` or `AccountId`) when it is about owner data. No secrets, no whole aggregates, no
   diets or allergens unless the consumer is allowed to hold them (`.claude/rules/tenancy.md`).
3. Write it to the outbox **in the same DataLayer transaction** as the state change.
4. Regenerate the producer's `events-v1.json` (`UPDATE_EVENT_SNAPSHOT=1`) and read the diff.
5. Producer test: the event is written with the change and rolled back with it.

## Consuming

1. Add the subscription (with an `EventType` filter) or queue to the AppHost, and the handler in the consumer's `Api`
   (or `Worker`) project, behind the BuildingBlocks consumer host and inbox.
2. The handler calls the consumer's own facade; it revalidates any household or account id and never trusts a
   message to authorize a user action.
3. Projections store the source version/`OccurredAt` and ignore older events; deletes and hides are events too.
4. Use a session id (the aggregate id) only when per-aggregate ordering is required.
5. Consumer tests: duplicate delivery (inbox), out-of-order delivery, unknown fields, poison input dead-lettered with
   a reason, and the two-owner isolation case.

## Changing an event

Additive optional fields only. Anything else is `<Name>V2`, published beside V1 until every consumer has moved; V1 is
retired by a decision record. Run `@service-boundary-auditor`.
