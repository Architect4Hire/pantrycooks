# RP.3.5 — Recipe submission (CM-01)

A guided form a member writes a recipe in, a draft that saves as they go, a recipe sent for moderation, and a state
its author can see. Recipes owns the submission; Community owns the words a moderator wrote about it.

This is the prompt that gives `Recipes.RecipeSubmitted.v1` a producer. RP.3.2 built the queue and wired the
subscription with nothing travelling on it (PC-255); RP.3.4 scored items nobody could submit. From here a cook can
write a recipe, a moderator reads it, and the decision publishes or hides it through the path RP.3.2 already built.

The owner approved the form's steps and states before implementation and decided four questions (PC-304..PC-310
record them, each where the code they govern lives).

## The loop, end to end

```text
POST /api/v1/me/submissions            a draft, source=community, author=the session's account
   │                                   (slug taken from the title; the author never sees one)
   ▼
PUT  …/{id}   × n                      the guided form saves as the cook writes
   │                                   (a draft only; the server says whether it may still be changed)
   ▼
POST …/{id}/submit                     status → submitted, RecipeSubmitted to the outbox, in one transaction
   │
   ▼
Community's queue                      RP.3.2's intake; RP.3.4 asks a model to read the title
   │
   ▼
Community.ModerationDecided            approved → published · rejected → hidden · changes asked → draft
   │                                   (RP.3.2's consumer, unchanged)
   ▼
GET /api/v1/me/moderation/decisions    the author reads why, in Community's own words
```

## Decisions

### PC-304 — the content rules are one Business's, which two callers use

An editor's save (RP.1.2) and a member's submission write the same recipe: the same title, groups, lines, parses,
steps, references, times, yield, difficulty, taxonomy and pictures. Those rules moved out of `RecipeAdminBusiness`
into `RecipeContentBusiness` (`CheckAsync`), which both call — Business to Business inside one module, which
`.claude/rules/backend.md` allows for a rule one Business owns, and which that file now lists with its reason.

Two copies of the content rules would be two answers to "what may a recipe be", and the second would be the one a
cook's submission was judged by. The extraction is mechanical and the 872 Recipes tests passed unchanged across it,
which is the evidence that the editors' behaviour did not move.

What is **not** shared is whose recipe it is: `RecipeSubmissionBusiness` owns the author's rules — the recipe is the
caller's own and `community`-sourced, only a draft may be written, a picture must be one the caller uploaded, and
sending costs the account's allowance.

### PC-305 — the author reads the state from Recipes and the reason from Community

A decision carries no reason on the wire, deliberately (PC-257): a consumer needs to know what was decided, not why,
and the words stay in Community where a moderator and the author read them. So a submission that was refused has its
**state** in Recipes and its **reason** in Community, and something has to join them.

The owner chose: **Community gains an author's read of its own decisions**,
`GET /api/v1/me/moderation/decisions`, and the page reads both services. Route ownership stays clean — the words
belong to the service that holds them — and neither service calls the other. Community makes no call to read a
recipe (PC-259 unchanged), and Recipes makes none to read the words.

The two rejected alternatives, and why:

- **State only, words later.** `.claude/rules/community.md` says the author's own view of a refused submission
  arrives with this form. Shipping a refusal a cook cannot act on would be shipping half the feature.
- **Recipes hops to Community.** One synchronous hop is allowed, but it would put another service's words on
  Recipes' critical read path and make the submission read fail when Community is slow. The page composing two reads
  degrades better: a reason that has not arrived is simply absent, and every recipe and its state still show.

The author's model is not the moderators'. It carries no moderator — the platform decided, and a person is not
answerable to the author of what they refused — and no model's score, because what a model read in an item is advice
to a moderator, not a report to the author.

### PC-306 — a submission's slug is the server's, and a draft's is not kept

The author is given no slug field at all. A recipe's slug is taken from its title, and while the recipe has never
been published it follows the title on every save.

This is the one exception to RC-01's rule that a slug is never generated with a numeric suffix to dodge a collision
(`RecipeSlugs`' own remark now records it, read the other way round): an editor who is refused a taken slug has an
error they can act on, and a member has no field to act in — and two cooks both writing "Banana bread" must both be
able to write it. The server takes the first free slug from the title, the root and then the root with a number, up
to fifty, and past that a suffix nobody will guess.

**The slug a draft leaves behind is deleted, not retired.** `RenameAsync` keeps a retired slug redirecting for good
because a link someone wrote down must keep working; nothing could ever have linked to a draft, which was never
reachable. So uniqueness stays over the rows that exist, and an abandoned draft title becomes available again rather
than being spent for ever. The flag is explicit (`keepFormerSlug`) and the editors' routes pass true: this is the
submission path's behaviour and nothing else's.

The author is not shown the slug until the recipe has a public page. `publishedSlug` is null for every other state —
a draft's slug is the server's own working name and is of no use to its author.

### PC-307 — the per-account rate limit is counted from the account's own rows

The restriction says submissions are rate-limited per account, and `LimitedOperation` still does not exist, as every
prompt since RP.0.8 has recorded. The owner chose the AI service's shape: **count from rows**.

- How many drafts the account has in hand: a count of its own `community` recipes that are `draft` and never
  published, against `Submissions:MaxOpenDrafts` (20).
- How many it has sent in a rolling day: a count of its own `recipes.RecipeSubmissions` rows since then, against
  `Submissions:MaxSubmissionsADay` (10).

Both are refused with `recipes.submission.allowance.exhausted`, a 429 carrying the caller's own figures and nobody
else's, and both are answered on the author's own list so the page can say what is left before a cook types a recipe
out. The numbers are configuration; there is no literal at a call site. The gateway's `account` policy still bounds
the routes at the edge.

`recipes.RecipeSubmissions` is a new table and is why: a recipe sent, returned and sent again reaches the queue
twice and is **one** row in `Recipes`, so counting recipes would undercount. One row per send, append-only, with the
version it was sent at. It is `IAccountOwned` — the third filtered table in the `recipes` schema, after the recipe
box's two.

### PC-308 — an account's deletion takes its unpublished drafts, and keeps what was published

`.claude/rules/tenancy.md` calls a draft and a submission account-owned until moderation publishes them, and
`RecipesAccountData` recorded this as CM-01's to settle. Settled here:

- A community recipe that was **never** published goes with the account outright, with every record of its having
  been sent. A draft whose author is gone is a recipe nobody can read, send or publish.
- One that was **once** public stays and loses its byline, as every published recipe does (PC-137): the page and
  moderation's record of it outlive the person.

The condition is `PublishedAt is null`, not the state, so a community recipe that was published and later hidden by
moderation is kept.

The owner also settled RP.3.4's open question in the same breath: **Community's queue keeps the title it was given
and clears the actor**. The queue row is the record of what moderation did and outlives the people in it, exactly as
the recipe keeps its title and loses its byline; a moderator can still tell one decision from the next.

### PC-309 — an author's own write records nothing in the admin audit log

The admin audit log is for what staff did, and every action it declares names the platform role it was taken in
(RP.3.1, AD-09). A cook writing their own recipe holds none of those roles, so `IRecipeDataLayer.CreateAsync` and
`SaveAsync` now take a nullable draft and the submission path passes null.

This is not an omission to come back to. Recording a cook's own save as `recipes.recipe.saved` under an editor's
role would make the log say a thing that is not true, and the log's own guard would refuse it.

What **is** recorded is the state change moderation makes: `recipes.recipe.moderation-published` and its two
siblings, written by RP.3.2's consumer as the service, unchanged by this prompt.

### PC-310 — a member shows their own photographs and nobody else's

The content rules refuse a picture Media has not finished and one uploaded for something else. The submission adds a
third check the editors' routes do not have: the picture's uploader must be the caller.

Without it, a member could name any ready recipe photograph by its id — a stranger's picture, and the credit they
asked for, on this recipe. The refusal is the same whether the picture is someone else's or was never there
(`recipes.recipe.picture_not_ready.conflict`), because a route that told those apart would say whose pictures exist.

The editors' routes stay as they were: the editorial desk shares its photographs, and holding a staff editor to the
uploader of each would make an editorial recipe unmaintainable.

## What was built

**Recipes** — `/api/v1/me/submissions`: list (paged, with the allowance), create, read, save, submit, and a parse
preview that writes nothing. One new table (`RecipeSubmissions`), one migration, one new Business
(`RecipeSubmissionBusiness`) and one extracted one (`RecipeContentBusiness`), the author reads on the repository and
the DataLayer, the submit's transaction, the erasure's new clause, and `recipe_submitted` in the analytics
catalogue.

**Community** — `GET /api/v1/me/moderation/decisions`: the author's own decisions, newest in the queue first, each
with every decision ever taken on its subject. No new table; the rows are RP.3.2's, read by the author key.

**The web** — two pages under `/app/submit`: a library of the account's own recipes, and the guided form as the
repository's first **flow** page. Six steps — the recipe, ingredients (with the parse preview beside each line),
method, photos, tags, review and send — the progress over a stepper, one `wide` topic card a step, and a footer of
Back, Continue and Save and exit. A draft saves on every Continue, so the flow is left and picked up by its own
path. Two new typed services (`SubmissionsApiService`, `MediaApiService`) and a taxonomy read on the existing
Catalog service.

## What the reviewers found

`@design-review` and `@api-contract-checker` both ran. **Twenty-two findings between them; every one that was a
defect is fixed**, and the rest are recorded below with the reason.

The one that mattered most was the api-contract reviewer's first: **the web model could not decode any recipe that
carried a taxonomy term.** The server sends `retired` on an editors' term (`AdminRecipeTermServiceModel`) and the
decoder required `offered`, so `decodeSubmission` answered null and the form would have opened empty on a draft its
author had already written and tagged. No test caught it, because every fixture used empty facets. The decoder now
reads `retired`, a spec opens a tagged draft and reads the term back off the tags step, and an API test pins the
field's name on the wire.

Fixed besides, each with a test or a recorded reason:

| What | Why it mattered |
|---|---|
| The measured batch was dropped and every save cleared it | A `PUT` clears what it omits. The form never asks for "2 loaves", so a batch another client set — the v1 apps are exactly the case the contract exists for — was destroyed by the next web save. The page now carries the server's own figures back unchanged. |
| The draft cap was an `.exhausted` 429 | A draft only leaves the count by being sent, so `later` was telling a cook to wait for something that never happens. It is now `recipes.submission.drafts.unprocessable`, a 422 with no retry advice, whose words say to finish or send one. |
| `resetsAt` was a day from now | The window rolls, so the count falls a day after the **oldest send still in it**. A day from now was a figure that was never true. It is also null where nothing has been sent, rather than a time that means nothing. |
| A lost slug race read as a stale copy | "This recipe changed somewhere else first" is untrue when the server's own guess collided. `recipes.submission.slug_race.conflict`, classified `same`, says what happened and that sending again works. |
| The author's list paged by `UpdatedAt` | A draft its author edited while reading page two jumped to the top, behind the cursor, and was never answered. The cursor is now `CreatedAt`, which does not move, and a test edits a draft between two pages and proves the third still arrives. |
| The preview reused a saved line's parse shape | It always answered a null `parsedAt`, which would teach a client the field is sometimes absent on a saved line too. The preview has its own shape, on the wire and in the browser. |
| No focus moved when the step changed | The cook was left on a button under new content with nothing announced. Focus now goes to the card's heading on every move, and a spec checks it. |
| Back threw away what was typed | The lede promises a draft that saves as the cook goes, and Back is going. It saves first. |
| One step's refusal held up another | A refusal about a cook time kept Continue greyed on the ingredients step, where there is no cook time to fix. Each step now shows and is held to its own fields — and Continue is held only to what the **page** works out, never to the server's own refusals, because saving again is what clears those and Continue is what saves. |
| Continue said what was missing and went nowhere | It now reveals the field, going to the step that owns it first. |
| The stepper offered earlier steps as buttons | Only a guided workflow run does that; the other flows keep a read-out. |
| A bare `input[type=checkbox]` in the method step | `pc-checkbox` exists and says to use it. |
| `pc-form-section` hard-coded `<h2>` | Inside a flow card, itself an `h2`, every section repeated the level. The library gained `headingLevel`, as `pc-topic-card` already had. |
| The facet's visible name was a `<p>` of the feature's own | The library gained `legend` on `pc-choice-group`, so no feature draws a group's label. |
| The tags step had no loading, empty or error state | A failed taxonomy read left it blank and silent. |
| Ingredients were a numbered list | The method is the numbered one. |
| "Remove this step" was spoken as "Remove step 3" | WCAG 2.5.3: the spoken name must contain the visible words. |
| Two live regions in the loading branch; "of 6" hard-coded; `1fr` in the grid; the card actions all named "Read it" | Each small, each fixed. |

**Not changed, with the reason:**

- **No start or finish card** (design, item 9). The flow resumes at its first step with everything already in it, and
  the page head's status pill says where the recipe stands; a card saying the same would say it twice. After sending,
  the review step stays with a notice above it. Recorded in `DESIGN-SYSTEM.md` beside the flow's own description.
- **No leave guard on navigating away** (design, item 2). Back, Continue and Save and exit all save; a cook who
  closes the tab mid-step loses that step's typing. `ConfirmService`, which `DESIGN-SYSTEM.md` names for the "are you
  sure" this needs, does not exist in this repository yet. Recorded rather than half-built.
- **No idempotency key** (api, item 6). `submit` is idempotent by state — sending a recipe already with the
  moderators changes nothing — so a lost answer costs nothing. `create` is not: a retry whose answer was lost starts
  a second draft, which the author sees and which counts against their limit. `IdempotentCommandExecutor` exists and
  no service uses it; the prompt that builds `LimitedOperation` wires both. Said on the route.
- **The two services answer a missing session differently** (api, item 3): Recipes 404s, Community answers an empty
  page. Both routes are authenticated, so neither is reachable; they differ because what they are asked for differs —
  a submission either is this account's or is not, and a page of decisions is a list that may be empty. Said in the
  facade.
- **`not_editable` advises `reread` for every state**, including `published`, where no re-read changes the answer
  (api, item 5). Expressing that needs a code per state; one code whose advice fits the common case — a recipe sent
  back to its author, which a re-read is how the page learns about — is the better trade until RC-11 lands.
- **The parse read-out and the picture tiles stay private to the feature** (design, items 15 and 16). No library part
  fits either, and the parse is recipe domain. A picture tile with a caption and actions is a recorded library gap.

## What differs from what the prompt asked

Each is recorded rather than quietly dropped.

- **One group of ingredients and one of the method.** The schema has groups and the editors' routes write several
  (RC-03); the guided form writes into the first of each and names none. A cook's first recipe is a list of
  ingredients and a list of steps, and asking them to divide it into named parts before they have written it is a
  step in the way. A later prompt can let the form name groups without a schema change, because the schema already
  has them.
- **No photograph on a step.** The schema has one and the editors' save writes it (PC-119); the form's photos step
  writes the recipe's own picture and its gallery, and nothing per step. The same reasoning, and the same cost: a
  field, not a shape.
- **Nothing starts the parse review queue.** A line the parser was unsure of is marked `needs-review` and shown to
  its author as "We will check this one"; the editors' review queue (RP.1.8) is where a person settles it, and this
  prompt adds no path from a submission into it.
- **A draft cannot be deleted.** There is no `DELETE`. An account's deletion takes its drafts (PC-308), and a cook
  who has started twenty recipes is told to finish or send one; a route that throws a draft away is a confirmation
  flow this prompt did not build.
- **AI proposes nothing.** Tags, parses and a nutrition estimate on submission are RP.3.6's (AI-04).

## Verification

Every suite passes: Recipes **876** (up from 844), Community **70** (up from 63), Identity 163, Catalog 312,
Search 141 (33 skipped, needing the search engine), Media 141, AI 262 (1 skipped), BuildingBlocks 217, Platform 211,
and the web's **383 app specs** and 624 library specs, with the page contract clean and no new exemption. Both
services' OpenAPI snapshots were regenerated and diffed field by field: nothing removed, nothing changed, only the
new paths and schemas. One migration creates `recipes.RecipeSubmissions`.

**Not run:** the live AppHost, so the submission's own journey — a recipe written in a browser, through the real
emulator, into the queue and back out as a published page — compiles and has never executed. The pages were never
opened in a browser, so the flow's layout, its focus behaviour between steps and the photo upload against real
Media are read rather than seen. `ModerationJourneyTests` still has no producer of its own in the end-to-end
project; wiring it to this route is the first thing to do when an AppHost run is on the table.
