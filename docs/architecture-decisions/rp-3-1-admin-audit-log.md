# RP.3.1 Admin Audit Log Decisions

Decisions taken while building the append-only record of every admin and moderator action (RP.3.1, AD-09). They
continue [`rp-2-3-cook-mode.md`](rp-2-3-cook-mode.md)'s numbering and close three things earlier prompts left for
this one: who changed an ingredient ([`rp-0-9-ingredient-catalogue.md`](rp-0-9-ingredient-catalogue.md), PC-62), the
trail behind the test kitchen's mark ([`rp-1-7-recipe-provenance.md`](rp-1-7-recipe-provenance.md), PC-139), and
RP.1.9's interim tag record ([`rp-1-9-diet-allergen-tags.md`](rp-1-9-diet-allergen-tags.md), PC-152). Where the owner
chose, the record says so.

Date: 2026-12-14.

| ID | Decision | Status |
| --- | --- | --- |
| PC-246 | The audit log is a building block in every service's own schema, and each service answers its own slice | Decided |
| PC-247 | Append-only is the database's refusal, not the application's | Decided |
| PC-248 | Every action is declared in one catalogue; an undeclared one throws and nothing is written | Decided |
| PC-249 | The actor comes from the token; a job with no session records as the service | Decided (review) |
| PC-250 | The row is written by the write it describes, from a draft Business hands down | Decided (review) |
| PC-251 | An account's deletion clears the actor and keeps the action, and Catalog joins the workflow | Decided by the owner |
| PC-252 | Only `PlatformAdmin` reads the log | Decided by the owner |
| PC-253 | RP.1.9's interim tag record is taken over, its rows migrated and its table dropped | Decided by the owner |
| PC-254 | RP.3.1 adds no MFA: NF-08's "MFA for admins" stays set aside by PC-32 | Decided by the owner |

## PC-246 The audit log is a building block in every service's own schema

The prompt's constraint says *"service: every service (BuildingBlocks audit)"*, and the shape follows RP.0.11's
analytics exactly (PC-73):

- `BuildingBlocks/Audit` holds the catalogue, the recorder's contract, the read view's models and the controller
  base; `BuildingBlocks.Persistence/Audit` holds the row, the recorder, the read seam, the append-only DDL and the
  erasure.
- `ServiceDbContext` maps `<schema>.AdminAuditEntries` into every service's own schema, beside the outbox, the inbox,
  the idempotency records and the funnel. The entity is internal to the building blocks, so a service cannot write a
  row except through `IAdminAuditLog`.
- **No cross-schema read.** A service answers only its own rows, at `GET /api/v1/admin/<service>/audit`, which the
  gateway already routes by that service's existing admin prefix — so RP.3.1 adds no edge route. An administrator's
  page reads the services it wants side by side, which `.claude/rules/gateway.md` allows ("A page that needs several
  services calls them from the browser").

The alternative — one `audit` schema behind a twelfth service, or Community owning every service's rows — would have
answered "everything that happened today" in one query, at the cost of either a new service or an event per action and
a window in which a committed change has no committed record of itself. A single `/api/v1/admin/audit` answering for
all eleven services is what the schema-per-service rule forbids, and it is the one thing this shape does not give.

**The read view's whole seam lives in the building blocks** — facade, business, data layer, repository — because the
table, the vocabulary and the page are the platform's, and every service's answer is identical. A service declares the
route and nothing else:

```csharp
[Route("api/v1/admin/recipes/audit")]
public sealed class RecipesAuditController(IAdminAuditFacade audit) : AdminAuditControllerBase(audit);
```

## PC-247 Append-only is the database's refusal, not the application's

The restriction is *"append-only at the database level"*, so it is a trigger on the table, created by each service's
migration (`AdminAuditAppendOnly.CreateSqlServer`):

- every `DELETE` is refused;
- every `UPDATE` is refused **except** one that clears `ActorAccountId` to null and changes nothing else — the one
  write an account's deletion needs (PC-251);
- a statement that matches no row does nothing, so erasing an account that never took an admin action is not mistaken
  for a delete.

The trigger compares every other column between the old row and the new one rather than asking which columns a
statement named, so it does not depend on how the statement was written. A guard in application code
(`AdminAuditAppendOnlyInterceptor`) sits above it and names the property a developer tried to change; the database is
what makes the promise, and the interceptor is what makes the message readable.

The services' tests run on SQLite through `EnsureCreated`, which runs no migration and would therefore create no
trigger — so the test host creates the same two refusals in SQLite, and the tests that prove a row cannot be changed
issue raw SQL. **Taking the trigger out fails those three tests**, which is how we know they are proving the database
and not the interceptor.

## PC-248 Every action is declared in one catalogue

`AdminAuditActions` is the whole vocabulary: `<service>.<subject>.<verb>`, with the subject kind, whether a reason is
required, and the roles that may take it. A call site names a constant; an undeclared name throws
`AdminAuditContractException` and nothing is written, as an undeclared analytics event does (PC-74). Adding an action
is a reviewed change to the catalogue in the change that needs it, never a literal at a call site.

The thirteen actions RP.3.1 records are every admin write that exists today:

| Service | Actions |
| --- | --- |
| Recipes | `recipe.created` · `recipe.saved` · `recipe.published` · `recipe.test-kitchen-set` · `recipe.test-kitchen-cleared` · `ingredient-line.parse-confirmed` · `tag.override-set` · `tag.override-cleared` |
| Catalog | `ingredient.created` · `ingredient.saved` · `ingredient.merged` · `ingredient.retired` · `ingredient.reinstated` |

A row holds the action, the service, the subject kind, the record's id, the key a person reads it by, the actor, the
role, the reason, the states on either side, the request's correlation id and the instant. **A reason is required only
where the route already asks for one** — the tag override (PC-151). Catalog's editor routes take no reason today, and
RP.3.1 records who changed an ingredient; it does not change what those routes accept.

The subject's `key` is a slug or an ingredient key, never content: a confirmed parse names the line by id and the
recipe by its slug, and never the line's own words, which are the author's.

## PC-249 The actor comes from the token; a job with no session records as the service

Who acted is read from `ICurrentCaller` — the gateway-signed token and nothing else — so no body, query string, header
or message payload can name an actor (`.claude/rules/tenancy.md`, "Resolution"). `ICurrentCaller` gained
`PlatformRoles` for this, read by the audit log and by nothing that decides access.

- A **user** is recorded in the first of the action's declared roles they hold. A user holding none of them is an
  `AdminAuditContractException`: the route's own `[Authorize]` should have refused the request, so a row saying
  otherwise would be writing a mis-wired route down as fact.
- A caller with **no session at all** — a background job of the service's own — is recorded as
  `service:<name>` with no account, and **never refused**.

That second case is not a loophole, it is the sample recipe seeder (RP.1.17), which calls the editors' own facade from
a background scope with nobody asking. Refusing it would have meant an audit log that stops a change it cannot
attribute, which is the wrong way round: **the log never refuses to record a change that is going to happen**. The
route is what keeps a stranger out.

## PC-250 The row is written by the write it describes

`IAdminAuditLog.Record` adds the row through the request's `DbContext`, so it commits — or rolls back — with the
change, exactly as `IOutbox.Enqueue` does. **It is called from a DataLayer**, immediately before the write and inside
the transaction if there is one.

That is not a style choice. `RecipeDataLayer.InTransactionAsync` clears the change tracker when it opens its
transaction, so that a retried attempt starts from what the database holds — which throws away anything recorded
before the call. Recording from Business looked right and silently wrote nothing; the first run of the Recipes tests
is what found it. So **what** to record is a Business's decision, carried down as an `AdminAuditEntryDraft`, and
**when** is the DataLayer's, beside the write — the same division as an integration event, for the same reason.

The invariant this buys: a change that does not happen records nothing. A stale publish, a stale save, a stale mark, a
slug another recipe holds, a merge into itself — each refuses, and each leaves the log as it was. There is a test per
service that says so.

## PC-251 An account's deletion clears the actor and keeps the action

`AdminAuditEntries` is on every service's account-data list as `AccountErasure.Anonymize` (PC-137's action): the
action stays, as an audit does, and loses whom it names. It is not exported — a moderator's decisions about other
people's recipes are not that moderator's data to take away.

**Catalog therefore joins the account-deletion workflow in this change**, which is the owner's call and the one the
prompt's scope question turned on. Catalog held nothing about anyone until RP.3.1 (PC-62); now it holds the actor, so
it gains an `Identity.AccountDeletionRequested` consumer, publishes `Catalog.AccountDataErased.v1` in the erasure's
own transaction, and is on `AccountDeletionParticipants.All`. Its subscription for Identity is its own, filtered to
that one event, so Catalog's reference data is not delivered to Identity and its erasure answers are not delivered to
Recipes or Search.

The alternative the owner declined was leaving Catalog's five admin writes unrecorded until a later prompt, which
would have left "every admin and moderator action" untrue on the day it shipped.

## PC-252 Only `PlatformAdmin` reads the log

The read view needs `PlatformAdmin`, on every service. No other platform role may read it, on its own service or any
other: a moderator's own actions are not a moderator's to review (`.claude/rules/auth.md`, "Authorization"), and
`Editor`, `TestKitchen` and `Moderator` each get a 403 — there is a test over HTTP that says so.

The actor is an opaque account id. The view does not resolve it to a name: that would be a synchronous hop to Identity
for every page, and a person's name in a service that may not hold one. Reading the log is therefore reading ids, and
the page an administrator sees can only turn them into people with Identity's help.

The recipe's own tag-audit route (RP.1.9) keeps its wider audience — `Editor`, `TestKitchen` and `Moderator` — because
it is about one recipe's tags rather than about what staff have been doing.

## PC-253 RP.1.9's interim tag record is taken over

PC-152 recorded tag overrides in `recipes.RecipeTagAuditEntries` and said in as many words that RP.3.1's log would take
those rows over. It has:

- the migration copies every row into `AdminAuditEntries` — **the same ids**, each already a version-7 GUID made from
  its own instant — under the catalogue's two names, and drops the table;
- `GET /api/v1/admin/recipes/{id}/tags/audit` answers exactly the shape it always answered, now read out of the log:
  `action` is still `set` or `cleared`, which is this route's word for `recipes.tag.override-set` and `…-cleared`. Its
  OpenAPI snapshot is unchanged.
- Recipes' tag facade reads the log through `IAdminAuditFacade`, facade to facade, because the table is the
  platform's and no repository of Recipes' may read it.

The owner chose this over writing to both records or leaving two audit trails in one service.

## PC-254 RP.3.1 adds no MFA

The prompt's restriction says *"Admin routes need MFA"*, which is NF-08's "MFA for admins". **PC-32 already decided
there is no multi-factor authentication for any account or platform role**, and that adding it is a new decision
record of its own (`rp-0-5-identity.md`, `.claude/rules/auth.md`). The owner chose to keep PC-32 and record the
conflict rather than grow this prompt into Identity.

What protects an admin route today is therefore unchanged: an explicitly assigned and audited platform role, the
session's revalidation against Identity every few minutes, and — from this prompt — the fact that every action taken
through one is written down and cannot be unwritten. MFA remains a decision record waiting to be made, and the
restriction is recorded here as not met.

## Known gaps

- **Two actions recorded in the same tick have no order between them.** The row's id is a version-7 GUID made from its
  instant, so rows sort by time and the read view's cursor is stable — no row is skipped or repeated — but two actions
  inside one tick come back in an arbitrary (if fixed) order. No request records two actions today. The outbox solved
  this with a strictly increasing instant per context (`LastOutboxOccurredAt`); the audit log will need the same the
  day one request records two actions, and the tests advance the clock between actions rather than pretend otherwise.
- **A page spanning services is the browser's.** There is no one route that answers for every service, by design
  (PC-246). A reporting path that joins them is RP.12.21's, as PC-81 says of the funnel.
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded: `LimitedOperation` does not exist yet.
- **No event.** Nothing outside the recording service reads the log, so there is nothing to publish; an event would
  need a subscriber, which the emulator requires (PC-18).
- **The taxonomy editors' writes are not audited** because no route changes a term yet; they join with RP.4.5.
- **Identity, Media and Search map the table and record nothing.** Each lists it on its account-data list, and the day
  one of them audits an action it joins the deletion workflow in that change, as Catalog just did.
