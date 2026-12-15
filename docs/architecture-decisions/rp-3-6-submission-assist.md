# RP.3.6 — AI help for submissions (AI-04)

A member asks for their own draft to be read over, and gets back proposed tags, proposed readings of the ingredient
lines PantryCooks could not read, and a rough nutrition estimate. Every one of them is a proposal: nothing is on the
recipe until its author accepts it.

This is the second service to ask the AI service for work, and the first to ask for its own account's. It continues
[`rp-3-5-recipe-submission.md`](rp-3-5-recipe-submission.md)'s numbering.

Date: 2026-12-15.

| ID | Decision | Status |
| --- | --- | --- |
| PC-311 | The author asks, from the review step, before sending — not automatically on submit | Decided by the owner |
| PC-312 | The author's own AI allowance pays, not a platform account | Decided by the owner |
| PC-313 | Three capabilities, not one, because one prompt carries one safety class | Decided |
| PC-314 | The nutrition estimate is per ingredient line, and Recipes does every sum | Decided by the owner |
| PC-315 | The line reading proposes the canonical ingredient and nothing else | Decided by the owner |
| PC-316 | Candidates are Recipes' own, and it asks each word of an item as well as the phrase | Decided |
| PC-317 | A proposal hangs off the recipe and is not account-owned; the ask is | Decided |
| PC-318 | Recipes does not ask a question with no content in it, and says why | Decided |
| PC-319 | A proposal is not withdrawn when the draft changes; it says which reading it was made of | Decided |
| PC-320 | A reading is held to the words it was made of, by fingerprint | Decided (the AI-safety review) |
| PC-321 | An account's record of having asked goes with the account | Decided (the isolation audit) |

## The loop, end to end

```text
POST /api/v1/me/submissions/{id}/ai-help      saves the draft, then one Ai.RunAiTask per kind worth asking
   │                                          (author's account; three proposals go to `requested`)
   ▼
ai-requests → the AI service's Worker          a hold against that author's allowance, then one hop:
   │                                           GET /internal/v1/recipes/assist/{id}?account=
   ▼
a model, once, per capability                  held to a closed list it was shown, bounded by its own ceiling
   │
   ▼
Ai.RecipeTagsProposed · Ai.RecipeLineParsesProposed · Ai.RecipeNutritionEstimated
   │                                          (or Ai.AiTaskFailed, which reads as `unavailable` with its reason)
   ▼
recipes.RecipeAiProposals                      stored beside the recipe; nothing of it is on the recipe
   │
   ▼
POST …/ai-help/{kind}/accept                   the author takes it: terms appended, readings confirmed,
                                               the estimate kept. The only write of anything a model proposed.
```

## Decisions

### PC-311 — the author asks, before sending

The prompt says "on submission", and a submitted recipe is not its author's to change: a proposal that arrived at
submit time could not be accepted by the person the prompt says accepts it. The owner chose the reading that makes
both halves true — **the author asks from the guided form's review-and-send step, before sending**, which is "during
the submission flow" rather than "at the instant of submit".

The two rejected alternatives, and why:

- **Automatically, in the submit transaction**, as Community writes its scoring request when it queues an item
  (RP.3.4). Literal to the words, but the author can only act on the answer if moderation later sends the recipe
  back, so most cooks would never see the help at all.
- **Both.** Two request paths, two sets of tests, and a rule for what happens when both fire for one recipe, to buy
  a case the first already covers.

Asking **saves first**. A model must read what the cook actually wrote, not whichever reading the server happened to
be holding, and the flow saves on every move anyway.

### PC-312 — the author's own allowance pays

RP.3.4 metered moderation scoring against a reserved platform account, because a cook's own allowance should not pay
for the platform to police them (PC-294). This is the other case: the help is the cook's, so the cook pays.

It also makes the envelope's cross-owner check live. The run acts for the author's account, so every segment carries
that account's key and a retrieval bug that answered about a neighbour's recipe fails at `Build()`. Under a platform
account every draft would carry the same key and the check would be inert, as it is for moderation scoring — which is
why that capability needs a per-item guard instead.

A second limit sits above the allowance: `Submissions:Assist:MaxAsksADay` (30), counted from the account's own rows.
The AI allowance is what a run is metered against and is never removed; this is what stops one account turning a
guided form into a loop before that allowance notices.

### PC-313 — three capabilities, and that is structural

`PromptEnvelopePolicy.CautionFor` gives one prompt the caution of one safety class (PC-274). These three need three
different ones:

| Kind | Safety class | Why |
|---|---|---|
| `recipe.tags` | `None` | A tag is a shelf. A main ingredient term decides nothing about an allergen or a pantry. |
| `recipe.line-parse` | `DietaryOrAllergen` | The ingredient a line names is what RP.1.9 computes the allergen flags from. |
| `recipe.nutrition` | `NutritionEstimate` | The one class RP.3.3 wrote and nothing used. |

One capability covering all three would have to send a weaker caution than two of its parts call for. Three also
means a schema failure in one does not lose the other two, and each is metered and bounded at what it actually
costs.

### PC-314 — the estimate is per line, and Recipes does the arithmetic

Every prompt's policy segment forbids a model to add figures up or to scale them between serving sizes, and a
nutrition estimate is arithmetic. The owner chose the shape that reconciles them: **the model estimates one
ingredient line at a time and totals nothing**; Recipes sums the known lines and divides by the serving count the
author entered, on every read, storing no total at all — the rule a recipe's total time already follows (PC-122).

`known` is a required field beside the figures rather than a nullable figure, for PC-302's reason: an omitted `kcal`
deserializes to 0 and validates, so a model that forgot the field would have answered "this line contributes
nothing". A line said to be unknown that carries a figure refuses the whole answer. `linesUnknown` travels to the
page beside the totals, so a cook reads "3 of 11 lines could not be read" rather than a figure that looks complete —
missing data shown as missing, never as zero.

The alternative the owner weighed and set aside: **per 100 g of each canonical ingredient**, with Recipes converting
each line's amount to grams through RP.2.2's `MeasureConversion`. Purest — the model would recall reference figures
and do no arithmetic at all — but it answers only for lines with a trusted parse, a known unit and a density, so most
of a cook's first recipe would come back missing.

**There is no public surface.** The accepted estimate is read by its author; the nutrition panel a visitor reads is
RP.10.12's, from the source RP.10.11 chooses. Nothing here puts a model's figure on a recipe page.

### PC-315 — a line reading proposes the ingredient and nothing else

Only the canonical ingredient, chosen from the candidates Recipes offered. Not the amount, the unit or the
preparation: reading a measure is arithmetic, and arithmetic is the deterministic parser's.

Accepting one writes `confirmed` onto the line — **a person's reading**, which is what `confirmed` has always meant
(PC-145) — keeping everything the parser read of the amount and the unit and clearing every reason for doubt. Until
then the line is exactly as the parser left it: `needs-review`, naming no ingredient, untrusted by the public read
and by the allergen tags.

### PC-316 — candidates are Recipes' own, and single words count

Domain code filters and the model ranks (`.claude/rules/ai.md`), so the shortlist is Recipes'
(`Managers/Assist/RecipeAssistRules.cs`): the ingredients whose words include one of the line's forms, best form
first, at most ten.

It asks **each word of the item** as well as the phrase, which the parser deliberately does not. The grammar looks a
phrase up whole and never splits one joining two foods, because a split would be a guess (RP.1.8) — and that is why
the commonest failure, `no-ingredient`, would otherwise have nothing to offer at all: nothing in the line matched
anything. "2 cups organic stone-ground flour" matches nothing whole and "flour" is a candidate a person would
consider. It remains a closed list of Catalog's own active ingredients, in a fixed order, and nobody's answer until a
person gives it.

Its limit is honest and recorded: `IngredientWords.Form` holds whole names and synonyms, so a single-word lookup
only reaches ingredients whose own name is that word. "1 lb chicken thighs" offers nothing, because the catalogue's
entry is "chicken breast" and no row holds "chicken" alone. PantryCooks offers what its own index can find; a model
is never asked to guess past it.

### PC-317 — a proposal is the recipe's, and the ask is the account's

The four proposal tables hang off `Recipe` with no owner key and no query filter, exactly as `RecipeTagOverride`
does. Whose a proposal is, is whose the recipe is, and the author's own routes already resolve a submission inside
its author before reading anything. It also **has** to be writable without a caller: the answers arrive as events,
handled as the service, which an `IAccountOwned` row's write guard refuses (PC-45).

`recipes.RecipeAiRequests` is the exception and is `IAccountOwned`: one append-only row per ask, which is what the
per-account limit counts. A proposal row is *replaced* when the same help is asked for again, so counting proposals
would read a loop on one recipe as a single ask — PC-307's reasoning, which is why `RecipeSubmissions` is a table
too.

An account's deletion needs nothing of its own for the four: a community recipe that was never published goes with
the account outright and takes them with it (PC-308), and one that was once public keeps its page and these rows,
which name nobody. The ask rows go with the account.

### PC-318 — a question with no content in it is not asked

Recipes decides, at the ask, which of the three are worth asking, because Recipes knows the recipe:

| Kind | Not asked when | Recorded as |
|---|---|---|
| `recipe.tags` | the taxonomy projection offers nothing | `recipes.assist.no_terms_offered` |
| `recipe.line-parse` | no line is `needs-review` | `recipes.assist.no_lines_need_reading` |
| `recipe.nutrition` | the author has not said how many it serves | `recipes.assist.servings_missing` |

The proposal reads `unavailable` with that reason and the page prints a sentence saying what to do instead — "Say how
many it serves and we can work out the nutrition" — rather than a blank panel. No allowance is spent, and no model is
asked something with nothing in it.

The AI service refuses the same three cases itself, for the race where the draft changed between the ask and the run
(`RecipeAssistFailures`). Those refusals happen before any provider call, so the hold settles at nought.

### PC-319 — a proposal is not withdrawn when the draft changes

A proposal records the recipe's version it was read at, and the author's read answers `ofCurrentVersion`. It is not
withdrawn — a cook who rewrote a step may still want the tags they were offered — but it is said to be of the reading
it was made from, and a reading of a line whose text has changed since is not confirmable: `stillNeedsReading` is
false and the accept leaves it alone.

The alternative, withdrawing on every save, would make the panel vanish while a cook was still reading it: the flow
saves on every move.

## What was built

**The AI service** — three capabilities on RP.3.3's foundation: `Managers/RecipeAssist/` (a shared prologue, three
handlers, three documents with their validators, three embedded prompt templates), `Gateways/RecipeDraftGateway.cs`,
`AddRecipeAssist`, three entries in `AiDomain.Capabilities`, three kinds in `AiTaskKinds`, three result events in
`RecipeAssistContracts.cs`, and the per-call estimates and output ceilings in both hosts' `appsettings.json`.

**Recipes** — `/api/v1/me/submissions/{id}/ai-help` (read, ask, accept, dismiss), the internal draft read with its
candidates, five tables and one migration, `RecipeAssistBusiness`, its DataLayer and repository, three answer
consumers and one failure consumer, the deterministic candidate finder and the per-serving arithmetic, five entries
on the account-data list, and `recipe_assist_requested` and `recipe_assist_accepted` in the analytics catalogue.

**The AppHost** — `ai-events/recipes`, filtered to the three answers and `Ai.AiTaskFailed`; `(ai, recipes)` in
`internalCalls`; and the Worker's own reference to Recipes, because discovery has to reach the host that calls.

**The web** — the review step gains one `pc-generated` panel: an offer to read the recipe over, the shape of what is
coming while it is read, the three findings as a `pcFacts` list, and Accept / No thanks per part. Two new models, one
decoder and four calls on `SubmissionsApiService`.

## What the reviewers found

`@ai-safety-reviewer` and `@household-isolation-auditor` both ran. **Between them they found one defect that would
have put the wrong ingredient on a cook's recipe, and one that left data behind after a deletion.** Both are fixed,
with a test that fails without the fix.

### The one that mattered: a reading accepted onto words its author had rewritten (PC-320)

`AcceptLinesAsync` checked that the line still existed and that its parse was still `needs-review`. It did not check
that the line still said the words the reading was made of — and a rewritten line is often still `needs-review`, so
every other guard passed. "2 cups flour or oat flour", read as flour, rewritten to "1 cup unsweetened almond milk or
oat milk", accepted: flour confirmed onto the almond-milk line, and RP.1.9 then answers that the recipe contains no
nuts. The accept route's own documentation said this could not happen.

The fix is the one `RecipeTagOverride.LinesFingerprint` already uses for a moderator's permissive override, and for
the same reason — it holds only for the lines it was made against. `ProposedLineIngredientV1` now carries
`RecipeAssistFingerprint.Of` the line's text as the model was shown it, Recipes stores it, `stillNeedsReading` is
false when it no longer matches, and the accept skips such a reading. A hash and not the words: the only question
anybody asks of it is whether they have changed, and a cook's text has no business on the broker.

### And the other: an account's ask history outlived the account (PC-321)

`RecipeAiRequests` was declared `AccountErasure.Delete` and nothing deleted it. The guard,
`AccountDataCoverage`, checks how a table is *listed* and not that a `Delete` entry runs, so the suite was green with
rows of (account, recipe, kind, when) left behind for ever. `StageAssistErasureAsync` now deletes them beside the
submissions, and a test erases an account and counts the rows with the filters off.

### Fixed besides, each with a test or a recorded reason

| What | Why it mattered |
|---|---|
| The ingredient id in an answer was never checked to exist | An id in a message is trusted only because the producer's outbox wrote it, and is still checked (`.claude/rules/messaging.md`). A retired or unknown ingredient is realistic — candidates are filtered to active at ask time, and an answer arrives later — and accepting one would confirm an ingredient PantryCooks no longer offers, into the allergen flags. It is now resolved against the projection, as a proposed tag key already was. |
| A late answer reopened a proposal its author had decided | A re-delivery with a fresh message id, arriving after an accept or a dismiss, set the state back to `ready` and offered a cook a suggestion they had already answered — with a second accept writing it onto the recipe again. An answer is now written only while the proposal is still `requested`, and deciding clears the task id so nothing is expecting one. |
| The line-proposal read joined on the line id alone | A row naming a line of another recipe would have put that author's words in front of this one. Nothing writes such a row, and the database's own foreign key is on the line alone; the join is now on the line **and** its recipe, and an answer naming a line outside the proposal's recipe is not stored. |
| An estimate that read no line gave a total of zero | Zero is a claim that the dish contains nothing, which is the one thing a nutrition figure may not say (`.claude/rules/recipes.md`). It now gives no figure at all, and the page says there was nothing to suggest. |
| `linesUnknown` counted only the lines the model answered about | A recipe longer than `MaxLinesRead`, or with blank lines, had lines in no figure and reported as unknown in none either — a partial total reading as complete. It is now counted against the recipe's own line count. |
| The nutrition prompt did not state the bounds its validator enforces | `.claude/rules/ai.md` says to state every bound in the body. A legitimate 25,000-kcal answer cost a provider call and the request's one correction to be told a rule nobody had mentioned. Both bounds are now rendered from the same constants the validator reads. |
| The tags output ceiling was 600 tokens | The worst legal answer — eight facets at three keys — is close to it, so a sound answer could be cut off, corrected once and then fail. Raised to 1,000. |
| Two comments said what the code does not | "Worth another delivery" described a redelivery that does not happen (the author's panel offers to ask again), and the ask's comment claimed Recipes asks only when it found candidates. Both now say what happens. |
| The ask counted every offered term, not the terms the recipe lacks | A recipe already carrying every term there is was asked about, to be told there was nothing to suggest. It now counts what the AI service will actually offer. |

### Checked and not changed, with the reason

- **Community still receives `Ai.AiTaskFailed` for a draft's help**, carrying the author's account id, because the
  subscription filters on the event type and not the kind. RP.3.4's own consumer documentation predicted exactly
  this — "another capability's failure may be delivered here once one exists" — and Community ignores a kind that is
  not its own and stores nothing. Splitting the failure event is a contract change for a service that already throws
  the message away. Recorded as the cost of the shared lifecycle event rather than fixed here.
- **The internal read takes the account as a query parameter.** It is revalidated — the recipe is resolved inside that
  account and 404s otherwise, and the AI side refuses an answer about a recipe its run's own account did not write —
  which is what `.claude/rules/tenancy.md` requires of an id that arrives in a request. The auditor's suggestion, to
  pass the run's task id instead and derive the author from the proposal, is a better shape and is recorded here as
  the first thing to change if a second service ever needs this read. What it is not is a leak: `/internal/**` is
  404 from the browser and only the one AppHost edge is minted a token.
- **`recipe_assist_*` carries the draft's recipe id.** The same field `recipe_submitted` already carries about the
  same drafts, and Recipes has not declared `ErasesAnalyticsAccounts`, so the rows name no account at all.
- **The ask's limit check is read-then-write**, so two simultaneous asks can both pass. Each writes its own task and
  the first answer is discarded — a cook could spend one extra run of their own allowance by pressing twice. Recorded
  rather than fixed: serialising per account is the prompt that builds `LimitedOperation`'s work.
- **There is no erased-account tombstone check on the ask.** The submission's own create has none either, so adding
  one here alone would be inconsistent; the claim that `CreateAsync` already checks was read and found not to hold.

### One tension the owner may want to revisit

The nutrition estimate is per line, which keeps the model out of the totalling and the scaling. It does not keep the
model out of **converting a measure**: estimating what "2 tbsp of olive oil" contributes means going from a volume to
a mass, and the policy segment every prompt carries tells the model not to convert a unit. The owner chose this shape
over the per-100 g alternative in full knowledge of what that alternative bought, and the alternative's cost was that
most of a cook's first recipe would come back missing. It is recorded here, in those words, because the next person to
read the policy and this prompt together will notice it.

## Verification

Every suite passes: Recipes **909** (up from 876), AI **308** (up from 262, of which 30 are new evaluation
fixtures), Identity 163, Catalog 312, Media 141, Community 70, Search 174 (33 skipped, needing the search engine),
BuildingBlocks 217, Platform 211, and the web's **389 app specs** (up from 383) and 624 library specs, with the page
contract clean, no new exemption and Prettier clean. Recipes' OpenAPI snapshot and the AI service's `events-v1.json`
were regenerated and diffed field by field: nothing removed, nothing changed, only the new paths, schemas and
events. One migration creates the five `recipes.RecipeAi*` tables.

**Not run:** the live AppHost, so the loop from a browser through the real emulator into `ai-requests`, out to a real
model and back as a proposal compiles and has never executed. The pages were never opened in a browser, so the
panel's layout, its waiting state and its focus behaviour are read rather than seen. No real model has answered any
of the three prompts: every test is structural, against fakes, and `Live/LiveGatewayCheck.cs` has no case for these
capabilities — so whether a model declines a headnote that asks it to tag a recipe vegan is a question nobody has
asked yet.
