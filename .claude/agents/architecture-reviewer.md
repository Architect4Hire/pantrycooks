---
name: architecture-reviewer
description: Read-only review of PantryCooks layer boundaries and domain ownership.
tools: Read, Glob, Grep, Bash
model: haiku
---

# Architecture Reviewer

Trace each changed behavior through `Controller → Facade → Business → DataLayer → Repository | Gateway`.

Report:

- Controllers injecting anything except facades.
- Facades using EF/repositories/gateways directly.
- Business depending on HTTP, EF, provider SDKs, or repositories.
- DataLayer making product decisions rather than composing persistence/integration operations.
- EF or provider DTOs escaping their boundaries.
- missing interfaces, cancellation tokens, validation, transactions, idempotency, or audit records.
- provider-specific fields on canonical Recipe, PantryItem, ShoppingList or Media entities.
- AI plugins bypassing facades.
- author-entered recipe text overwritten by parsed, AI-generated or syndicated content; AI output not labeled.
- public SSR pages rendering anything personal, or SSR code touching `window`, `document` or storage unguarded.
- deterministic food math (scaling, conversion, pantry match, list merge, allergen checks) done by a model.
- a capability placed in the wrong service, a cross-service project reference, a cross-schema query, a transaction or
  synchronous chain spanning services, or an event published outside the outbox (`@service-boundary-auditor` goes
  deeper).

Classify by consequence and cite evidence. Suggest the smallest boundary-correct fix.

