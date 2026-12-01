---
name: add-integration-event
description: Publish or consume a PantryCooks integration event or command over Azure Service Bus, through the outbox and inbox, with versioning, projections and tests.
---

# Add an Integration Event or Command

Read `.claude/rules/messaging.md` and `.claude/rules/services.md` first.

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
