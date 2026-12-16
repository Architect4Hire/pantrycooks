# RP.3.8 — "I made it" check-ins (CM-04)

An "I made it" action with an optional note and photographs, the made-it count on the recipe, and a gallery of what
cooks showed. One check-in per account per recipe per day. Photographs go through the pipeline and through
moderation.

This is the prompt that gives Community a second thing of its own to moderate, and the first photograph anybody but
an author has ever shown on a recipe page. It is also the prompt that makes "photos go through moderation" mean
something: a moderator who cannot see a picture cannot decide about it, so the moderators' drawer draws a check-in's
photographs — and, in the same change, the review's words RP.3.7 had been answering and no page had been reading.

The owner approved the flow and the gallery before implementation and decided three questions (PC-336, PC-337,
PC-338).

## The loop, end to end

```text
PUT /api/v1/me/made-its/{recipeId}     note? + photoAssetIds[] — today's check-in, a replace
   │
   ├─ the recipe must be public         Community's own copy of Recipes' publications (PC-327's rule)
   ├─ every picture ready and yours     Community's own projection of Media.MediaReady (PC-310's rule, here)
   ├─ the check-in row                  unique (RecipeId, AuthorAccountId, MadeOn) — "one per day" in the database
   ├─ the figures                       MadeItCount += 1 on the day's first, the same arithmetic UPDATE as ratings
   └─ content changed? the queue item    kind=made-it, subject=community, version=ContentVersion  ┐ one
                                         + Ai.RunAiTask, the platform's allowance (RP.3.4)        ┘ transaction
   ▼
the moderators' queue                   the row: the note's opening, or "A photograph of <recipe>"
                                        the detail: the note in full and every picture drawn (PC-339)
   ▼
POST …/items/{id}/decisions             approved → PublishedNote = Note, the photographs take the reading,
   │                                                MadeItGalleryCount += 1
   │                                    refused / changes asked → the count stays, the gallery shows nothing,
   │                                                the author reads the reason on their own panel
   ▼
GET /api/v1/made-its?recipe=            the public gallery: the figures and the passed cards, no names (PC-329's rule)
GET /api/v1/me/made-its/{recipeId}      the author: today's check-in, how many days they have made it, the state, why

RatingReconcileSweep                    nightly: the made-it figures are recounted with the ratings (PC-340)
```

Nothing is published. A made-it moves no figure any other service holds, so there is no event
(PC-338): Search draws a card's stars from `Community.RecipeRatingChanged` and holds no made-it count, and the recipe
page reads Community's own answer when it renders.

## Decisions

### PC-336 — a check-in counts at once; only what it shows waits

**The owner's decision.** `RecipeRatingSummary.MadeItCount` rises the moment a check-in is written, so the recipe
reads "12 cooks have made this" immediately. The note and the photographs are user-generated content and reach the
gallery only when a person has passed them (`.claude/rules/community.md`, "Moderation").

**Why.** PC-322's reasoning, applied again: there is no claim, no link and no abuse in "I made this", so an item
queued for the check-in alone would be a row a moderator could only rubber-stamp. A cook also sees their check-in
land, which is the whole of the interaction for most of them. The alternative — the whole check-in waits — would have
made the count a moderated figure and left a cook watching nothing happen.

**What follows.** A bare check-in is **never queued** (`A_bare_check_in_is_never_queued`), and a refusal takes down
what was shown and leaves the count: the refusal was about the photograph or the words, not about whether they
cooked it. It also makes the two figures differ by design — `MadeItCount` counts every check-in and
`MadeItGalleryCount` counts what the gallery may show — so the page carries both and says why they differ rather than
reading as a gallery that lost cards.

### PC-337 — one queue item per check-in, of a new kind, not one per photograph

**The owner's decision.** A check-in's note and its photographs are **one** queue item, `made-it`, judged in one
decision. `(community, madeItId, ContentVersion)` is its key; an edit raises the version and requeues, exactly as a
review's `BodyVersion` does (PC-335). `ModerationKinds.Photo` keeps no producer, and its comment now says so.

**Why.** It is what a moderator actually reads: one submission, a note and the pictures beside it. One item per
photograph cannot judge a check-in that has a note and no photograph, and the note is user-generated text that must be
judged too — so a photo-only item needs a second kind anyway, or the note goes unmoderated and breaks
`.claude/rules/community.md`. Two items per check-in would also fill the queue with pictures a moderator judges
without context.

**What it costs.** A moderator cannot refuse one picture of three; they refuse the check-in, or ask for changes with a
reason, which is the designed path and the one a recipe submission already follows. A prompt that needs a decision
about one picture alone has `photo` waiting for it.

### PC-338 — the "Most made" sort waits for its own prompt

**The owner's decision.** RP.3.8 ships the count and the gallery on the recipe page and changes nothing in Search.
RP.1.13 and RP.1.17 both park "Most made" on this prompt; it is not in this prompt's scope line, and unlike the
Top-rated sort (PC-330) the owner chose to leave it.

**Why.** The recipe page reads Community directly when it renders, so the count needs no event and no projection at
all. "Most made" needs a `madeItCount` on the search document — version 5, so a full reindex — a new sort, a figure on
`search.RecipeRatings`, and an event of Community's to carry it. That is a second prompt's worth of work on top of
this one.

**What follows.** A made-it publishes nothing (`A_made_it_moves_no_figure_any_other_service_holds`), and the nightly
pass announces a correction only when the **rating** figures drifted. The prompt that adds the sort is the change
that gives this figure a consumer, and it is the change that adds the event.

### PC-339 — a moderator sees the note and every photograph

A queued check-in's detail read carries the note in full and every photograph of the reading being judged, drawn from
Community's own projection, and the moderators' drawer draws them.

**Why.** "Photos go through moderation" cannot mean anything if the moderator cannot see the photograph. Community
owns the check-in and the projection its pictures come from, so this is a read of its own store and no call to
anybody — what PC-259 forbids is Community reading *another service's* content, which is why a recipe submission is
still only linked to.

**What this change also fixed.** RP.3.7 put a review's full words on the same detail read (PC-328) and no page ever
decoded them: the drawer said "Its words, pictures and method are the *community* service's. Read them there before
deciding", of a review Community itself held. The drawer now draws a review's words too. The sentence about another
service's content stays, for the kinds where it is true.

### PC-340 — the made-it figures live on the ratings' row and are reconciled by the same pass

`MadeItCount` and `MadeItGalleryCount` are columns on `RecipeRatingSummaries`, moved by the same arithmetic `UPDATE`
pattern and recounted by `RatingReconcileSweep`.

**Why.** It is the same question — what a recipe's figures are — and one row per recipe is what keeps the answers
consistent with each other and makes a page's read one row rather than two. They are open to exactly the drift PC-324
exists to catch, so they are put right by the pass that already walks every recipe.

**What follows.** A pass that found only a made-it figure wrong corrects it and announces nothing: the rating figures
did not move, and `Community.RecipeRatingChanged` carries no made-it count.

### PC-341 — a published note is its own column

`RecipeMadeIt.PublishedNote` holds the note the gallery shows, beside `Note`, which is the author's latest.

**Why.** The same reason a review has `PublishedBody` (RP.3.7): the gallery must keep showing what a moderator passed
while an edit waits (RC-11's rule, PC-325). Deriving it — "show `Note` when the published reading is the current one"
— empties the card the moment the author starts typing, which is what the first cut of this change did and what
`An_edit_leaves_the_published_card_in_the_gallery_until_the_new_one_is_passed` caught.

**Where a photograph differs.** A photograph the author **removes** leaves the gallery at once, with no decision:
taking down your own picture is your own hand, as clearing your own note is. A photograph the author **adds** waits,
because it carries no published reading yet. So an edit that only reorders or rewords leaves the gallery alone, and
one that takes a picture away takes it away.

### PC-342 — a check-in shows a review photograph, and only its author's own

Every asset a check-in names must be in Community's projection, uploaded by the caller, and uploaded for
`review-photo`. All three refusals carry the same words and the same code,
`community.made-it.picture_not_ready.conflict`.

**Why.** PC-310's rule: naming someone else's ready asset would put a stranger's picture, and the credit they asked
for, on this recipe. And a route that told "someone else's" from "never existed" from "still rendering" would say
whose pictures exist (`.claude/rules/api-contract.md`, "Shapes"). A recipe's own photograph is its author's and a
profile picture is a face; neither is a picture of this dish, so Community does not even project them — it keeps
`review-photo` alone, unlike Recipes, which keeps every purpose because its own read decides from it.

**The retry advice is `later`.** Community cannot tell a picture still rendering from one that was refused, so waiting
and asking again is the only thing a caller can usefully do — not a promise that it will arrive.

### PC-343 — the day's check-in is a replace, and the day is the server's

`PUT /api/v1/me/made-its/{recipeId}` replaces today's check-in. There is no `POST`, no idempotency key, and no field
for the day.

**Why.** "One check-in per account per recipe per day" makes the replace the operation, exactly as "one rating per
account per recipe" did: sending it twice leaves the same state, so a retry whose first answer was lost costs
nothing. The day is `DateOnly` in UTC from the server's clock — a column the database can be unique over, and not
something a client may choose. A cook who made it last week says so in the note; a cook who makes it again in March
gets a second row, so the count is "made it twice".

### PC-344 — the allowance is a daily cap on check-ins with something to show

`Community:MadeIts:MaxCheckInsADay` (20), counted from the account's own queue rows.

**Why.** The unique index bounds one recipe, not an afternoon: without this an account could check in on two hundred
recipes with four photographs each and the queue would be that and nothing else. A bare check-in is not counted —
there is nothing in it for a moderator (PC-336) — and those are bounded by the gateway's `account` policy at the
edge. Counted from the rows rather than a counter in memory a restart forgets, as PC-307 counts a submission's and
RP.3.7 counts a review's.

### PC-345 — an account's deletion keeps the card, takes the pictures, and takes a note nobody passed

A check-in's row stays and loses its author (`AccountErasure.Anonymize`), its **published** note stays, an
**unpublished** note goes, and every photograph goes.

**Why.** A published check-in is content with an author, as a published recipe is (PC-137) and as a review is
(PC-334): taking one out of a recipe's count because its author left would move a figure nobody changed their mind
about. A note nobody passed is a note nobody may ever read, and one whose author is gone is one nobody can fix or
publish (PC-308's rule). The photographs are Media's bytes, and Media deletes them with the account — so the card
keeps its words and loses its picture rather than pointing at nothing.

**A card left with nothing to show leaves the gallery**, and `MadeItGalleryCount` is recounted from the rows for
every recipe that lost one: a gallery card with no note and no picture is a blank card, and a figure that disagrees
with the gallery it describes is the drift the nightly pass exists to catch.

**The tombstone.** `community.AccountErasures` is PC-101's rule a second time. Media publishes `MediaReady` from its
worker and Identity's deletion reaches Community and Media independently, so a picture of the deleted account can
arrive afterwards and would be projected back, credit line and all, after Identity had been told Community was
finished. The tombstone is written before the pictures are swept and the whole erasure commits as one with
Community's answer, so a picture arriving after that commit is refused and one already in flight is either swept or
refused.

## What was built

```text
Community   community.RecipeMadeIts       one per account per recipe per day · unique (Recipe, Account, MadeOn)
            community.RecipeMadeItPhotos  the asset ids a check-in shows, in order, with the reading each was passed in
            community.Pictures            the projection of Media's ready review photographs
            community.PictureRenditions   their responsive sizes, as Media published them
            community.AccountErasures     the tombstone (PC-101's rule)
            RecipeRatingSummaries         + MadeItCount · MadeItGalleryCount
            GET  /api/v1/made-its?recipe= anonymous · the figures and a page of the gallery
            GET  /api/v1/me/made-its/{id} the account's own check-in for today, its state and the reason
            PUT  /api/v1/me/made-its/{id} replaces it; the note and the photographs go to the queue
            ModerationKinds.MadeIt · MadeItContentStates · the detail read's `madeIt`
            MediaReadyConsumer            Media.MediaReady.v1 → the projection
Gateway     /api/v1/made-its → community (public-read) · /api/v1/me/made-its → community (account)
AppHost     media-events/community, filtered to Media.MediaReady.v1
Analytics   made_it_recorded v1 · recipeId · photoCount · hasText
Web         pc-recipe-made-its (the public gallery, in the server HTML) · pc-made-it-panel (hydrated, personal)
            the resolver reads Community's two sections beside each other
            the moderators' drawer draws a check-in's note and photographs — and a review's words (PC-339)
```

Nothing new in the library: `pc-lightbox`, `pc-card-grid`, `pc-uploader` and `pc-card` were built in RP.0.4 and
`pc-recipe-picture` in RP.1.10; the gallery is a composition of them.

## What differs from what the prompt asked

- **A new moderation kind, `made-it`** (PC-337), where the published vocabulary had reserved `photo` for this prompt.
  The owner chose it; `photo` keeps no producer and its comment says why.
- **The moderators' drawer gained the subject Community owns** (PC-339), which the prompt does not mention and
  "photos go through moderation" cannot work without. It also fixed RP.3.7's silent gap: the review's full words were
  on the wire and no page read them.
- **The count and the gallery are two figures** (PC-336), where the prompt says "the made-it count". The page carries
  both because a check-in counts at once and what it shows waits.
- **Community gained a projection of Media's ready pictures**, which the prompt does not mention; it is what makes the
  gallery render without calling Media and what holds a cook to showing their own photographs.
- **`PublishedNote` is a column** (PC-341), found by a test rather than designed in: the first cut derived it and
  emptied a passed card the moment its author started typing.
- **The recipe page's two Community reads now run in parallel**, which closes PC-331 for this pair. The prompt does
  not ask for it; adding a second serial read to the render path would have been a second service's latency added to
  the page for nothing.
- **No `[OperationLimit]`** and **no idempotency key**, as every prompt since RP.0.8 has recorded: the allowance is
  `Community:MadeIts:MaxCheckInsADay`, counted from the account's own queue rows, and a replace is idempotent by
  shape.
- **No "Most made" sort** (PC-338), which RP.1.13 and RP.1.17 both assigned to this prompt.

## What the reviewer found

`@design-review` (the prompt's own `UTILIZATION`) read the whole UI change and ranked fifteen findings. **Two were
defects, not preferences**, and one of them was mine:

- **The panel could delete a cook's check-in** — the one that mattered. `getMyMadeIt` failing returned silently: the
  form drew empty, the save button stayed enabled, and because the `PUT` **replaces** the day's check-in, one click
  sent `note: null` and no photographs and wiped what the day held. The panel now has `loading`, `failed` and `ready`
  states: the form and the save are held until the read answers, a read that failed says so and offers "Try again",
  and `write()` refuses outright while the state is not `ready`
  (`writes_nothing_until_the_server_has_said_what_today_already_holds`).
- **The moderators' drawer discarded a typed refusal reason.** Escape, the scrim and Close all called `closeReview()`,
  which cleared it. `DESIGN-SYSTEM.md` wants a confirm through `ConfirmService` — **which does not exist in this
  workspace**, so no page can do that, and building it is not this prompt's. What the rule protects is the edit, so
  the drawer now keeps the words per item and hands them back when it reopens, and clears them once a decision is
  sent. A pre-existing defect of RP.3.2's, in a file this change touched.

Four more were real and are fixed:

- **An automatic write sent the dirty note.** Removing a photograph, or a picture becoming ready, saved whatever was
  in the textarea — words the cook had never asked to be judged. Both now send the note the **server** holds
  (`removing_a_photograph_sends_the_note_the_server_holds`).
- **A ready photograph could be dropped silently**, because `write()` returned early while another was in flight after
  the upload item had already been removed. It now queues behind the write in hand. And `remember()` no longer
  overwrites a note the cook has typed since.
- **One timer handle for every poll**: a second upload orphaned the first's chain, so `ngOnDestroy` could not cancel
  it, and a failed `media.get` stopped polling with the item left reading "success" for ever. Now a set of timers,
  cleared together, and a failed check says so on the item.
- **A day shifted backwards east of UTC.** `madeOn` is `YYYY-MM-DD`; Angular reads a date-only ISO string as *local*
  midnight, so `DatePipe` with `'UTC'` printed the day before in UTC+ zones — and the server's render and the
  hydrated one disagreed. `madeOnWords` reads it at noon UTC and formats in UTC, in the gallery, the lightbox and the
  moderators' drawer alike (`writes_a_day_as_the_day_it_was_whatever_zone_the_reader_is_in`).

Three were accessibility or wording and are fixed: the "Saved." and "Reading your check-in" live regions now exist
before they have text (`pc-notice` `quiet`); the note's and the photographs' server errors sit beside the field and
the uploader rather than in a notice at the foot of the card; and "Remove" and "View larger" now name the photograph
they act on, rather than reading the same six times. The four state notices lost `role="alert"`: they are states true
on arrival, not events.

Two were reported and **not** changed, with the reason: `font-weight: 600` and `width: 8rem` are literals, and there
is no weight token in `tokens.scss` — twenty other feature stylesheets write the same `600`, so this follows the
house pattern rather than deviating from it; and the moderation feature importing `RecipePictureComponent` from
`src/app/public/recipe/` is the path RP.1.19's recipe box already took, so moving it to `src/app/shared/` is a change
to three call sites that belongs with whoever moves the first one.

The reviewer confirmed the rest: the public-image rule holds, the gallery is SSR-safe and carries nothing personal in
the server HTML, 44px targets hold, every status is a word and a glyph as well as a colour, the lightbox follows
`DESIGN-SYSTEM.md`, every library API used exists — and the showcase needs no change, because this prompt exports no
new part.

## Known gaps

- **No "Most made" sort, no made-it count on a search card, and no trending input** (PC-338). Search is untouched.
- **No helpful votes on a check-in, no reporting one, and no way to delete one** — clearing the note and removing the
  photographs is the author's, and the check-in still counts.
- **A moderator cannot refuse one picture of several** (PC-337): they refuse the check-in or ask for changes.
- **A check-in is not in the recipe's structured data.** schema.org `Recipe` has no field for one, and the
  photographs are other people's; `aggregateRating` stays the rating's alone.
- **The gallery's cursor tie-break is the reviews' own pattern**, `Id.CompareTo` beside an `ORDER BY` on the same
  column (RP.3.2's and RP.3.7's cursors do the same). Two check-ins published in the same instant are ordered by the
  database and sought by it; no test pins the two orderings together, and SQLite cannot show a disagreement only SQL
  Server's `uniqueidentifier` ordering could produce.
- **The same races RP.3.7 recorded.** The test host is one SQLite connection, so neither is reachable: two
  content-changing writes from one account at the daily ceiling can both pass the allowance (it is read, then the
  queue row is written, under read-committed), and a reconciliation pass writing absolute figures can overwrite a
  check-in that moved between its read and its write. Both need a server database.
- **The data export does not carry an account's check-ins or its photographs.** `RecipeMadeIts`,
  `RecipeMadeItPhotos`, `Pictures` and `PictureRenditions` are listed `NotExportedBecause = ExportPending`, the same
  open question RP.3.2 and RP.3.7 left (PC-53). The deletion does not wait for it.
- **The drawer still does not *ask* before discarding** (`DESIGN-SYSTEM.md`, "It confirms before it discards"). It
  keeps the words instead, because `ConfirmService` does not exist in this workspace and no page can honour that rule
  yet. The prompt that builds it takes this over, and this is the second page waiting for it.
- **No live run**: the AppHost was not started, so the loop from a browser through the emulator — an upload, Media's
  worker, `MediaReady`, a check-in, its queue item, a moderator's decision, the gallery — has never executed end to
  end. Every test is against the test hosts. The pages were never opened in a browser, and no Lighthouse figures were
  taken for the recipe page's new section.
