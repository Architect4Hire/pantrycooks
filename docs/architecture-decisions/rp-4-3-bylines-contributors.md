# RP.4.3 — Bylines and contributor profiles

*Requirement ED-09. Builds on RP.4.1 (AD-01, the editorial workflow) and RP.3.9 (CM-08, a cook's public profile).*

Decisions taken while giving the editorial desk its bylines: the pages whose names go under a piece's title, the
addresses those names link to, and the one rule the prompt asks for — **a byline links to a profile only when it is
public**. They continue the numbering of [`rp-4-2-test-kitchen.md`](rp-4-2-test-kitchen.md). The owner was shown the
byline rules before implementation and chose on four questions.

Date: 2026-12-18.

| ID | Decision | Status |
| --- | --- | --- |
| PC-375 | A contributor's page is a fifth kind on the one workflow, not a record of its own | Decided by the owner |
| PC-376 | A contributor is Editorial's row and not a cook's profile, because a PantryPress creator has no account | Decided |
| PC-377 | A byline is an ordered list of contributors, and is not the piece's writer | Decided |
| PC-378 | Whether a name is a link is the server's answer, and it is true only of a published page | Decided |
| PC-379 | A page names the session's account or none, and the deletion clears it and keeps the page | Decided by the owner |
| PC-380 | A kind whose body is its own is made at its own route | Decided |
| PC-381 | Editorial's first public read carries what a reader is told and nothing else | Decided by the owner |

```text
Editorial  editorial.EditorialItems  kind='contributor' — the name is its Title, the address its Slug,
                                     the sentence under it its Summary
           editorial.Contributors    (itemId PK · accountId? · origin · externalUrl?)
           editorial.ItemBylines     (itemId · contributorItemId PK · position)

           GET  /api/v1/admin/cms/contributors        (desk roles)   ?state=
           GET  /api/v1/admin/cms/contributors/{id}   (desk roles)
           POST /api/v1/admin/cms/contributors        (writer | editor)
           PUT  /api/v1/admin/cms/contributors/{id}   (writer's own | editor)
           PUT  /api/v1/admin/cms/items/{id}          + byline: [contributorItemId]
           every move:  POST /api/v1/admin/cms/items/{id}/transitions    (the one workflow)

           GET  /api/v1/contributors/{slug}           anonymous · published pages only
           editorial.item.created · editorial.item.saved   (the audit vocabulary, unchanged)

Gateway    /api/v1/contributors → editorial (public-read) — Editorial's first public route
AppHost    ssr.WithReference(editorial.Api)

Web        /contributors/:slug — the public page, server-rendered, ProfilePage + Person
           /app/admin/cms/contributors — the desk's contributors as a library, a page in a drawer
           the desk's drawer: the byline as removable tokens, added from a combobox of contributors
```

## PC-375 A contributor's page is a fifth kind on the one workflow

**The owner's decision.** `EditorialKinds.Contributor` joins the four kinds, and a contributor's page moves through
`Draft → InReview → Approved → Scheduled → Published → Archived` like everything else the desk publishes.

**Why.** This is the opposite of the choice RP.4.2 made for the test kitchen's verdict (PC-368), and for the opposite
reason. A verdict is a fact about somebody else's page: no URL, no standfirst, no reader of its own. A contributor's
page **is** a page the desk publishes at a URL, with a name at the top and a sentence under it — which is exactly what
PC-362's one row and one workflow are for.

**What it buys.** "Is this name public?" is `EditorialStates.Published` and nothing else, so the prompt's restriction is
the state machine's rather than a flag somebody has to remember to check. And the question "who may make a name
public?" is already answered: a writer drafts, an editor passes, a publisher publishes. Because `approve` is
`RequiresAnotherPerson`, **nobody publishes their own bio** — which fell out of RP.4.1's separation without a line of
new code.

The alternative was a record of its own, `editorial.Contributors` with a `published` flag of its own, as the verdicts
are. That is a smaller row and a larger prompt: its own publish rule, its own audit actions, and its own answer to who
may make a name public, beside a workflow that already answers all three.

**What it costs.** A contributor's page can be *scheduled*, which is odd for a bio and which nothing prevents; and
`Archived` is terminal, so a page taken out of the public does not come back (RP.4.1 ships no move out of the archive).
Both are the workflow's own properties and neither is wrong — a page scheduled to go live with the piece it is bylined
on is a real thing to want.

## PC-376 A contributor is Editorial's row and not a cook's profile

`editorial.Contributors` hangs off the item that is the page, and holds what only a contributor has: where they come
from, their own site, and the account whose byline it is where there is one.

**Why not Community's profile** (CM-08, RP.3.9). The requirement's own case settles it: *PantryPress creators can be
bylined*, and a PantryPress creator has no PantryCooks account at all — so there is nothing for a row keyed by
`AccountId` to be keyed by. And a cook's profile is the person's own page about themselves, judged by a moderator
because every word of it is user-written (PC-347); a contributor's page is the desk's own publication about somebody
it credits, written by a writer and passed by an editor. Putting the second through moderation would be the desk
asking a moderator to approve its own masthead.

So PantryCooks now has **two kinds of byline, and neither is read from the other**: `ProfileByline` names a cook
(PC-348) and `ContributorByline` names somebody the desk credits. The web keeps both in one module,
`byline.models.ts`, for the reason that module already gives: a review carries one and a profile *is* one, so putting
either in the other's file would make the two import each other.

**What follows.** `Origin` is published vocabulary — `staff`, `pantrypress`, `guest` — because the public page answers
it and the page draws the sentence from the server's word rather than working it out from a flag.

## PC-377 A byline is an ordered list, and is not the piece's writer

`editorial.ItemBylines` is one row per contributor on one piece, with a position, and a piece may carry up to
`BylinePolicy.MaxContributors` (six) of them.

**Not the writer.** `EditorialItem.WriterAccountId` is who worked on the piece at the desk, which is what the
workflow's "a writer moves their own piece" is about. A byline is whose name a reader sees. A staff editor writing up
a PantryPress creator's piece is both at once, and neither is the other — so the two are different columns and the
answer carries both.

**Ordered**, because "Words by A, photographs by B" is a real byline and a set is not. The order is the order the desk
added the names: the drawer's picker appends, and a save replaces every row rather than reconciling, since the order
is part of the byline and keeping one row while moving another would renumber them anyway. There is no way to reorder
a byline without removing a name and adding it again, which is the smallest thing that works and is worth saying out
loud.

**A contributor's page carries no byline of its own**, which the save refuses: it is what a byline points at.

**Checked in two places, for two reasons.** How many names, and whether any is repeated, is the Business's — those are
answerable from the request. Whether each id *is* a contributor's page is the database's, inside the write's own
transaction, exactly as a taken slug is. A byline naming something the desk does not hold refuses the whole save, so
the title that travelled with it is not written either.

## PC-378 Whether a name is a link is the server's answer

Every byline carries `linked`, true only where the desk has published that contributor's page. A draft, one with an
editor, one approved and waiting for a publisher, and one archived all read `linked: false` — **the name still shows**,
because the desk put it there, and there is simply nothing to visit.

**Why the server says it.** `.claude/rules/frontend.md`: no page reasons about states. A page that worked out "is this
state published?" for itself would be a second copy of the workflow, and the second copy is the one a reader would be
shown. This is `ProfileByline.Linked`'s rule exactly (PC-355, a private cook's name without a link), arrived at from
the other direction.

**And no picture**, for PC-348's reason: `pc-avatar` draws initials, and a list of pieces would otherwise carry a
projection's renditions once per name for a 36-pixel circle. A contributor's page carries no picture at all today
(see "Known gaps").

## PC-379 A page names the session's account or none

**The owner's decision**, on two questions at once.

`Contributors.AccountId` is optional and is **only ever the session's own**: the request carries `mine: true|false`,
never an account id (`.claude/rules/tenancy.md`, "Resolution"), so the desk cannot point a page at somebody else's
account. Most rows name nobody — every PantryPress creator's and every guest's.

It is not what makes a page public, it is shown to nobody, and the answer says only whether it is *the caller's own*
(`mine`) and whether *any* account holds it (`claimed`), never whose. What it is for: the desk can offer a writer
their own byline, and an account's deletion can find the page.

**An account's deletion clears the link and keeps the page** (`AccountErasure.Anonymize`, PC-137's rule). This is the
opposite of what a cook's profile does (PC-350, which deletes it outright) and the difference is who wrote it: a
cook's profile is the person's own page about themselves, and once they are gone there is nobody to correct it or take
it down; a contributor's page was written by a writer, passed by an editor and published by a publisher, and the desk
answers for it — a byline on a published article is part of the content.

**What it costs, stated rather than discovered.** A departed writer's name and the sentence under it stay on their
masthead page until the desk archives it, and nothing on the page says the account is gone. The account-data list
says so in those words. The owner was shown the alternative — delete the page, and every byline to it loses its name,
as a cook's reviews do — and chose this.

## PC-380 A kind whose body is its own is made at its own route

`POST /api/v1/admin/cms/items` refuses `kind=contributor` and names the route that makes one. A contributor created
there would be a page with no origin and nobody's name attached to it — a body belonging to nothing, which is the
defect an unchangeable kind exists to prevent (PC-362).

`EditorialKinds.WithTheirOwnRoute` is the list, and each later kind with a body of its own joins it in the change that
gives it one — RP.4.4's article among them, if its blocks are required at creation.

The split runs the other way too, in the UI: the desk's drawer shows a contributor's page as facts and sends its
fields to the contributors' page, and the contributors' page sends every move to the desk. **One place for each job**:
one state machine, one route to move a piece along it, and one form that knows what a contributor has.

## PC-381 Editorial's first public read carries what a reader is told and nothing else

`GET /api/v1/contributors/{slug}` is the first anonymous route Editorial has ever had — until now every one of its
routes was `/api/v1/admin/**`. It answers the name, the sentence, the origin, the site and when the page went live.

No account, no state, no version, and no word about whether a page that is not published exists: **a draft, one in
review, one approved, one archived and an address nobody has taken all answer the same 404**, so the address cannot be
used to learn that somebody's page is being written or was turned down (`.claude/rules/tenancy.md`, "Resolution"). A
malformed address answers it too, read as a slug before anything is looked up.

Nothing on it varies by visitor, which is what lets the public page that renders it be identical for everybody
(`.claude/rules/gateway.md`). The SSR host reads it directly, by service discovery, with no token — a reference in the
AppHost and no `WaitFor`, so an Editorial that is down is a 503 page rather than a host that will not start.

**No list of their work.** A contributor's published pieces have no public page of their own until an article's
arrives (ED-02, RP.4.4), and a list of titles nobody can open is worse than an area that says what is coming —
RP.3.9's answer for collections and badges, applied again.

## What was built

- `editorial.Contributors` and `editorial.ItemBylines`, one migration with two tables and two indexes.
- `EditorialKinds.Contributor` and `ContributorOrigins` in Editorial's Contracts; `ContributorBusiness`,
  `ContributorDataLayer`, `ContributorRepository`, `IContributorDeskFacade` and `IContributorPageFacade`.
- `EditorialFields` and `EditorialAvailability`, which the desk's Business and the contributors' Business both ask, so
  "what may a title be" and "what may this caller do to this piece" have one answer each.
- `SaveEditorialItemViewModel.Byline` and `EditorialItemServiceModel.Byline`, additive in the OpenAPI snapshot.
- The gateway's `/api/v1/contributors` route, on the public-read limit, and `ssr.WithReference(editorial.Api)`.
- `/contributors/:slug` — the public page, with `ProfilePage`/`Person` and a canonical URL — and
  `/app/admin/cms/contributors`, the desk's contributors as a library with a page in a drawer.
- `cleanPublicPath` lower-cases a contributor's address, as it does a recipe's slug and a hub's key (PC-173):
  Editorial holds every slug lower case and refuses a capital outright, so without it a capitalised link to a
  byline's page would 404 where a capitalised link to a recipe redirects.
- The byline in the desk's drawer: removable `pc-token-chip`s added from a `pc-combobox` of the desk's contributors,
  sent with the piece's own Save.

## What the reviewer found

`@test-gap-analyzer` (the prompt's own `UTILIZATION`) read the behaviour against its tests and ranked eleven findings.
**Two were defects**, both mine, and each is now fixed with a test that fails without it:

- **A save could take somebody else's byline off their page.** The contributors' drawer filled `mine` from
  `contributor.mine`, which is false on a colleague's page, so an editor fixing a title sent `mine: false` and the
  server's `false => null` cleared the writer's claim — silently, with nothing on the page to say so. Whose byline a
  page is, is now **that account's own to set and to let go**: the server refuses a save that would clear a claim it
  does not hold or put the caller's name on a page another account holds, and the form says so instead of offering
  the choice (`Nobody_takes_somebody_elses_byline_off_their_page_or_puts_their_own_name_on_it`, and the web's
  `leaves whose byline a page is alone when it is somebody else's`). Both sides, so neither is the only thing
  standing between a claim and a save.
- **A save about the standfirst could un-credit everybody.** The desk's drawer sent `byline` on every save, and an
  answer carrying no `byline` at all decodes as none — so one malformed read followed by any save would have cleared
  the names. The byline now travels **only when it has been changed**; an untouched one is left out, which the server
  reads as "leave the names alone" (`leaves the byline out of a save that never touched it`).

One more was a real limitation and is fixed: the byline picker read one page of contributors (25), so the
twenty-sixth could not be bylined. It now asks for the server's own ceiling (100), and past that it wants a
type-ahead the server answers, which is a prompt of its own.

Four were gaps in the tests rather than in the code, and each now has one: a second writer cannot change another's
page; a scheduled page is not public and the Worker is what makes it so; a refused write records no audit row and an
accepted one records exactly one, keyed by the page; and a save-time refusal (a taken address, a `javascript:` URL)
writes nothing. The decoders gained a spec of their own — an unknown origin, a `linked` that is not a flag, and a
desk page with one row it cannot read are all refused at the boundary.

The rest were checked and left, with the reason: the public 404 is compared by error code rather than by wire body
(`ProblemFamilyWireTests` asserts that per family), the picker's own chip derives its link state from the list row it
was added from and the save's answer replaces it, and the `Restrict` foreign key is the database's rather than this
change's.

## Verification

- `dotnet run --project src/Services/Editorial/PantryCooks.Editorial.Tests` — 165 tests (up from 129): what a
  contributor's page may be, who may write one, the four roles' reads, the public read's one 404 for every state that
  is not published, the byline's order, its refusals and what a refused save leaves alone, the audit rows a refusal
  does not write, and the erasure.
- `dotnet run --project tests/PantryCooks.Platform.Tests` — 238, with the gateway's new route and the SSR host's new
  reference.
- `npm test` in `src/web/` — 508 app specs (up from 480) and 624 library specs, the page contract clean with no new
  exemption; `npm run build` and `npm run format:check` clean.

## What differs from what the prompt asked

- **An editorial recipe's byline is unchanged** (PC-181). RP.3.9's record parked "what a recipe page says about an
  editorial author" here; the owner was asked and chose to leave it. Doing it would mean a contributor reference in
  the `recipes` schema, Search re-indexing every card's byline and Search joining the account-deletion workflow —
  three services for a prompt whose `CONSTRAINT` names one. Recipes and Search still say "PantryCooks editors".
- **A contributor's page carries no picture**, which the owner chose: a face would mean a new `contributor-photo`
  purpose in Media, Editorial's first projection of `Media.MediaReady` with a new subscription, the uploader check and
  a tombstone — RP.3.9-sized work about Media rather than about bylines. `pc-avatar` draws initials on the page and on
  every byline.
- **The desk gained a contributors page and a byline picker**, which the prompt does not describe in those words: a
  byline nobody can set is not a byline.
- **No `[OperationLimit]` and no idempotency key**, as every prompt since RP.0.8 has recorded. A contributor's page is
  the desk's own work, behind four audited platform roles, and a replace is idempotent by shape.

## Known gaps

- **No picture on a contributor's page** (above), so no `image` in its structured data and no `og:image`.
- **No contributors in the sitemap**, and no `/api/v1/sitemaps/contributors`: the page has a canonical URL and is
  indexable, but nothing lists the pages for a crawler. The same gap RP.3.9 left for profiles, and the prompt that
  adds one answers both from their owning services.
- **No list of a contributor's work** (PC-381), until an article has a page.
- **A byline cannot be reordered in place** (PC-377): a name is removed and added again.
- **An address cannot be changed once the page is published**, because only a draft's fields may change and RP.4.1
  ships no redirect; the prompt that gives a piece a public page decides what a rename leaves behind (PC-366).
- **A contributor's page can be scheduled**, which PC-375 accepts rather than prevents.
- **A writer can only claim their own byline on a page they wrote.** An editor setting up a colleague's page leaves it
  unclaimed, and the colleague cannot claim it afterwards unless they are an editor: `mine` is the session's, only a
  draft's fields change, and a claim another account holds is now refused outright to everybody else. A page nobody's
  account holds works exactly as well.
- **The byline picker holds one page of contributors** (100). Past that the twenty-sixth — or the hundred-and-first —
  needs a type-ahead the server answers rather than a list the browser filters.
- **The data export does not carry a contributor's page.** `Contributors` is listed `NotExportedBecause =
  ExportPending`, the open question RP.3.2, RP.3.7, RP.3.8, RP.3.9 and RP.4.1 all left (PC-53).
- **No live run.** Docker was not available on this machine, so the AppHost never started: the new
  `EditorialJourneyTests` journey — two contributors written, one published through the workflow, a byline saved with
  one linked name and one not, then archived — compiles and has never executed, and no page was opened in a browser.
  No Lighthouse figures were taken for the contributor page.
