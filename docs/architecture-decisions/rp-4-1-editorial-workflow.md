# RP.4.1 — Editorial CMS workflow

*Requirement AD-01. Builds on RP.3.1 (AD-09, the admin audit log). First prompt in the **Editorial** service.*

Editorial is the eighth service: the desk where everything PantryCooks publishes itself is written, reviewed,
scheduled and published. RP.4.1 builds the **workflow** and nothing else — the body of each kind of thing arrives with
its own prompt (RP.4.2's test-kitchen notes, RP.4.4's article blocks, RP.10.18's menus, RP.10.19's hub copy,
RP.10.20's newsletters).

## The decisions

### PC-362 — One row and one workflow for everything the desk publishes

An article, a curated menu, a hub's landing copy and a newsletter issue are written, reviewed, scheduled and published
the same way. They are **one entity**, `editorial.EditorialItems`, with a `Kind` from a published closed list and the
fields every kind has: a title, a slug, a standfirst, its writer, its state, its schedule and the editor's last words
about it.

The alternative was to build the workflow over `Article` now and generalise when menus and hubs arrive. That would
have written part of RP.4.4's prompt early, and left RP.10.18 and RP.10.19 each choosing between a second workflow and
a migration that generalises this one. Two workflows would be two answers to "what may happen to this next", and the
second would be the one somebody's work was judged by.

A kind is set by the route that creates the piece and **never changes**: the body that will hang off it is the kind's
own, so a piece that changed kind would be a body belonging to nothing. `SaveEditorialItemViewModel` has no field for
it, which makes that structural rather than a rule to remember.

Editorial joins the account-deletion workflow in the same change, because who wrote each piece is the first thing it
has ever held about anyone (`.claude/rules/tenancy.md`). A piece keeps its place in the workflow and loses its byline
— `AccountErasure.Anonymize`, as Recipes does for a recipe's author (PC-137) — because a published article is content
the site keeps, and a draft deleted out from under an editor's review would be a URL that stopped working because
somebody closed their account. The editor's last words go with the writer they were written to.

### PC-363 — The workflow is one table, and `available` is the server's answer

`EditorialTransitions.All` is the whole state machine: for each move, the verb a caller asks for, the state it goes
from and to, the platform roles that may take it, whether it is refused without words, and the `AdminAuditActions`
constant it is recorded as. The route's answer, the Business's refusal, the audit row's action and the desk's buttons
all read that one table, so adding a move is a row there rather than a branch in four places. A verb the table does
not hold cannot be taken.

Every read of a piece carries `available` — what **this caller** may do to it next — and `editable`. The server works
both out from the table, the caller's roles *and whose piece it is*, because a writer moves their own piece and nobody
else's. One rule, `MayTake`, answers for the transition and for `available` alike: a desk that offered a move the next
request would refuse would be a button that does nothing, and one that hid a move the caller may take would be a
workflow nobody could get through. No page reasons about states (`.claude/rules/frontend.md`).

`Archived` is terminal. RP.4.1 ships no move out of it: taking something back out of the archive is a new piece's job,
or a prompt's that needs it, and a loop in the state machine would be a published URL that could quietly become a
draft again.

### PC-364 — Scheduled publishing is the Worker's, and the version settles every race

The prompt's restriction. `ScheduledPublishSweep` runs in `PantryCooks.Editorial.Worker`, the shape of Search's
`TrendingSweep`: a pass every minute takes at most a batch of the pieces whose instant has come and publishes each in
one transaction with its own audit row. A desk that scheduled a season's worth for one instant is worked through in
steps; a failed pass is logged and the next one retries, because what to publish is read from the pieces themselves
rather than from a list the sweep kept.

The instant is cleared and the piece leaves `scheduled` **inside the publishing transaction**, so a later pass finds
nothing due. `publish` and the sweep's move are applied by the same code, so a publisher's own publication and a
scheduled one leave a piece in exactly the same condition; `PublishedAt` is set once and archiving does not unsay it.

That is not by itself enough, and the first version of this change got it wrong: a transaction under READ COMMITTED
does not hold a row it has only read, so two hosts — or a sweep and a publisher pressing "Take off the schedule" —
could both read a piece as `scheduled` and both commit, each writing a `published` audit row. **`Version` is a
concurrency token**, so every UPDATE carries `WHERE Version = <what the caller read>` and exactly one writer wins; the
loser's whole batch rolls back with its audit rows and the next pass reads what is actually due. The same token is what
makes two editors acting on one reading impossible rather than merely unlikely: `DbUpdateConcurrencyException` is
answered as `editorial.item.stale.conflict`, and the duplicate-slug catch is narrowed so a lost race is never reported
as a URL problem. A guard test reads the token off the model rather than trusting this paragraph.

Publishing at a scheduled instant is deliberately **not** a verb in the transitions table. A verb there is something a
caller may POST, and a caller who could POST this one would be publishing a piece that was not approved to go out yet.
It is `EditorialTransitions.ScheduledPublish`, recorded under the same action as `publish` — the same thing happened to
the piece — as `service:editorial` with no actor, because nobody was asking.

Scheduling into the past is **refused**, not published at once: that is a mistake about a time zone far more often
than it is a request to go live now, and `publish` is the way to go live now. A schedule further ahead than
`EditorialPolicy.MaxScheduleAhead` (a year) is refused too.

### PC-365 — `Writer` and `Publisher` are platform roles

The requirement asks for four editorial jobs kept apart. `Editor` and `TestKitchen` already existed; `Writer` and
`Publisher` are added to `PlatformRoleNames` and seeded by an Identity migration beside the other four, with fixed ids.

Identity owns platform-role assignment (`.claude/rules/auth.md`), and the gateway already stamps roles onto every user
token, so Editorial reads them and assigns nothing. The alternative — desk roles of Editorial's own, in the
`editorial` schema — would have been a second role system beside the platform roles, with its own assignment route to
build and audit, for the same four names.

**None of the four implies another**, which is the whole point of having four: a writer cannot approve their own piece,
an editor cannot publish one, and a publisher cannot write one. A person who does two jobs holds two roles, which is a
decision somebody made and audited rather than one the code made for them.

And the separation survives one account holding two of them. A move the workflow marks `RequiresAnotherPerson` — the
editor's two answers — is refused to the piece's own writer whatever roles they hold, because "a writer cannot approve
their own piece" would mean nothing if `Writer` + `Editor` on one account could pass its own work. Scheduling and
publishing are not marked: they are a question of when something goes out, not of whether it is good enough, and
nothing reaches them without an editor who was not its writer. `available` and the refusal are one answer, so the desk
never offers a move it would then refuse. The route's `[Authorize]` opens the desk to
any of the four; what each may do to a given piece is the Business's, because it depends on the piece
(`.claude/rules/tenancy.md`, "Authorization").

**Not yet true:** the test kitchen has no transition of its own. It is one of the four because the desk is its desk
too, and because RP.4.2 is what gives it something to do — the Tested badge, its notes and its date, which also retires
the interim route Recipes carries for it (PC-138, `.claude/rules/recipes.md`). Until then a test-kitchen cook opens the
desk and reads it, and that is all.

### PC-366 — An editor chooses the slug, and an omission never destroys one

A slug is unique **per kind** in the database, so two articles cannot share a URL and an article and a hub may,
because their pages are read at different prefixes. An editor types it and a taken one is refused with an error they
can act on, never quietly given a number: a URL is part of the content, so a machine is not the one to decide it
(RP.1.2's rule for the editors' route). The unique index is the second answer, so two editors who chose the same slug
at the same instant read the same refusal whichever way they lost.

An omitted `slug` on a save keeps the current one (PC-116's rule): an omission must not destroy a URL. Only a draft's
fields may change at all, and a draft has never been published, so RP.4.1 needs no redirect; the prompt that gives a
piece a public page (RP.4.4) decides what a rename of a published one leaves behind.

### PC-367 — The desk is a shared workspace, and the audit log keeps only what it must

Every one of the four roles reads every piece, drafts and editor's notes included. That is what a desk is: an editor
reviews every writer's work, and a query filter on the caller's own account would hide the thing they are there to
read (the reason published content is not `IAccountOwned` either, PC-88). `.claude/rules/tenancy.md`'s 404 is about
disclosing a draft to somebody who should not know it exists; the desk's own staff are the people who should.

What is **not** shared is the audit log: only `PlatformAdmin` reads it, on Editorial's slice as on every other
service's, because an editor's own decisions are not an editor's to review.

A reason is recorded **only for a move that requires one**. The log is append-only and an account's erasure clears the
actor but never the words, so a sentence that reached it on an approval would outlive the person it was written about.
The editor's note on the piece itself does go with its writer, because there is nobody left to read it; the audit row's
copy stays, as the record of what the desk did.

## What was built

- `src/Services/Editorial/` — `Api`, `Domain`, `Contracts`, `Worker`, `Tests`; schema `editorial`; the initial
  migration with the admin audit log's append-only trigger; registered in the MigrationService and the solution.
- The AppHost declares `editorial-api` and `editorial-worker` with `AddPantryService`/`AddPantryWorker`, the
  `editorial-events` topic with Identity as its first subscriber, and Editorial's subscription on `identity-events`.
  No queue: Editorial accepts no commands.
- The gateway routes `/api/v1/admin/cms/**` and `/api/v1/admin/editorial/**` to it, both on the account limit.
- `AdminAuditActions` gains nine editorial actions and the `item` subject; `PlatformRoleNames` and Identity's seeded
  `PlatformRoles` gain `Writer` and `Publisher`.
- `/app/admin/cms` — the desk as a library, with a piece and every move through the workflow in a drawer.

## Verification

- `dotnet run --project src/Services/Editorial/PantryCooks.Editorial.Tests` — 71 tests: one per transition and per
  refusal, the schedule and the sweep, the audit rows, the erasure, the HTTP contract, and the five guard classes with
  `events-v1.json` and `openapi-v1.json`.
- `dotnet run --project tests/PantryCooks.Platform.Tests` — the AppHost's resources, subscriptions and filters, and
  the gateway's route table.
- `dotnet run --project src/Services/Identity/PantryCooks.Identity.Tests` — the deletion choreography with Editorial
  on `AccountDeletionParticipants.All`.
- `tests/PantryCooks.EndToEnd/EditorialJourneyTests.cs` — a piece written, reviewed, approved and scheduled by three
  different people, and published by the real Worker.
- `npm test`, `npm run build` and `npm run format:check` in `src/web/`.

## What differs from the prompt

- **The desk is one page, not two.** The plan said a library plus a piece's own page at reading width. A piece carries
  three fields until RP.4.4 gives an article its blocks, and `.claude/rules/frontend.md` puts an edit that is not part
  of a page's own form in a drawer — so the piece, its fields and every move live in the desk's drawer, and the page
  that a body needs arrives with the body.
- **No `Editorial.ArticlePublished`.** It has no subscriber until RP.4.4, and a topic's events are declared with the
  consumer that reads them (PC-18). A publication is Editorial's own business today.
- **The `TestKitchen` role has no transition**, as PC-365 says above.
- The EndToEnd journey was written and compiles; it was not executed in this change, because Docker was not available
  on this machine, so the Service Bus emulator and SQL Server containers could not start.

## Left open

- **The desk's cursor has never run on SQL Server.** `EditorialItemRepository.PageAsync` breaks a tie on
  `item.Id.CompareTo(cursor.Id)`, which is the pattern Community's `BlockRepository` and Search's
  `SearchProjectionRepository` already ship. Page two is covered by a test, but on SQLite, so what is proved is that
  the expression translates somewhere. Whether SQL Server's `uniqueidentifier` ordering agrees with the `ORDER BY`'s
  tie-break is a question about all three, not this one, and it wants one run against the real database.
- **`Apply` is in the DataLayer**, which decides what a transition does to the row — the instant, `PublishedAt`, the
  note cleared on a resend. It is kept there because the sweep has no Business decision to make and because one copy
  is what makes a publisher's `publish` and the sweep's identical (PC-364); a reviewer could fairly call it a product
  rule in the wrong layer.
