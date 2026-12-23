# Backend Architecture

Every HTTP feature follows:

```text
Controller → Facade → Business → DataLayer → Repository | Gateway
```

## Service and module ownership

That seam lives **inside one service** (`.claude/rules/services.md`). Each service has its own
`PantryCooks.<Name>.Api` (controllers, internal endpoints, event consumers) and `PantryCooks.<Name>.Domain`
(`Facade/Business/Data/Managers`, its `<Name>DbContext` on its own schema, its migrations). A service may have internal
modules (`Modules/<Context>/`); traffic between them is facade to facade, exactly as before.

A service's **Managers** area holds its ViewModels, ServiceModels, domain models, validators and policies. Types other
services need — integration events, internal API models — live in its `*.Contracts` assembly and nowhere else.

Across services, nothing but `*.Contracts` crosses: no shared entity, repository, DataLayer, `DbContext`, validator
or domain model. A Business that needs another service's data calls a facade that uses that service's typed internal
client (through a Gateway class, like any external system) or reads a local projection.

## Layer ownership

### Controller

- Lives only in the service's `PantryCooks.<Name>.Api/Controllers`; internal (service-to-service) endpoints live in
  `PantryCooks.<Name>.Api/Internal` under `/internal/v1/`.
- Accepts and validates HTTP-shaped ViewModels.
- Resolves route context and calls one facade operation.
- Maps expected results to consistent HTTP responses.
- Contains no EF Core, cache, external-provider, or domain logic.

### Facade

- Public application boundary used by controllers, internal endpoints, event consumers, AI plugins and workers.
- Coordinates validation, membership/policy checks, cache lookup, and Business calls.
- Returns ServiceModels or explicit result types.
- Does not query `DbContext` or call repositories directly.
- It calls a **Gateway** in one reviewed case, listed here with its reason, and otherwise never: a gateway is the
  DataLayer's to choose.
  - `IHouseholdLive` from `ShoppingListFacade` and `StoreFacade` (RP.5.7): telling a household's open pages that
    something changed. It is deliberately **not** in the transaction and deliberately **not** the outbox — a notice is
    best-effort and carries no content, so nothing is lost by losing one and the next read puts every page right. Put
    in a DataLayer it would sit inside the transaction it must stay out of; put in Business it would make a domain rule
    depend on a socket. It is the same shape as the cache coordination a facade already owns: outward, after the fact,
    and nothing below it depends on it. `HouseholdLive.Quietly` is how it is called, so no implementation of the
    interface can cost a write.

### Business

- Owns domain invariants, resource authorization, deterministic calculations, and model translation.
- Calls DataLayer only — with one exception: a Business may call another Business **in its own module** to reuse a
  rule that one owns (a transition gate, a chain), rather than copy the rule or push it into a DataLayer. Each such
  pair is listed here when it is added, with the reason. Never across modules: that is facade to facade.
  - `RecipeAdminBusiness` → `RecipeContentBusiness` and `RecipeSubmissionBusiness` → `RecipeContentBusiness`
    (RP.3.5): an editor's save and a member's submission write the same recipe, so what a recipe may **be** — the
    title, the groups, the lines and their parses, the steps and their references, the times, the yield, the
    difficulty, the taxonomy and the pictures — is one Business's and both callers ask it. Two copies of those rules
    would be two answers to one question, and the second would be the one a cook's submission was judged by (PC-304).
  - `MealPlanBusiness` → `ShoppingListBusiness` (MP-02, RP.5.10): building the week's plan into a list answers with
    **the list as a cook reads it** — its entries merged across recipes, its aisles in the store's order, who added
    each line (RP.5.3, RP.5.4, RP.5.7) — which is the shopping list Business's one answer to that question. The build
    decides what goes on the list; it does not work out again what the list then says.
  - `AiTaskBusiness` → `AiMeteringBusiness` (RP.3.3): the run pipeline admits a run against the account's allowance
    before it calls a capability's handler, and charges its attempts after. The allowance rules — which period an
    instant falls in, what may be reserved, what a call costs — are the metering Business's to own, and copying the
    admission arithmetic into the run would give the platform two answers to one question.
- Does not know about HTTP, EF tracking, provider SDK response types, or cache transport.

### DataLayer

- Composes complete persistence operations and owns transactions.
- Chooses repository and gateway calls and implements cache-first/staleness workflows.
- Does not make product decisions that belong in Business.

### Repository and Gateway

- Repositories contain EF Core queries and persistence only.
- Gateways contain external HTTP/SDK concerns only. **Another PantryCooks service is an external system**: its typed
  internal client is called from a Gateway with a timeout and resilience policy, and its models are mapped there.
- Provider response types are mapped at the integration boundary.

## Contracts

- Interfaces exist between every layer and are injected through constructors.
- `CancellationToken` flows through every asynchronous call.
- ViewModels, ServiceModels, domain entities, EF entities, and provider DTOs have explicit boundaries.
- EF entities never cross the API boundary.
- Use `ProblemDetails` with stable error codes for failures.
- Avoid generic repositories when a purpose-built query communicates intent better.

## Validation and transactions

- Shape validation occurs at the edge with FluentValidation.
- Domain invariant validation occurs in Business.
- External constraints are verified by Gateways/DataLayer and translated into application results.
- DataLayer defines the transaction boundary for multi-write operations.
- Side effects that must follow a committed transaction use the service's outbox (`.claude/rules/messaging.md`) or a
  durable job record. A transaction never spans two services.
- An admin or moderator action is recorded with `IAdminAuditLog.Record` **from a DataLayer**, immediately before the
  write and inside its transaction, as `IOutbox.Enqueue` is (RP.3.1, AD-09): a DataLayer that opens a transaction
  clears the change tracker first, so a row recorded above it is thrown away, and a change that refuses must record
  nothing. What to record is a Business's decision, carried down as an `AdminAuditEntryDraft`.

## Limits

- A route that starts AI work, stores an upload, renders an export, searches, scans a barcode or receipt, calls a
  grocery partner, submits user-generated content, or creates a household carries `[OperationLimit(LimitedOperation.X)]`. The numbers live in
  `Limits` (`LimitsOptions`), never in a controller. `LimitedOperation` does not exist yet: the prompt that builds it
  adds the attribute to the routes RP.0.8, RP.0.11 and RP.1.1 recorded as waiting for it.
- A route that raises its request-body limit sets the same number on the API action and on the gateway route, and
  `UploadRouteLimitDriftTests` fails when the two disagree (`.claude/rules/media.md`).
- In-progress caps and daily budgets are counted from the rows the work writes, inside the household or account filter.
  They are checked at the request — after replay detection, so a replay is never refused — and checked again in
  the worker before anything is spent.
- A refusal is `LimitRefusal.*`: a `limits.*.exhausted` 429 carrying the caller's own figures only.

## Defects

The following are architectural defects: a project reference to another service's `Api`, `Domain` or `Worker`; an
entity, query or migration touching another service's schema; publishing an event outside the outbox; `DbContext` in
controllers/facades, a repository called from Business, provider SDK types in ServiceModels, `Facade/Business/Data` folders under the API project, synchronous blocking of asynchronous I/O, or household/account identifiers trusted from the client.

