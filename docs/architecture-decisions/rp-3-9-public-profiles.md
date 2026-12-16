# RP.3.9 — Public profiles (CM-08)

A cook's public page: the name they chose, the sentence under it, their picture, and what they have made public —
their recipes, their reviews, the check-ins in the galleries, and the areas collections and badges will fill.

This is the prompt that makes a name public on PantryCooks for the first time. Nothing of anybody's has had a byline
anywhere until now: Search indexes the source's label rather than an author (PC-181), and a review and a check-in
have carried no name at all (PC-329, which said "a name is the first thing RP.3.9 will own"). So it is also the
prompt that decides what a name costs — who may read it, who reads it before a stranger does, and what happens to it
when its owner leaves.

The owner approved the layout before implementation and decided four questions (PC-346 through PC-349).

## The loop, end to end

```text
PUT /api/v1/me/profile            handle? + displayName + bio? + pictureAssetId?
   │
   ├─ the handle is free           unique over every profile, published or waiting
   ├─ and fixed once chosen        a later request that would change it is refused, never ignored
   ├─ the picture is yours         Community's own projection of Media.MediaReady, purpose=profile-photo
   ├─ the allowance                Community:Profiles:MaxEditsADay, counted from community.ProfileEdits
   ├─ the row                      unique (AccountId) — "one profile per account" in the database
   └─ the card changed? the item    kind=profile, subject=community, version=ContentVersion  ┐ one
                                     + Ai.RunAiTask, the platform's allowance (RP.3.4)       ┘ transaction
   ▼
the moderators' queue              the row: the name, as its owner wrote it
                                   the detail: the handle, the whole bio and the picture drawn (PC-351)
   ▼
POST …/items/{id}/decisions        approved → Published{DisplayName,Bio,PictureAssetId} = the card,
   │                                            PublishedAt ??= now  → the page exists
   │                               refused / changes asked → there is still no page; its owner reads why
   ▼
GET /api/v1/profiles/{handle}      the page: the passed card, the figures, and page 1 of each section
GET …/{handle}/{recipes|reviews|made-its}?cursor=   "Show more", in the browser
GET /api/v1/me/profile             its owner: what they last wrote, where it is, and why

a review's and a check-in's public read      → carry the author's byline, where the author has a page
```

Nothing is published to another service. A profile moves no figure anybody else holds, so Community publishes no
event for it; the recipe page reads the bylines with the reviews and the gallery it already reads.

## Decisions

### PC-346 — the public name is Community's, not Identity's

**The owner's decision.** `community.Profiles` holds the display name, and Identity's `DisplayName` stays what the
app greets the account by.

**Why.** It is what "only what the account chose to make public is shown" means for a name. Identity's name was typed
at sign-up, has never been public anywhere (PC-181), and a cook who called themselves "sam work laptop" there has not
chosen to be called that by strangers. Keeping the public one here also means Community needs no projection of
Identity's accounts and no event of Identity's — `AccountRegistered` and `AccountPreferencesChanged` still have no
subscriber — and an account with no row here has no public face at all, which is the correct default.

**What follows.** A byline is read from this row and from nowhere else, so there is exactly one place a name can come
from and exactly one thing to delete when its owner leaves.

### PC-347 — the whole card waits for a moderator, and until then there is no page

**The owner's decision.** The display name, the bio and the picture are **one** queue item, `profile`, judged in one
decision. Until a reading has been passed, `GET /api/v1/profiles/{handle}` is a 404.

**Why.** `.claude/rules/community.md` says nothing user-generated is public until moderation passes it, and a profile
is the one thing on PantryCooks whose *every* part is user-written. A rating's stars count at once because a number
has nothing in it to judge (PC-322); a check-in counts at once because "I made this" is a fact about a recipe
(PC-336). A profile has no such part: the name a stranger reads is as public as the sentence under it, and a page
that showed the name while the bio waited would be the thing itself, published.

**What it costs.** A new cook's profile is private-until-passed, which is exactly what a recipe submission already
does, and their reviews and check-ins stay on recipe pages meanwhile — nameless, as they were before this prompt. A
refusal and a request for changes are read on `/api/v1/me/profile`, in the moderator's own words, because Community
holds both the profile and the decision.

**What follows.** `ProfileContentStates` has no `none`: a profile row exists only because somebody wrote one, so
there is no state in which it holds nothing. And the edit is held to the same rule as a review's words and a
check-in's note — what was passed stays on the page while the new reading waits (RC-11, PC-325, PC-341).

### PC-348 — a byline is read from a published profile, and from nowhere else

**The owner's decision.** A review and an "I made it" card carry their author's name and a link to their page where
that account has a profile a moderator has passed, and carry no name at all where it does not. This closes PC-329.

**Why.** It is the promise PC-329 made, and it keeps the rule that made it: a name is public because its owner chose
to publish one. An account that never made a profile, one waiting for a moderator, one refused and one deleted all
read alike — which is also what stops a byline from becoming a way to learn that somebody's profile was turned down.

**The byline carries no picture.** `pc-avatar` draws initials. A page of ten reviews would otherwise carry ten
pictures' renditions — three formats of several widths each — for a 36-pixel circle, and the picture is already on
the page the byline links to.

**What follows.** Community reads one query of bylines per page of reviews or check-ins, never one per row, and the
author key on those rows stays what it always was: something for the erasure to find them by, not a public fact.

### PC-349 — the handle is chosen once

**The owner's decision.** The handle is read on the first write and fixed afterwards. A later request that sends a
different one is refused with `community.profile.handle_fixed.conflict`.

**Why.** It is the address strangers link to. Keeping every handle a profile has ever had, as a recipe keeps every
slug (PC-98), is the alternative, and it is a table, a redirect and a uniqueness rule over all of them — a prompt's
worth of work for something a cook does once. Refusing the change rather than ignoring it matters as much as the rule
itself: a cook who typed a new handle and was answered "saved" would be looking at a page that did not take it.

**What it costs.** A typo in a handle is permanent until the prompt that allows a change arrives. The display name,
which is what a reader actually sees, is freely editable.

**A handle is taken the moment it is chosen**, published or not: two cooks could otherwise both be told it was free,
and the second would lose the name after a moderator had passed it.

### PC-350 — an account's deletion deletes the profile outright

The profile row and every record of its having been sent go with the account (`AccountErasure.Delete`); its recipes,
reviews and check-ins stay and lose whom they name, as they already did.

**Why.** Every other row Community keeps is content a recipe keeps: a review's words and a check-in's note outlive
their author, because taking one down would move a figure nobody changed their mind about (PC-137's rule, PC-334,
PC-345). A profile is not content about a recipe. It is a page with a person's name, their face and their words on
it, and once they have asked to be deleted there is nobody left to correct it, answer for it or take it down.

**What follows, for free.** Every byline of theirs goes with it, because a byline is read from this row: a deleted
account's reviews become nameless again by the same read that drew the name. Nothing has to go looking for them.

### PC-351 — a moderator reads the name, the bio and the picture

The queue's row shows the display name; the detail read carries the handle, the whole of the bio and the picture
drawn from Community's own projection, and the moderators' drawer draws them.

**Why.** PC-339's reasoning, for the kind that needs it most: a moderator deciding whether a stranger may read this
name and see this face cannot do it without reading and seeing them. Community owns the profile and the projection,
so this is a read of its own store and no call to anybody — what PC-259 forbids is Community reading *another
service's* content.

### PC-352 — Recipes' publication event carries the author

`Recipes.RecipeVersionPublished.v1` gained an optional `authorAccountId`, which the internal published-recipes read
carries too, and Community keeps it on its copy of the publications.

**Why.** A profile lists the recipes its owner wrote, and Community had no way to know whose a recipe was: the event
carried no author by an earlier decision (PC-181, made when no name was public anywhere). The alternative was to
join the moderation queue's own rows — Community does hold who submitted each recipe — but that finds only community
submissions queued since RP.3.2, so an editor's recipes and a syndicated cook's would silently be missing from their
profiles. **The contract between the two services, named first**, as a prompt that touches two must: one optional
field, additive in both snapshots, and Search ignores it and is still not a participant in an account's deletion.

**What follows.** Community's copy of the publications holds account data for the first time, so it joins the
account-data list's `Anonymize` column, and **Community clears the key itself**: Recipes writes no message when an
author is erased, because nothing a visitor reads on the recipe changes — which a test now pins
(`The_event_names_the_account_that_wrote_the_recipe_and_stops_naming_a_deleted_one`).

### PC-353 — the allowance is counted from an append-only row, not from the queue

`community.ProfileEdits` is one row per reading sent, and `Community:Profiles:MaxEditsADay` (10) is counted from it.

**Why.** Found by a test. A profile is one subject, and a new reading withdraws the one waiting (PC-335's rule), so
the queue holds at most one row for it however many times its owner rewrote the name today — an allowance counted
from the queue, as a check-in's is (PC-344), would never have bitten at all. This is
`recipes.RecipeSubmissions`' reasoning exactly (PC-307): what has been *sent* is counted where sending is recorded.

## What was built

```text
Recipes     RecipeVersionPublished.v1  + optional authorAccountId (PC-352); the internal read carries it too
Community   community.Profiles         one per account · unique (AccountId) · unique (Handle)
            community.ProfileEdits     one append-only row per send (PC-353)
            community.Recipes          + AuthorAccountId, indexed (Author, PublishedAt, RecipeId)
            community.Pictures         now projects profile-photo as well as review-photo
            GET  /api/v1/profiles/{handle}            anonymous · the card, the figures, page 1 of each section
            GET  …/{handle}/recipes|reviews|made-its  anonymous · "Show more"
            GET  /api/v1/me/profile                   the account's own, in any state, with the reason
            PUT  /api/v1/me/profile                   replaces it; a changed card goes to the queue
            ModerationKinds.Profile · ProfileContentStates · the detail read's `profile`
            a byline on every public review and every gallery card, where the author has a page
Gateway     /api/v1/profiles → community (public-read) · /api/v1/me/profile → community (account)
Analytics   profile_saved v1 · hasText · hasPicture
Web         /profiles/:handle (public, server-rendered detail page) · /account/profile (settings)
            models/byline.models.ts · models/profile.models.ts · services/profiles-api.service.ts
            core/seo: profilePageStructuredData (ProfilePage + Person), og:type profile
            the recipe page's reviews and gallery draw a byline (pc-avatar + a link)
```

Nothing new in the library: `pc-avatar` was built in RP.0.4 and had never been used, and the rest of the page is
`pc-page-head`, `pc-list-shell`, `ul[pcCardGrid]`, `pc-recipe-card`, `pc-rating`, `pc-card`, `pc-lightbox`,
`pc-topic-card`, `pc-empty-state` and `dl[pcFacts]`. The one library change is a word: `PageHeadContent.openGraph.type`
now allows `profile` beside `article` and `website`.

## What differs from what the prompt asked

- **Collections and badges are areas with an empty state, not content** — the scope lists collections as a section,
  and public collections are RP.10.7's while badges are RP.10.6's. Each says what it is waiting for, so a visitor
  does not read an empty shelf.
- **A profile's recipe cards carry no picture**, because Community's copy of the publications holds a title, a slug
  and whether the recipe is public (PC-327) and is not a search document. The card draws the library's own panel
  where a picture would be, with the rating from Community's own figures.
- **The recipe page gained bylines** (PC-348), which the prompt does not mention: PC-329 parked them here, and a
  profile nothing links to is a page nobody finds.
- **Recipes was touched** (PC-352), for one optional field on one event. Every other line of this change is
  Community's or the web's.
- **A new moderation kind, `profile`**, where the published vocabulary had five.
- **No `[OperationLimit]`** and **no idempotency key**, as every prompt since RP.0.8 has recorded: the allowance is
  `Community:Profiles:MaxEditsADay`, counted from the account's own send rows, and a replace is idempotent by shape.

## What the reviewer found

`@design-review` (the prompt's own `UTILIZATION`) read the whole UI change and ranked eleven findings. **Two were
defects**, both mine, and each is now fixed with a test that fails without it:

- **An automatic write sent what was being typed.** Removing the picture, and a picture finishing its upload, both
  sent the live form — so a cook half-way through rewriting their bio would have sent those words to a moderator
  without pressing Save. Both now send the name and the sentence the **server** holds
  (`sends the name the server holds when the cook removes their picture, not what they are typing`). This is exactly
  RP.3.8's finding, in a file written after it; the lesson was recorded and still not applied.
- **A picture that became ready during a save was dropped silently**, because the write returned early while another
  was in flight. It now waits for that write and goes with the next, as the check-in panel's does.

Three more were real and are fixed: the Save was `disabled` while it waited, which drops the cook's focus to the page
(it is now focusable with `aria-disabled`, as every other form's Save is); a write's answer overwrote a name or a
sentence typed since (`keeps what the cook has typed since a write they did not make`); and a refused picture was said
twice, once beside the uploader and once in the whole-write sentence.

Three were checked against the house pattern and **not** changed, with the reason: `pc-recipe-card` draws stars only
when the rating is above nought, so `rating ?? 0` is right and is what the hub page does; `pc-rating`'s read-out
announces "N out of 5" from its own `value`, so the recipe page's label-less stars are not silent; and the
`madeItCount` on a profile is Community's count of **gallery** check-ins, not RP.3.8's count of every check-in — the
reviewer could not see the server, and `ProfileRepository.FiguresAsync` counts only rows with a published reading.
Three were preferences and are left: the lightbox's heading repeats RP.3.8's wording verbatim, a byline is the bare
display name, and the feature imports `RecipePictureComponent` from `src/app/public/recipe/`, which is the path
RP.1.19's recipe box took and RP.3.8's moderation page took after it.

## Known gaps

- **No private profiles, no blocking and no reporting** (RP.3.10): every profile a moderator has passed is public to
  everyone, and `.claude/rules/community.md`'s "a private profile shows nothing beyond the display name" is marked
  not yet true.
- **No follows, no activity feed** (RP.10.5), **no public collections** (RP.10.7) and **no badges or reputation**
  (RP.10.6). The last two have their area on the page and nothing in it.
- **No profiles in the sitemap**, and no `/api/v1/sitemaps/profiles`: the page has a canonical URL and is indexable,
  but nothing lists the profiles for a crawler. The prompt that adds the route answers it from Community.
- **A handle cannot be changed** (PC-349), and there is no "is this handle free?" read: the `PUT` is what answers.
- **A profile's recipe cards carry no picture, time or difficulty**, and there is no "Most made" or any other sort of
  a cook's recipes: they are newest first.
- **An editorial recipe's byline is still the source's label** (PC-181, RP.4.3). This prompt names a *cook*; what a
  recipe page says about an editorial author is RP.4.3's.
- **The data export does not carry a profile.** `Profiles` and `ProfileEdits` are listed `NotExportedBecause =
  ExportPending`, the same open question RP.3.2, RP.3.7 and RP.3.8 left (PC-53). The deletion does not wait for it.
- **The same races RP.3.7 and RP.3.8 recorded.** The test host is one SQLite connection, so neither is reachable: two
  content-changing writes from one account at the daily ceiling can both pass the allowance, and two accounts racing
  for one handle are separated by the unique index rather than by the read above it (which is why the write retries
  the whole thing on a `DbUpdateException` and answers "taken" on the second pass).
- **No live run**: the AppHost was not started, so the loop from a browser through the emulator — an upload, Media's
  worker, `MediaReady`, a profile, its queue item, a moderator's decision, the page — has never executed end to end.
  Every test is against the test hosts. The pages were never opened in a browser, and no Lighthouse figures were
  taken for the profile page.
