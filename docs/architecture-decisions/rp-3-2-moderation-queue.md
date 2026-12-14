# RP.3.2 Moderation Queue Decisions

Decisions taken while creating the Community service and building the moderation queue (RP.3.2, AD-02). They continue
[`rp-3-1-admin-audit-log.md`](rp-3-1-admin-audit-log.md)'s numbering and close three things earlier prompts left for
this one: Search's removal of a recipe that has left the public
([`rp-1-13-search.md`](rp-1-13-search.md), PC-178), the same for a category hub
([`rp-1-18-hubs.md`](rp-1-18-hubs.md)), and the recipe box's "no longer available"
([`rp-1-19-recipe-box.md`](rp-1-19-recipe-box.md), PC-218), which needed only a way to hide a recipe. Where the owner
chose, the record says so.

Date: 2026-12-14.

| ID | Decision | Status |
| --- | --- | --- |
| PC-255 | The queue's way in is wired now and has no producer until the submission form | Decided by the owner |
| PC-256 | One item is one version of one thing, judged once per time it is queued | Decided |
| PC-257 | `ModerationDecided` carries the decision and not the reason | Decided |
| PC-258 | A refusal and a request for changes say why; an approval need not | Decided by the owner |
| PC-259 | The queue holds no part of the thing it judges, and calls no service to read it | Decided by the owner |
| PC-260 | Community joins the account-deletion workflow in the change that creates it | Decided |
| PC-261 | Recipes acts on the decision, and only Recipes changes a recipe's state | Decided |
| PC-262 | A recipe that leaves the public says so, and Search drops its document | Decided by the owner |
| PC-263 | A decision names the version it was made about; a recipe that has moved on is left alone | Decided |
| PC-264 | The queue claims nothing, so `in-review` stays unreached | Decided |
| PC-265 | Recipes records its own transition as the service; the correlation id joins it to the moderator's row | Decided (review) |
| PC-266 | A write refused inside a transition it did not open takes its own audit row back | Decided (review) |
| PC-267 | A refusal takes down what is public and leaves a draft and a retired recipe alone | Decided (review) |
| PC-268 | A recipe leaving the public with no revision to say so on throws | Decided (review) |
| PC-269 | The erasure goes through Business, with no rule of its own yet | Decided (review) |

## PC-255 The queue's way in is wired now and has no producer until the submission form

RP.3.2 comes before the guided submission form (CM-01, RP.3.5), so **nothing can put an item in the queue**: no route
of Recipes' moves a recipe to `submitted`, and reviews, made-it photographs and reports arrive with RP.3.7, RP.3.8 and
RP.3.10. The owner chose between wiring the intake unfed, taking part of RP.3.5's scope to feed it, and leaving
intake out altogether, and chose the first.

So this prompt declares `Recipes.RecipeSubmitted.v1` in Recipes' Contracts, Community's consumer for it, and the
`recipes-events/community` subscription filtered to it. In a live run the queue is empty, and the subscription is a
path with nothing travelling on it. Its consumer is driven in tests the way every consumer is — by delivering the
message through the real consumer host, with its inbox and its transaction — so the path is proved before its first
producer exists.

The alternative, a thin "submit" route added here, would have made the loop runnable today at the cost of splitting
RP.3.5's form across two prompts, and would still have needed a route that creates an account's draft, which does not
exist either.

## PC-256 One item is one version of one thing, judged once per time it is queued

`(SubjectService, SubjectId, SubjectVersion)` is unique, so the **database** is what makes intake idempotent, not only
the inbox: two deliveries of one submission, or two producers racing, leave one row. A decision is refused unless the
item is `pending` and the version the moderator read is still the item's.

Changes asked for and then sent back put the item back in the queue — the decision in force is cleared, `QueuedAt`
moves, and the row's place in the oldest-first order moves with it. Every decision ever taken stays, in a second
table (`ModerationDecisions`) rather than on the item, because the resubmission must not overwrite what was asked
for: the moderator who looks again reads it beside what happens next. A version already approved or refused is
final; a producer saying so again changes nothing.

## PC-257 `ModerationDecided` carries the decision, and neither the reason nor the author

The event says what was decided about which thing, at which version, and when. It does **not** carry the moderator's
words. A consumer needs to know what was decided, not why (`.claude/rules/messaging.md`, "Envelope": ids and the
facts consumers need), and carrying them would put the same sentence in two schemas and let a consumer's copy go
stale against the record. Hidden content "stays visible to its author with the reason"
(`.claude/rules/community.md`) — and the reason it is shown is Community's row, read from Community.

It does not carry the **author's account** either. It did at first, with a comment claiming the envelope needed it;
both reviewers found that wrong — the envelope's `AccountId` is set from `IAccountMessage`, which this event does not
implement, and the service that owns the thing already holds its author. An id nothing reads does not travel, so the
field is gone and the snapshot was written again before anything depended on it.

A test asserts the absence of the words: the message body contains no `reason` at all.

## PC-258 A refusal and a request for changes say why; an approval need not

The restriction says *"approve, reject and request-changes actions and reasons"*. The owner chose which of the three
the reason is demanded of: a refusal and a request for changes, because the author is shown them and a refusal
nobody can answer is no use; an approval takes an optional note. The rule is in one place
(`ModerationRules.RequiresReason`) and in the audit catalogue's `RequiresReason` for the same three actions, so the
route and the log cannot drift apart: a reason the log would refuse is refused by the route first.

## PC-259 The queue holds no part of the thing it judges, and calls no service to read it

An item carries the kind, the service and id of the subject, the version, the title as its author wrote it, the
author's account, the instants, the state and the decision. Nothing else of the thing. The owner chose this over one
synchronous hop to Recipes for a draft's lines and steps: it keeps Community out of another service's content, gives
it no gateway and no typed client, and leaves it nothing to degrade when Recipes is slow.

The page says so in words — "Its words, pictures and method are the recipes service's" — and links to the subject.
Reading a submitted recipe in place is RP.3.5's own page. **This is the prompt's largest known gap**: a moderator
cannot yet read what they are judging from the queue.

## PC-260 Community joins the account-deletion workflow in the change that creates it

The queue is the first thing Community has ever held about anyone: who submitted each item and who decided about it.
So Community consumes `Identity.AccountDeletionRequested.v1`, publishes `Community.AccountDataErased.v1`, and its name
is on `AccountDeletionParticipants.All` — all three in this change, as `.claude/rules/tenancy.md` requires and as
Catalog did in RP.3.1 (PC-251).

Both rows are `AccountErasure.Anonymize`: the account is cleared and the row stays. A moderation decision is the
platform's record of what it did, and an audit of it outlives the people in it. Neither table is `IAccountOwned` — a
moderator reads every account's items, which a query filter on the caller's own account would hide, the same reason
published content is not (PC-88) — so the route's `Moderator` policy is what decides who may read the queue.

Deletions already in flight when this subscription is created never receive Community's answer, so Identity never
completes them: a deployment re-requests any pending deletion after the rollout. Nothing is in flight locally,
because nothing has been deleted.

## PC-261 Recipes acts on the decision, and only Recipes changes a recipe's state

`.claude/rules/community.md` says only the owning service changes its own item's visibility, so Community publishes
and Recipes decides what the decision means for a recipe:

| Decision | From | To | Published |
| --- | --- | --- | --- |
| approved | `submitted`, `in-review` | `published` | `RecipeVersionPublished` |
| rejected | `submitted`, `in-review`, `published` | `hidden` | `RecipeHidden`, if it was public |
| changes-requested | `submitted`, `in-review` | `draft` | nothing |

Anything else writes nothing: a recipe already in the state the decision asks for, a draft, a retired recipe, a
private copy (`imported`, `ai-adapted`, which are never public whatever a message says, PC-136), a decision about
another service's item, or a recipe that is not there. The transition is recorded in Recipes' own admin audit log
under three new actions, as the service (`service:recipes`), because the decision reached it as a message and the
decision itself is recorded in Community.

Recipes' editors' publish route is unchanged and still refuses anything but an editorial draft (PC-134): a community
recipe becomes public here and nowhere else.

## PC-262 A recipe that leaves the public says so, and Search drops its document

RP.1.13 recorded that a hidden recipe would still be findable until this prompt gave Search a removal path; RP.1.18
recorded the same for a hub. The owner chose to close both here rather than defer them.

`Recipes.RecipeHidden.v1` carries the recipe, the slug, the state and a **revision from the same sequence as its
publications**, which is what makes the pair safe in any delivery order. Search deletes the recipe's copy and its
place in the trending row, and writes a tombstone (`search.RemovedRecipes`) at that revision; `IndexRecipes` then
deletes the document, because the Worker writes the index from Search's copy and the copy no longer holds the recipe.
A publication still in flight when the recipe was hidden is older than the tombstone and is ignored; a later
publication — moderation letting a recipe back — is newer, and takes the tombstone with it.

Without the tombstone, a `RecipeVersionPublished` delivered after the hiding would find no row, write one, and put a
hidden recipe back in the index. That is the staleness the revision exists to prevent.

The recipe box needed nothing: PC-218 already shows a saved recipe its owner can no longer read as "no longer
available", and what it was waiting for was a way to hide one.

## PC-263 A decision names the version it was made about

Community records the item's version with the decision, and the event carries the subject's version. Recipes applies
a decision only while the recipe is still at that version. A recipe edited after it was read is not published on the
strength of a reading of what it used to say; its author submits it again, which queues a new item (PC-256).

## PC-264 The queue claims nothing, so `in-review` stays unreached

`RecipeStatuses.InReview` is described as "a moderator has it". Claiming an item would mean a second event, so that
Recipes could show an author "in review", and a lock no prompt has asked for. RP.3.2 leaves it out: an item is
`pending` until it is decided, and two moderators reaching for one are settled by the decision itself —
the second is refused with `community.moderation-item.decided.conflict` and writes nothing. Recipes still accepts
`in-review` as a state a decision may be applied from, so the prompt that introduces claiming changes nothing here.

## PC-265 Recipes records its own transition as the service, joined by the correlation id

`auth.md` says every moderator action names the account and the role, and Community's row does. Recipes' row does
not: its transition is the **consequence** of a decision that reached it as a message, so the recorder writes
`service:recipes` with no account, which is what PC-249 decided for a caller with no session. The alternative — an
overload taking an account from the message — is the one thing `IAdminAuditLog` refuses, and rightly: who acted is
read from the token and nowhere else.

The two slices are joined by the **correlation id**, which already crosses: the moderator's request begins it,
Community's audit row carries it, the outbox stamps it on `ModerationDecided`, the consumer host begins its scope
with it, and Recipes' row carries the same value. A `PlatformAdmin` reading the two services' audit routes side by
side matches a transition to the moderator who caused it. A test in Recipes delivers a decision under a chosen
correlation id and asserts the row carries it.

What this does not give is one query across both — the same limit PC-246 recorded, and RP.12.21's to lift.

## PC-266 A write refused inside a transaction it did not open takes its own audit row back

A DataLayer records the action immediately before the write, and a refused write records nothing because the
transaction rolls back and the change tracker is cleared. **Neither is true of a handler**: the consumer host has
already opened the transaction and writes the inbox row in the same save, so a DataLayer running inside it may
neither roll back nor clear.

So `IAdminAuditLog` gained `Forget()`: it takes back the rows recorded through it that have not been saved, and the
DataLayer calls it on the one path where it cannot roll back. It is never a way to unrecord something that happened
— a committed row can never be changed or deleted at all (PC-247) — and a DataLayer that opens its own transaction
never needs it.

The window is a race: the recipe's version moving between Business's read and the repository's write. No test
reaches it through a handler, so `Forget` is driven directly in `AdminAuditRecordingTests`, both tests shown to fail
with the implementation emptied.

## PC-267 A refusal takes down what is public and leaves a draft and a retired recipe alone

A refusal was first written to hide a recipe in any state but `hidden` and `retired`, which would have let a decision
about a submission hide a draft nobody had submitted. It now applies only from `submitted`, `in-review` or
`published`, mirroring the approval's own gate.

## PC-268 A recipe leaving the public with no revision to say so on throws

`StageHidingAsync` answered silently when the recipe had no revision to advance, which would have committed the
hiding and told nobody: every consumer would have gone on showing a recipe that is 404 on its own page. Only a
publishable source reaches it and only a public recipe is staged, so there is no honest way to answer nothing. It
throws, so the delivery is retried and then dead-lettered where it can be seen.

## PC-269 The erasure goes through Business, with no rule of its own yet

`CommunityErasureFacade` first called the DataLayer, as Catalog's does. The seam is facade to business to data
layer, and a rule that one day decides what an erasure keeps needs somewhere to live, so the pass-through is on
`IModerationBusiness`. Catalog's is left as it is: changing it belongs to a change about Catalog.

## Known gaps

- **A concurrent publication and hiding of one recipe can leave it in Search's copy.** `UpsertRecipeAsync` reads the
  tombstone without a lock, so two of the eight concurrent handlers can interleave: the publication reads "no
  tombstone", the hiding writes one and deletes nothing, and both commit. Sequential delivery — the ordinary case,
  and every test — is correct, and the window needs a publication still in flight at the instant of a hiding. The
  fixes are per-recipe session ordering on `recipes-events/search`, which `.claude/rules/messaging.md` already
  contemplates for exactly this ("session id = aggregate id ... where a consumer needs per-aggregate ordering"), or
  folding the tombstone into the copy row so both paths contend on one key. Both change RP.1.13's delivery, so this
  is left for the owner.
- **A search result lags its own page.** Search answers from the engine, which the Worker writes, so a refused recipe
  can be a result that leads to a 404 until the delete lands. Hubs and the home feed read the copy and drop it at
  once. The same lag a publication has always had, now visible in the other direction.
- **A returned submission queues a second item.** Recipes' return moves the recipe's version, so RP.3.5's
  resubmission will arrive at a new version and make a new item (PC-256) rather than reopening the old one, which
  stays as `changes-requested`. The reopening branch is written and is reached only by a resubmission of the same
  version. RP.3.5 decides which it wants.
- **The author's own view** of a refused or returned submission is RP.3.5's, and **reading the thing being judged**
  from the queue is too (PC-259).
- `RemovedRecipes` is never pruned: one small row per recipe that has ever left the public.

## What is in the service

```text
Community (community schema)
  ModerationItems       kind · subject(service, id, version) · title · author · submitted/queued ·
                        state · decision · reason · decided(by, at) · version     UX over (service, subject, version)
  ModerationDecisions   every decision ever taken on an item, oldest first
  + AdminAuditEntries, OutboxMessages, InboxMessages, IdempotencyRecords, AnalyticsEvents

  GET  /api/v1/admin/moderation/items                 Moderator      state · kind · cursor · limit
  GET  /api/v1/admin/moderation/items/{id}            Moderator
  POST /api/v1/admin/moderation/items/{id}/decisions  Moderator      version · decision · reason?
  GET  /api/v1/admin/community/audit                  PlatformAdmin

  consumes  Recipes.RecipeSubmitted.v1 · Identity.AccountDeletionRequested.v1
  publishes Community.ModerationDecided.v1 · Community.AccountDataErased.v1

Recipes   consumes Community.ModerationDecided.v1; publishes Recipes.RecipeHidden.v1
Search    consumes Recipes.RecipeHidden.v1; search.RemovedRecipes keeps it out
Web       /app/admin/moderation — a library, with each decision in a drawer
```
