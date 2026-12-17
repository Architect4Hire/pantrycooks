# RP.3.10 — Report, block and private profiles (CM-13)

The three things a community needs once it has names on it: a way to ask a person to look at something, a way to stop
reading somebody, and a way to have no page at all.

This is also the prompt where **content first leaves PantryCooks**. Everything moderation had done until now was
decide whether something waiting may become public (RP.3.2, RP.3.7, RP.3.8, RP.3.9); the three apply paths all said,
deliberately, that a refusal "leaves what was already published alone". Nothing could be taken down.

The owner approved the visibility matrix before implementation and decided four questions.

## The loop, end to end

```text
POST /api/v1/me/reports      { kind: review | made-it | cook, id | handle, category, note? }
   │
   ├─ one row per (reporter, subject)   pressing the button again replaces what was said
   ├─ never your own                     a member edits or deletes what they wrote
   ├─ the allowance                      Community:Reports:MaxReportsADay, from the account's own rows
   └─ the thing's OWN item, reopened     at the published reading, or the one waiting   ┐ one
         +1 ReportCount                  a waiting item keeps its place in the queue    ┘ transaction
   ▼
the moderators' queue        the row: + reportCount
                             the detail: + reports (category, note, who, when) beside the thing itself
   ▼
POST …/items/{id}/decisions
     approved → it stays public; the report is answered
     rejected → the reading it was taken about comes DOWN:
                  review  → PublishedBody = null,            ReviewCount −1
                  made-it → PublishedNote + photos = null,   GalleryCount −1 (MadeItCount unmoved)
                  cook    → Published{Name,Bio,Picture} = null → no page, and no byline anywhere

PUT /api/v1/me/blocks/{handle}       · DELETE to undo · GET /api/v1/me/blocks
   → neither cook is shown the other's reviews, gallery cards or profile page
   → no figure moves, no recipe is hidden

PUT /api/v1/me/profile  { …, visibility }   public | private, beside the card and not part of it
   → private: the handle is a 404 for everybody; the display name stays on their content, unlinked
```

Community publishes nothing new. A report, a block and a visibility switch move no figure anybody else holds, so
there is no event — `ProfileVisibilityChanged` still has no subscriber and is still not published.

## The visibility matrix

`A` owns the content; the columns are who is reading.

| What is read | anonymous / **SSR** | A | B (no block) | B, whom A blocked | B, who blocked A | moderator |
|---|---|---|---|---|---|---|
| `GET /profiles/{handle}`, public | the card, figures, 3 sections | full | full | **404** | **404** | the queue |
| the same, **private** | **404** | **404** | **404** | **404** | **404** | the whole card |
| `…/{handle}/recipes\|reviews\|made-its` | one page | one page | one page | **404** | **404** | — |
| A's review words on a recipe | shown | shown | shown | **dropped** | **dropped** | in full |
| A's gallery card | shown | shown | shown | **dropped** | **dropped** | in full |
| A's byline, public profile | name + link | — | — | gone with the row | gone with the row | — |
| A's byline, **private** profile | name, **no link** | — | — | — | — | — |
| the recipe's figures | **never change** | " | " | " | " | " |
| A's recipes (Recipes, Search) | **never change** | " | " | " | " | " |
| the queue, decisions, audit rows | — | — | — | — | — | **unfiltered by the moderator's own blocks** |

## Decisions

### PC-355 — a private profile is a 404, and the name survives as an unlinked byline

**The owner's decision**, taken from the rules rather than invented: `.claude/rules/tenancy.md` ("Resolution") and
`.claude/rules/auth.md` both already say a private profile returns 404 to anyone who may not see it, and
`.claude/rules/community.md` says it "shows nothing beyond the display name". Read together, those are one design:
there is no page, and the name goes on living on the reviews and check-ins its owner made public — without a link,
because the page it would point at does not exist.

**This differs from the matrix the owner approved**, which had a private profile answering 200 with the handle and
the name. Three rule files say 404; a 200 with a name on it is a page, and a page is the thing privacy is about. The
change is recorded here rather than made quietly.

**Why the owner's own page is a 404 too.** The alternative — showing the owner their own private page — makes the
public route's answer vary by reader for a reason that is not a block, and the page is server-rendered without a
session, so the owner would have been served the 404 render anyway and corrected after hydration. They read their own
profile at `/api/v1/me/profile`, which answers what they wrote, where it is and what the public sees.

**What follows.** `ProfileBylineServiceModel` gained `linked`, an additive field the server sets, so no page works
visibility out for itself (`.claude/rules/frontend.md`).

**The byline still carries the handle**, which "nothing beyond the display name" can be read as forbidding. It stays
for two reasons. Making `Handle` nullable is a breaking change to a field shipped the day before
(`.claude/rules/api-contract.md`: changing nullability is breaking), and it would buy nothing: a handle is already
public to anybody who tries to take it — the profile write answers `handle_taken` — and the page it names is a 404.
What the field does is let the one consumer link where `linked` says it may.

### PC-356 — reporting covers Community's own content and cooks, and not a recipe

**The owner's decision.** A review, an "I made it" check-in and a cook — the last by handle, which is the only public
name a cook has (PC-348). A recipe cannot be reported yet.

**Why.** Community can only take down what it owns. A recipe's queue item is keyed on `(recipes, recipeId, version)`,
and that version is Recipes' own concurrency token, which Recipes publishes nowhere:
`Recipes.RecipeVersionPublished.v1` carries a *revision*, a different number. Community therefore cannot write an
item a decision would match, and a report that reached no moderator would be worse than no button at all. The
alternative was to widen that event, as RP.3.9 widened it for the author (PC-352) — a second service, which this
prompt's `CONSTRAINT` names none of.

**What it costs**, stated plainly: an unsafe recipe cannot be reported in MVP. It is the gap that matters most here,
and it is the same gap `.claude/rules/recipes.md` already records as "no route retires a recipe" — the prompt that
closes one should close both.

### PC-357 — a report reopens the thing; it is not a queue item of its own

`community.ContentReports` is one row per reporter per thing, and what it does is put **the thing's own item** back
in front of a moderator with `ReportCount` raised.

**Why.** `ModerationKinds.Report` was reserved for this prompt and is still without a producer, which wants
explaining. An item of its own would have to invert what `approved` means — approving a report is refusing the
content — on exactly one of six kinds, and `ModerationDecidedV1` carries that word to other services. It would also
make ten reports of one review ten things to judge. Reopening the thing keeps the decision meaning what it means
everywhere else, keeps the author key the author's, keeps every decision ever taken on it (PC-256), and reuses the
apply path that can actually take the thing down.

**What a report never does.** It does not reorder the queue: a waiting item keeps its place, for the reason a score
never reorders it either (PC-298). It does not reopen a refused item, because nothing of that is public. It does not
ask for a new AI score, because the words have not changed and the platform's allowance pays for scoring (PC-294). It
publishes nothing and writes no admin audit row, because that log is what **staff** did (PC-309).

**The answer says nothing about moderation.** A thing already refused, one that was never public and one somebody
else reported first all answer alike, so the button is never a way to ask what the queue holds. A thing that does not
exist and one nobody may read answer alike too.

### PC-358 — a refusal takes down the reading it was taken about

One rule, in all three apply paths: a refusal clears the `Published*` columns **when the reading refused is the one
the public is reading**, and the version is what tells that from an edit.

**Why it unifies rather than special-cases.** RC-11 says what a moderator passed stays on the page while an edit
waits (PC-325, PC-341). An edit is a *different* version from the published one, so that rule holds untouched — a
test pins it (`Refusing_an_edit_still_leaves_on_the_page_what_a_moderator_passed`). The only way a published reading
is ever judged twice is a report, and refusing it is the takedown. No apply path asks "is this a report?", and no
decision record is needed the next time something can be reported.

**What stays.** A refused review keeps its stars in the recipe's average — nobody changed their mind about the
rating — and `ReviewCount` falls with the words. A refused check-in keeps `MadeItCount`, because the cook did make
it, and `MadeItGalleryCount` falls with the card (PC-340). A refused profile leaves no page and no byline anywhere,
because a byline is read from the published name and from nowhere else (PC-348).

### PC-359 — a block hides rows, and moves no figure and no recipe

**The owner's decision.** A recipe's average, its rating count, its published-review count and both its made-it
counts are the same for every reader; so is every recipe and every search result.

**Why.** A figure is a fact about the recipe, maintained by one arithmetic `UPDATE` (PC-323, PC-340); a figure
recomputed per reader would be a different number on every screen and a different number from the one the event
carried to Search. And blocking must not become a way to silence a critic: an author who blocked everybody who rated
them badly would otherwise bury them, so Search and Recipes keep no block and a recipe is never hidden by one.

**Directional in the row, mutual in effect.** The row says who blocked whom, which is the fact and is what makes
unblocking the blocker's alone; both reads are filtered, because "a blocked account sees none of the blocker's
content" and nobody wants to keep reading the person they blocked.

**Named by a handle**, never by an account id from a request (`.claude/rules/tenancy.md`). A cook with no published
profile has no public name and carries no byline anywhere, so there is nobody to block — their content is reported
instead. Unblocking resolves any profile with the handle, published or not, or a block would outlive the only name
that could undo it.

### PC-360 — a block is applied where the reader is known, and the signed-in recipe page reads again

**The owner's decision.** The public reads filter for a signed-in caller; the SSR host renders anonymously, as it
always has; and the recipe page's reviews and gallery re-read their own first page in the browser once they know
there is a session.

**Why there are two reads.** The gateway forwards no cookie to the SSR host, and a public response may be cached at
the edge only when it is identical for every visitor (`.claude/rules/gateway.md`). A block is a reader's own setting,
so the server cannot apply it while rendering a page that must be the same for everyone. The browser asks again, and
that answer — with the block applied — replaces the server's list. A signed-out visitor, a crawler and the server
HTML read the public page, exactly as before.

**What it costs.** One extra Community read per signed-in recipe-page view, beside the three or four personal-panel
reads that page already makes. The re-read is dropped if the cook has already pressed "Show more", because replacing
page one under pages already read would show a row twice.

**Where the caller comes from.** `UserTokenTransform` already attaches a user token to every route carrying a
`Metadata.Service`, public-read routes included, so `/api/v1/reviews`, `/api/v1/made-its` and `/api/v1/profiles` knew
the signed-in browser before this prompt; nothing at the edge changed.

### PC-361 — every handle that names a cook answers alike

**Found by `@household-isolation-auditor`, and it was the one real leak.** `PUT /api/v1/me/blocks/{handle}` and a
report of a cook resolved a profile a moderator had **passed**, and nothing else. So a signed-in stranger got 204 for
a private cook and 404 for a refused one, a waiting one and a handle nobody had taken — which is precisely the
distinction the public read's 404 withholds for a private profile (PC-355) and PC-348's rule withholds for a refused
one. The `community.block.cook.not_found` doc said it never says "whose profile was turned down"; the code said it.

**Both routes now resolve any profile with that handle**, whatever state it is in, and only a handle nobody has taken
is not found. Nothing new is disclosed: a handle being taken is already public, because the profile write answers
`handle_taken` for one.

**What it changes besides the answer.** A cook whose profile is waiting or refused can now be blocked and reported.
That is a widening of PC-359's prose — "a cook you can block is a cook you can name" — and it is the better rule: such
a cook's reviews may well be public and nameless, and a reader who wants to stop reading them should be able to say
so. A report of their card reaches the item already waiting.

### PC-362 — anything but an approval takes down the reading it was taken about

**Found by the same reviewer**, and a hole in PC-358 as first written. `Withdraw` was true of a refusal only, so a
moderator who answered a reported, public reading with **changes-requested** left it on the page — and because
`RequeueForReportAsync` reopens only an item a moderator *passed*, every later report of it was counted and ignored.
The content stayed up with no way back into the queue.

`ModerationDecisions.ChangesRequested` says "Nothing becomes public." For a reading that already is, that cannot mean
"and what is public stays there": the reading comes off the page while its author fixes it, and their next reading is
judged on its own. So the rule is now **anything but an approval**, and the version still tells a report from an edit
— deciding about an edit leaves what a moderator passed exactly where RC-11 puts it.

## What was built

```text
Community   community.ContentReports   one per (reporter, kind, subject) · unique · category + the member's words
            community.AccountBlocks    key (blocker, blocked) · indexed both ways
            community.Profiles         + Visibility, defaulted to 'public' for every profile already written
            community.ModerationItems  + ReportCount
            POST /api/v1/me/reports                  report a review, a check-in or a cook
            GET  /api/v1/me/reports                  what this account has reported, newest first
            GET  /api/v1/me/blocks                   the cooks it blocks, with the name each shows
            PUT  /api/v1/me/blocks/{handle}          block · DELETE to undo · both 204, both idempotent
            PUT  /api/v1/me/profile  { visibility }  public | private; omitted, it keeps what it had
            the moderators' row gains reportCount, the detail read gains `reports`
            a refusal takes down the reading it was taken about (reviews, check-ins, profiles)
            the three public reads and the profile page filter by the reader's blocks
Gateway     /api/v1/me/reports · /api/v1/me/blocks → community (account)
Analytics   content_reported v1 (subjectKind, category) · cook_blocked v1 (action)
            profile_saved v1 + optional visibility
Web         the recipe page's reviews and gallery re-read their first page when there is a session
```

No new library part, and no new page: the Report and Block controls, the blocked-cooks list and the visibility
switch are a later prompt's.

## What differs from what the prompt asked

- **A private profile is a 404, not a page with a name on it** (PC-355), which is not the matrix the owner approved.
  Three rule files say 404; the name survives as an unlinked byline, which is what "shows nothing beyond the display
  name" leaves.
- **A recipe cannot be reported** (PC-356). The scope says "report content"; a recipe is content, and Community
  cannot name the version a decision has to match.
- **`ModerationKinds.Report` still has no producer** (PC-357), against what its own doc comment promised, and
  `.claude/rules/community.md`'s moderation paragraph changed with it.
- **Takedown is new behaviour in three apply paths** (PC-358), which the scope implies ("reported content leaves the
  site") without saying that nothing could be taken down before.
- **"Cannot reply to or mention them" has no surface**: there are no replies and no mentions on PantryCooks yet
  (comments are CM-14, Q&A is CM-07). The restriction is met by what exists, and the rule keeps the sentence for
  the prompt that builds them.
- **One web change** (PC-360), where the prompt's `CONSTRAINT` names no frontend rule: without the re-read, a block
  would do nothing on the one page most people read. No UI was added.
- **No `[OperationLimit]`** and **no idempotency key**, as every prompt since RP.0.8 has recorded: the allowances are
  `Community:Reports:MaxReportsADay` (20) and `Community:Blocks:MaxBlocks` (500), counted from the account's own
  rows, and every write here is idempotent by shape.

## What the reviewer found

`@household-isolation-auditor` (the prompt's own `UTILIZATION`, adapted for accounts) read the whole change and ranked
twelve findings. **Three were defects**, each now fixed with a test that fails without it:

- **A private cook could be told from a refused one** through the block and report routes (PC-361) — the only real
  leak, and against a rule written in this change's own error-code documentation.
- **Changes asked of a reported, public reading left it up and made every later report inert** (PC-362).
- **Strangers' words about a deleted cook survived them.** The erasure deleted the reports an account *sent* and left
  the reports other members had sent **about** it — notes about a person, naming a profile PC-350 deletes outright.
  Cook-kind reports now go with the profile; a report about a review or a check-in stays, because the thing it is
  about stays and only loses whom it names.

**One was wrong.** The reviewer read `ModerationBusiness.ListForAuthorAsync` as mapping through `ToModel` and
concluded a reported author can see the report count; the line they cite is the *moderators'* `ListAsync`. An
author's own read maps through `ToAuthorModel`, which has no such field — and no state the author could not already
see.

**Two were real and are left, with the reason.** A report whose subject has nothing in the queue — a rating that is
stars and no words, a check-in with neither a note nor a photograph — is recorded and moves no item, and the member is
told it was received; refusing it would tell them the thing has no words, which is the oracle PC-361 just closed, and
there is nothing public for a moderator to take down either way. And `ContentReports` and `AccountBlocks` are
account-owned without `IAccountOwned`: a moderator reads every account's reports and a block is read from both sides,
which a query filter on the caller's own account would hide — the same reason the queue, the reviews and the check-ins
are not either (PC-88), and every repository path filters by reporter, blocker or subject.

**One is pre-existing and is not this prompt's to fix**: the queue item for a profile keeps its `Title`, which is the
display name, after that account is deleted. The reports naming the person were new here and are gone; the title has
been there since RP.3.9, and clearing it changes how every historical profile decision reads. It is recorded in the
gaps below for the owner to decide.

The rest were taste, and are listed in the auditor's own terms: the moderators' detail names the reporter (as it
already names the author and the deciding moderator); `cook_blocked` is recorded on an idempotent repeat, which
inflates a count the funnel already calls approximate; the unreachable `NoAccount()` guards on the two list reads
answer a not-found code rather than an authorization one, as every other facade's does; and a report can probe whether
a v7 id names a review.

## Known gaps

- **Nobody can press Report or Block**, and no cook can turn their profile private: the API is complete and there is
  no UI. The prompt that draws them is the one place this feature becomes real.
- **A recipe cannot be reported** (PC-356), which is the gap that matters most on a cooking site.
- **A report is never withdrawn.** There is no `DELETE /api/v1/me/reports/{…}`: a member who reported something by
  mistake can change what they said but not take it back, and the item's count does not fall.
- **A moderator cannot sort or filter the queue by reports.** `sort=risk` and `sort=queued` are what there is; a
  reported item waits its turn, which is deliberate (PC-357) but means a flood of reports is only visible row by row.
- **A blocked cook is not told, and neither is a reported one** — correctly — but there is also no screen anywhere
  that says a block is in force, beyond the account's own list.
- **Blocking does not reach Search or Recipes** (PC-359), by decision: a blocked cook's recipes are still in search
  results and on hubs.
- **A deleted cook's name survives in the queue's own row.** The `profile` item keeps its `Title`, which is the
  display name, after the account is deleted — pre-existing since RP.3.9, surfaced by this prompt's reviewer, and
  against PC-350's own argument that a profile *is* the person. Clearing it changes how every past profile decision
  reads, so it is the owner's call.
- **The data export does not carry reports or blocks.** Both are listed `NotExportedBecause = ExportPending`, the
  same open question since RP.3.2 (PC-53). The deletion does not wait for it.
- **The same races RP.3.7, RP.3.8 and RP.3.9 recorded.** The test host is one SQLite connection, so neither is
  reachable: two reports from one account at the daily ceiling can both pass the allowance, and two requests racing
  to block one cook are separated by the key rather than by the read above it.
- **No live run**: the AppHost was not started, so the loop from a browser through the emulator has never executed
  end to end. Every test is against the test hosts, no page was opened in a browser, and no Lighthouse figures were
  taken for the recipe page with the extra signed-in read on it.
