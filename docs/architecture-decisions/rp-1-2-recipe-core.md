# RP.1.2 Recipe Core Decisions

Decisions taken while creating the Recipes service and the recipe aggregate root (RP.1.2, RC-01). They continue the
numbering of [`rp-1-1-photo-pipeline.md`](rp-1-1-photo-pipeline.md). Where the owner chose, the record says so. The
owner approved the entity, its indexes and the read contract before implementation, and chose on the three questions
the design could not settle: how a recipe's pictures reach the page, where a renamed recipe's redirect happens, and
how a recipe comes to exist before there is a submission flow.

Date: 2026-12-03.

| ID | Decision | Status |
| --- | --- | --- |
| PC-97 | Recipes is a service with no Worker and no topic: it publishes nothing yet | Decided |
| PC-98 | Every slug a recipe has ever had is a row, and uniqueness is over all of them | Decided |
| PC-99 | A retired slug answers the recipe with `redirectedFromSlug`; the 301 is the page's | Decided by the owner |
| PC-100 | A recipe's pictures come from a projection of `Media.MediaReady`, which this prompt publishes | Decided by the owner |
| PC-101 | The picture projection is account data, so Recipes joins PC-53 now | Decided by the owner |
| PC-102 | Editor-only admin routes are how a recipe exists until CM-01 | Decided by the owner |
| PC-103 | The whole state vocabulary from the first migration; only `draft → published` is implemented | Decided |
| PC-104 | `VideoAssetId` has a column; the read contract has no video field | Decided (revised in the review) |
| PC-105 | `MediaReady` commits with the renditions, in a transaction begun only when there is none | Decided |
| PC-106 | Only a draft is published, and a second publish writes nothing | Decided (from the review) |
| PC-107 | A slug the unique key refuses is an answer, not a fault | Decided (from the review) |
| PC-108 | A published recipe is edited in place until versioning exists | Decided by the owner |

## PC-97 Recipes is a service with no Worker and no topic: it publishes nothing yet

The Recipes service (schema `recipes`) is created with the add-service skill: `PantryCooks.Recipes.Api`, `.Domain`,
`.Contracts` and `.Tests`. No `.Worker`: `.claude/rules/services.md` gives one only to AI, Media, Search and
Notifications, and nothing in RP.1.2 is long-running — the slow half of a recipe's photographs is Media's worker's
already.

It publishes **no event**, and so declares **no `recipes-events` topic**. `RecipeSubmitted`,
`RecipeVersionPublished` and `RecipeHidden` are all in the catalog, but each needs a consumer that does not exist
yet: moderation is Community's (CM-07) and the index is Search's (SR-01). The emulator refuses a topic with no
subscription (PC-18), and an event nobody reads is dead code — the same reasoning that left Identity and Catalog
without topics until something subscribed. `EventContractTests.The_service_publishes_nothing_yet_and_has_no_topic`
holds the pair together, so an event cannot be added without its subscription.

It uses nothing beyond what every service is given: the shared database, the Service Bus, the gateway's public key,
its own credential and the idempotency key. A recipe's pictures are Media's bytes, named by id.

## PC-98 Every slug a recipe has ever had is a row, and uniqueness is over all of them

`RecipeSlugs` has the slug itself as its primary key and holds the current one beside every retired one, with a
filtered unique index (`WHERE IsCurrent = 1`) making exactly one current per recipe the database's rule rather than
the writing code's.

The alternative — a live slug on the recipe and a separate redirect table — makes "is this slug free?" two queries
over two tables and leaves the invariant to whoever remembers it. One table makes it one seek, and makes the real
rule explicit: **a slug is never reused**, because the old link still has to lead to the recipe that earned it. Not
reused by anyone *else*, that is. The one case a slug comes back is the recipe taking back its own former slug,
which is a rename like any other and reinstates the row rather than inserting a second one.

`Recipe.Slug` is denormalised from the current row, so a read and a listing need no join. The two are kept in step
in one place, `RecipeRepository.RenameAsync`, inside the write's transaction.

There is no numeric suffix to dodge a collision. A URL is part of the content, so a taken slug is refused with
`recipes.recipe.slug_taken.conflict` and the editor chooses — a machine is not the one to decide what a recipe is
called.

## PC-99 A retired slug answers the recipe with `redirectedFromSlug`; the 301 is the page's

`GET /api/v1/recipes/{slug}` answers **200** for a retired slug, with `slug` set to the canonical one and
`redirectedFromSlug` to the one that was asked for. The SSR page turns that into the 301 that
`.claude/rules/seo-ssr.md` requires (RP.1.10).

This follows Catalog's precedent: a merged ingredient's key answers with `redirectedFromKey` (RP.0.9). A 301 from
the API itself was the alternative the owner was offered; it would be simpler for the SSR host and awkward for a
typed client and for the reviewed OpenAPI document, which would then describe a redirect as part of the contract.

A slug that is not a slug at all is answered as a recipe that is not there, not as a bad request: a visitor
following a mangled link is not asking a malformed question, and the two answers must not tell a mangled URL from a
missing recipe.

The redirect is held to the same publication condition as the slug read — `FindPublishedByIdAsync`, not an editor's
read — so a retired slug can never reach a recipe the canonical slug could not. `PublicReadTests` proves it on a
renamed draft.

## PC-100 A recipe's pictures come from a projection of `Media.MediaReady`, which this prompt publishes

A recipe names a Media asset by its id. There is **no URL column and no byte of an image** anywhere in the `recipes`
schema, so a recipe's photographs can only have come through the photo pipeline — "images go through the photo
pipeline only" is a property of the schema rather than a rule someone has to remember.

The facts needed to *draw* those pictures come from Media by event. Media now publishes `Media.MediaReady.v1` from
the worker's own transaction, carrying the intrinsic size, the uploader's words, the credit and every rendition with
its width and format; Recipes subscribes on `media-events` and keeps `RecipePictures` and `RecipePictureRenditions`
in its own schema. This answers PC-93, which reserved the event for this prompt.

The owner chose this over returning bare asset ids and letting the page fetch each one from Media, for two reasons
the alternative could not meet:

- **The recipe page's largest element is its photograph.** With a projection the `<picture>`, its `srcset` and the
  dimensions that reserve its space are all in the recipe's own answer — one call, and the markup does not depend on
  Media answering while the page renders. `.claude/rules/seo-ssr.md` makes the recipe the page's one required read;
  a hero image fetched from a second service during the render would quietly make Media a second one.
- **Attaching a picture can be checked.** A recipe may only name an asset Media has said is ready *and* uploaded as
  a `recipe-photo`. Without the projection there is nothing to check against — Media has no `/internal/v1/` API —
  and an editor could name any GUID.

`Media.MediaRejected` is still **not** published. Nothing subscribes to it: a projection row is only ever created
for a picture that became ready, so a "rejected" row would say nothing, and the uploader's own page learns of a
refusal by reading the asset. It arrives with the consumer that needs it, as PC-93 says.

The projection applies an event only when it is newer than what it holds, by the event's `OccurredAt`
(`ProjectionGuard`): the inbox catches duplicates, not stale deliveries. A picture for a purpose Recipes does not
know, and one that arrives with no rendition at all, are both ignored rather than retried — a consumer ignores what
it does not know (`.claude/rules/messaging.md`, "Versioning"), and a ready picture with no rendition is a producer
defect, not a message to redeliver.

`MediaPurposes` moved from Media's Domain into its Contracts in the same change, because the event carries a purpose
and a consumer decides from it: the values are published vocabulary, not Media's private codes. So did the rendition
route, as `MediaRoutes.RenditionUrl`, so that Media's own responses and Recipes' projected URLs are built from one
copy of the path.

## PC-101 The picture projection is account data, so Recipes joins PC-53 now

`RecipePictures` holds what Media serves anonymously once an asset is ready: the size, the uploader's own
description of the photograph, and the credit they asked for. This record first called that "no account data" and
deferred the question to RP.1.7. That was wrong, and `@api-contract-checker` is why it changed: the description and
the credit are **served on a live public recipe page**, so a photographer who deleted their account could still be
named beside a published recipe. `.claude/rules/tenancy.md` is unambiguous — a service that stores account data
joins the deletion workflow in the same change that gives it that data — and the owner chose to close it here
rather than carry it a prompt.

So Recipes is a participant:

- `RecipePicture.OwnerAccountId`, from the event's own account id, required and indexed. Deliberately **not**
  `IAccountOwned`, for the reason Media's assets are not (PC-88): a global query filter on the caller's account
  would hide every photograph from every anonymous recipe page. The key is there to be erased by, never to decide
  who may see a picture.
- `RecipeAccountErasures`, a tombstone, for the reason Media has one (PC-95). Identity's deletion reaches Recipes
  and Media independently and Media publishes a picture from its worker, so a `MediaReady` of the deleted account
  can arrive *after* Recipes has swept. The tombstone is committed first and refuses every later projection; the
  erasure then sweeps until nothing is left, so a picture that passed its check a moment before the sweep began is
  gone before Recipes answers.
- `AccountDeletionRequestedConsumer`, `Recipes.AccountDataErased.v1`, `recipes-events` with Identity as its first
  subscriber, and `recipes` on `AccountDeletionParticipants.All` — which is what makes Identity *wait* for Recipes
  rather than complete a deletion while Recipes still holds the data. Reacting to Media's own answer instead would
  have closed the privacy hole and left that race.
- Erasing takes the pictures **off the recipes that showed them**, hero and gallery alike, and touches those
  recipes so a cache or a sitemap can see that what they show has changed. The version moves too, so an editor
  holding the old one is told to read again and sees the picture has gone rather than saving it back.

A recipe itself is **not** erased. Published content stays published, and a photographer's deletion is not its
retraction; what a deletion does to a recipe's *byline* is RP.1.7's question, with the author.

Identity's own choreography tests are now written over `AccountDeletionParticipants.All` rather than over Media
alone, so the next service to join needs its handler and its name on the list, not a test rewrite.

## PC-102 Editor-only admin routes are how a recipe exists until CM-01

`/api/v1/admin/recipes`, behind `[Authorize(Roles = Editor)]`: list, read, create, save and publish. It mirrors
Catalog's AD-03 admin API, and it is what the rename behaviour the prompt asks for is driven through.

There is no public write path. Community submissions are CM-01's, the test kitchen's and the CMS's workflows are
Editorial's, and a recipe is created as a **draft** whoever creates it — nothing is public until someone publishes
it. The owner declined a starter recipe set: recipes are titles and pictures only until RP.1.3–RP.1.5 add
ingredients, steps and times, so there is nothing yet worth seeding.

Every write names the version it was read at, and a save from an older one is refused with
`recipes.recipe.stale.conflict` and `retry: reread`. `PublishedAt` is set once: a rename, an edit or a second
publish does not move the date a page shows and a sitemap will order by.

## PC-103 The whole state vocabulary from the first migration; only `draft → published` is implemented

`RecipeStatuses` names all six states from `.claude/rules/recipes.md` — `draft`, `submitted`, `in-review`,
`published`, `hidden`, `retired` — so the column's values are the published vocabulary from the first migration and
no later prompt needs a data migration to add one. RP.1.2 implements only the transition it owns.

The others each belong to a prompt that owns their gate: `submitted` to the submission flow, `in-review`, `published`
and `hidden` to Community's `ModerationDecided`, `retired` to an editor's command. Nothing here can move a recipe
into a state no code can take it out of.

The public read returns `RecipeStatuses.PubliclyVisible` only — one state, deliberately — so a draft, a hidden and a
retired recipe all answer exactly as a recipe that does not exist. The public ServiceModel carries no `status` at
all: there is nothing for a visitor to interpret when only one state is ever answered.

## PC-104 `VideoAssetId` has a column; the read contract has no video field

The prompt asks for an optional video reference. Media cannot hold a video until ED-03 (RP.10.17), so there is no id
a recipe could name today.

The column is in the first migration, so that prompt adds behaviour rather than a schema change. The **read
contract has no `video` field**, which is a change from what this record first said: it shipped one, typed as
`RecipePictureServiceModel`, on the reasoning that adding a field later is a change every client must notice.
`@api-contract-checker` pointed out that this has it backwards — `.claude/rules/api-contract.md` says adding an
optional field is compatible, while *changing a field's type* is not, and a video typed as a picture freezes a
shape nobody has designed into a contract the mobile apps cannot be updated in step with. So the field waits for
the prompt that knows what a video is.

## PC-105 `MediaReady` commits with the renditions, in a transaction begun only when there is none

`.claude/rules/messaging.md` requires the outbox row to be written in the same transaction as the state change.
Media's rendering already saves twice — the renditions, then whatever follows — so `StoreRenditionsAsync` now opens a
transaction around `CompleteRenderAsync` and the outbox write, and commits them together.

It opens one **only when `context.Database.CurrentTransaction` is null**, which is not cleverness but necessity: in
production this code always runs inside the consumer host's own transaction (`MessageProcessor.HandleOnceAsync`), and
EF refuses a second transaction on the same connection. The check is what lets the same method be correct when a
test calls the facade directly.

Enqueuing the event before `CompleteRenderAsync` would have been shorter and wrong: that method can return false
without saving — the asset went while the render ran — and the outbox row would then be left tracked, to be
committed by the *next* `SaveChanges` on the same context, which in the worker is the inbox row. A consumer would be
told a picture was ready that no longer exists. `MediaReadyEventTests` proves nothing is published for a rejected
picture or for an erased account's.

## PC-106 Only a draft is published, and a second publish writes nothing

`RecipeAdminBusiness.PublishAsync` allows `Draft → Published` and nothing else. A recipe that is already published
is answered as it stands, without a write — so its version and its `updatedAt`, which a page shows, do not move, and
a client that lost the first answer and retries gets the published recipe rather than a stale conflict. The
already-published answer comes *before* the version check, deliberately: the version guards a change, and that
change has already happened.

Every other state is refused with `recipes.recipe.not_publishable.conflict`. None of them is reachable yet —
nothing sets `hidden`, `retired`, `submitted` or `in-review` — and that is exactly why the gate is written now:
both reviewers pointed out that without it, the prompt which first makes `hidden` reachable (Community's CM-07)
would silently hand this route a way to republish moderated content. A test forces each state onto a row and proves
the refusal.

## PC-107 A slug the unique key refuses is an answer, not a fault

Every slug is checked before it is written, and the check cannot settle a tie: two editors choosing one slug at the
same instant both read it as free under READ COMMITTED, and `UX_RecipeSlugs` decides between them. The loser's
request was a 500 — a correct refusal reported as a fault — under a comment claiming otherwise, which
`@architecture-reviewer` caught.

`RecipeDataLayer.WithoutSlugCollisionAsync` now catches the unique-key violation, re-reads the slug to be sure that
is what happened, and answers `recipes.recipe.slug_taken.conflict` — the same answer the sequential case gets, which
is what it is. Any other constraint the write could break still throws. Proved by disabling the pre-check entirely
and watching every slug test still pass.

## PC-108 A published recipe is edited in place until versioning exists

`PUT /api/v1/admin/recipes/{id}` rewrites a published recipe's title, summary and pictures, and the public page
shows the change at once. `.claude/rules/recipes.md` and CLAUDE.md both say a published version is immutable and an
edit is a new version reviewed before it replaces the published one — and that is RC-11, whose machinery is
RP.10.13, a **v1** prompt. `@architecture-reviewer` raised the conflict; the owner chose to accept in-place editing
until the versioning prompt lands.

The alternative was refusing content edits to a published recipe, which would leave the whole of MVP with no way to
correct a typo on a published page: there is no review queue to send the edit to, because the queue is Community's
and the versions are RP.10.13's. A rename is not affected either way — a slug is expected to change and keep a
redirect (PC-98), so it was never the part of this the rule is about.

What RP.10.13 owes, recorded here so that prompt inherits it rather than rediscovering it: an edit to a published
recipe becomes a new version, the published page keeps serving the old one until the new is approved, and this route
stops writing to a live row. Until then the public page is as stable as its last editor left it, which is the
deviation and is listed in "Known gaps" as well.

## Review

`@architecture-reviewer` and `@api-contract-checker` ran after implementation, as the prompt asks. Thirteen findings
between them; two are owner questions, eleven were acted on.

**Fixed, each with a test:**

- Published recipes could be published again from any state, and a republish moved `updatedAt` while the route's own
  documentation said it changed nothing — PC-106.
- The slug race answered 500 — PC-107.
- `picture_not_ready` was advised as `later` for an asset that will never exist. Split in two: a picture Recipes has
  not been told about keeps that code and that advice, because Recipes genuinely cannot tell "still rendering" from
  "never there"; one that is ready and was uploaded for something else is now
  `recipes.recipe.picture_not_a_recipe_photo.unprocessable`, 422, retry `none`. The old message promised success and
  no longer does.
- The stale-version check ran *after* content validation, so a stale editor could be told to wait for a picture when
  the useful advice was to read again. The version is checked first.
- `CreateRecipeViewModel` and `SaveRecipeViewModel` had positional non-optional parameters, so the OpenAPI document
  declared every field required while the server accepted them missing. They now carry defaults, and the document
  says what the server does: nothing required on create, `version` alone on save.
- `video` left the read contract — PC-104.
- The repository decided the publish transition, `PublishedAt` and the rename policy, and returned a ServiceModel
  from the editors' list. The decisions moved to Business, the list returns `RecipeSummaryRecord`, and Business maps
  it.
- `PublishRecipeViewModel` was declared in the controller file; it is with the other view models in
  `Managers/Recipes`.
- `SaveRecipeViewModel`'s documentation said "empty clears" the gallery while null cleared it too. It now states the
  rule outright — a `PUT` replaces, so an omitted field is a field set to nothing, and the slug is the one
  deliberate exception — with a test for it.
- **Beyond this service:** the event snapshot recorded only top-level fields, so renaming a field of a record a
  message *carries* passed `EventContractTests` in every service. `MediaReadyV1` carries a list of
  `MediaRenditionV1`, which is exactly that hole on a consumer-facing event. `EventContract.Describe` now walks into
  any type the producer declared beside the message, cycles guarded and enums left as names; Media's snapshot gained
  the nested fields and BuildingBlocks gained a test for it.

**Recorded, not changed:**

- The editors' list cursor is the raw last slug rather than an opaque token. Catalog's AD-03 list does the same, and
  one service diverging is worse than both being changed together before the mobile apps freeze the contract.
- `status` is a string with no enum in the document, deliberately: `RecipeStatuses` already names states no code
  produces, and a client must tolerate one it has not seen.
- Create takes no idempotency key, so a retried create whose first answer was lost is told the slug is taken.
  `.claude/rules/api-contract.md` asks for keys on a named set of commands and this is not one of them; the prompt
  that builds `Limits` and the idempotency surface can take it.
- The shared `ProblemDetails` schema in every service's OpenAPI snapshot omits `code`, `retry` and `traceId`, which
  clients are told to rely on. Pre-existing in all four services and a change to the generator, not to Recipes.
- `MediaReadyV1` carries `AccountId` in its body as well as its envelope, as `AccountDataErasedV1` already does: a
  consumer deserialises the body.
- `RecipePictureProjectionBusiness` takes `MediaReadyV1` directly rather than mapping it to a Recipes record first.
  Crossing on another service's `*.Contracts` is what Contracts are for.

**Put to the owner, because each overturns or confirms a decision they took, and both are now answered:** the
picture projection's account data closes here (PC-101), and editing a published recipe in place is accepted until
versioning exists (PC-108).

## Known gaps, accepted for now

- **A published recipe is edited in place** (PC-108, the owner's decision). `PUT` rewrites a published recipe's
  title, summary and pictures and the page changes at once, which `.claude/rules/recipes.md` and CLAUDE.md say a
  published version should not do. RC-11's machinery is RP.10.13's, and refusing the edit until then would leave MVP
  with no way to correct a published page at all. RP.10.13 turns the edit into a reviewed new version.
- **No export of the picture projection.** The rows are deleted with the account but carried in no archive, which
  is PC-53's open question exactly as Media recorded it: how a second service's part reaches Identity's archive is
  the prompt that joins the export's to answer. A deletion does not wait for it.
- **An erasure cannot reach a cached page.** Recipes' rows go at once, and an edge or a browser holding a rendered
  recipe page keeps it until that page's own caching rules expire it — which no prompt has written yet. Media
  records the same gap for a rendition's bytes.
- **No `[OperationLimit]`.** The same gap RP.0.8, RP.0.11 and RP.1.1 recorded: `LimitedOperation` does not exist.
  The editors' routes sit behind the gateway's `account` limit and the public read behind `public-read`.
- **No funnel event.** Nothing in Recipes records to `AnalyticsCatalogue` yet. A recipe view is the surface worth
  counting and it is the recipe *page*'s (RP.1.10), so the event and its `surface` choice arrive together there.
- **No cache.** The public read goes to SQL every time. Recipe pages have a performance budget
  (`.claude/rules/seo-ssr.md`) and the caching prompt owns the edge and Redis layers; the read is two seeks and a
  small join, and the indexes it needs are in place.
- **No sitemap and no `noindex`.** NF-06's sitemaps and canonical rules are RP.1.12's. Nothing unpublished is
  readable, which is the half of that requirement this prompt could honestly deliver.
- **A recipe's gallery is rewritten on every save** rather than merged. Positions are contiguous from 1 and a
  reorder changes most of them anyway, so the rows go and come back; a gallery is a handful of pictures.
- **No audit of an editor's changes.** Who published or renamed a recipe is a log line, not a row, until the admin
  audit log (RP.3.1). `.claude/rules/recipes.md` asks for every transition to be audited, and that is the prompt
  that can keep the promise.
- **The cross-service journey's limits were raised again.** The gateway's sign-in limit (ten a minute per address)
  and its own request window (three hundred) join the `account` limit the fixture already raised: a seventh journey
  signing in, and two journeys polling a pipeline for up to two minutes each, were enough to make the run refuse
  itself with a 429. Every journey in a run comes from one address; the limits are right for a deployment and wrong
  for a test host, and what they do is still asserted by the platform tests and Identity's abuse tests.
