# Recipe Domain

A published `Recipe` is public content with an author, owned by the **Recipes** service. The recipe library is the product's core asset, so its data is
structured, traceable and stable.

## Sources and states

- `Source`: `Community`, `Editorial`, `PantryPress` (syndicated), `CreatorPantry` (published from it), `Imported`
  (private URL import), `AiAdapted` (private variant). Imported and AI-adapted recipes are account-owned and never
  public, indexed or searchable by others: every public read and every staff read filters them out (RP.1.7,
  `rp-1-7-recipe-provenance.md`, PC-136). The editors' publish publishes editorial recipes only; community and
  syndicated recipes become public through moderation, never on an editor's say-so. A recipe's source is set by the route that creates it and never
  changes; its author is the account of the session that created it, never a request field (PC-134, PC-135).
- State: `Draft → Submitted → InReview → Published → Hidden | Retired`. Recipes publishes `RecipeSubmitted`; it moves
  the recipe to `Published` or `Hidden` only on Community's `ModerationDecided`, and to `Retired` on an editor's
  command. Every transition is audited and published as an event (`RecipeVersionPublished`, `RecipeHidden`), which
  Search, Household and Community consume. RP.3.2 built that consumer (`rp-3-2-moderation-queue.md`): an approval
  publishes a submitted recipe, a refusal hides it — publishing `RecipeHidden`, which takes it out of Search's index,
  the hubs and the home feed — and changes asked for send it back to its author as a draft (PC-261, PC-262). A
  decision names the version it was made about, and a recipe that has moved on since is left alone (PC-263). A
  member sends their own recipe at `POST /api/v1/me/submissions/{id}/submit` (RP.3.5, CM-01,
  `rp-3-5-recipe-submission.md`), which moves it to `Submitted` and writes `RecipeSubmitted` in the same
  transaction; only a draft is sent, and sending one that is already with the moderators changes nothing and makes
  no second queue row. **Not yet true:** `InReview` is still unreached, because RP.3.2's queue claims nothing, and
  no route retires a recipe.
- `TestKitchen` status is **Editorial's** (ED-01, RP.4.2, `rp-4-2-test-kitchen.md`): the test kitchen records a
  verdict on the editorial desk — a date and its notes, keyed by the recipe — and Recipes stores the mark, the date
  and the notes on `Editorial.RecipeTested`, which is the only thing that sets them. RP.1.7's interim route is
  retired (PC-138, PC-374), and the `TestKitchen` role still reads the editors' recipe routes, because the recipe a
  tester is about to cook is read there. Only editorial recipes are ever tested, which Editorial refuses to a
  tester's face and Recipes checks again when the verdict arrives (PC-370). A verdict carries a **revision**, and a
  verdict no newer than the one in effect writes nothing, so a withdrawal and a fresh test delivered out of order
  cannot leave a badge where the kitchen has not put it (PC-372). The notes are **public, on the recipe's page**,
  drawn only where the mark is, and are cooking advice: never a claim about safety, a diet or an allergen (PC-373).
  Applying a verdict restages the recipe's publication, so Search's card carries the badge the page carries; the
  notes do not travel on that event, having no consumer.
- An author's account deletion keeps every recipe they wrote and clears its author, so it shows no byline
  (`AccountErasure.Anonymize`, PC-137) — with one exception, settled by RP.3.5: a **community** recipe that was
  never published goes with the account outright, and so does every record of its having been sent, because a draft
  and a submission are account-owned until moderation publishes them and a draft whose author is gone is a recipe
  nobody can read, send or publish (PC-308). The condition is that it was never public, not the state it is in, so
  one published and later hidden is kept.
- A published version is immutable. An edit creates a new version that is reviewed before it replaces the published
  one; the published page stays stable meanwhile (RC-11). **Not yet true:** RC-11's versioning is RP.10.13's, and
  until it lands the editors' route edits a published recipe in place and the page changes at once — the owner's
  decision for RP.1.2, because there is no review queue to send an edit to and refusing the edit would leave MVP
  with no way to correct a published page (`rp-1-2-recipe-core.md`, PC-108). A rename is unaffected: a slug is
  expected to change and keeps a redirect.
- Syndicated recipes keep the source's canonical URL and attribution.

## Model principles

- Preserve the author's entered titles, ingredient lines, steps and notes; parsed structure enriches them, it never
  replaces the display text.
- An ingredient line stores quantity (rational-friendly), unit id, canonical ingredient id, preparation note, optional
  flag, group and the original text, plus parse confidence. A low-confidence parse is confirmed by a person.
- Ingredient groups and step groups are opt-in **to the editor**, not to the schema: every recipe has at least one
  group of each kind, unnamed until someone names it, so every line and step has exactly one group to belong to
  (RP.1.3, `rp-1-3-recipe-groups.md`, PC-109). A recipe with one group shows no heading, named or not, and the
  server decides that — the public read carries the `heading` to draw, or null, and the page computes nothing
  (PC-111). A group's id is stable: a rename, a reorder and a neighbour's deletion all leave it alone, and so is a
  line's and a step's, through a reorder and a move to another group (PC-110).
- The editors' `PUT` replaces, with three documented exceptions, each because what an omission destroys cannot be
  put back: an omitted `slug` keeps the current one, and an omitted `ingredientGroups` or `stepGroups` leaves the
  recipe's grouping, lines and steps exactly as they are. An explicit empty list is what clears them, back to one
  unnamed empty group (RP.1.4, `rp-1-4-recipe-steps.md`, PC-116, replacing RP.1.3's PC-113).
- Steps have stable ids, explicit order, optional photo, optional timer and references to the lines they use
  (RP.1.4, `rp-1-4-recipe-steps.md`). A step's `Position` is within its step group; the **number a cook reads runs
  1..n across the whole method**, through every heading, and is computed by the server on the way out and stored
  nowhere (PC-117). A timer is seconds, one second to twenty-four hours; a longer rest is prose in the step's text.
  A step's photograph is a Media asset id held to the same pipeline as the recipe's hero picture, and an account's
  erasure takes it off the step (PC-119).
- An ingredient line is a row from RP.1.4, carrying the author's text, its group and its position, and RP.1.8's parse
  beside the text (RC-02, `rp-1-8-ingredient-parser.md`): the family schema's ingredient line — an exact rational
  amount, a range or to taste; Catalog's unit key and the author's unit word; Catalog's ingredient id; the item as
  named; the preparation; the optional flag — with a confidence, its reasons and the parser's version (PC-142). The
  parser is deterministic and never guesses (PC-143): an unknown ingredient is unknown, two ingredients joined by
  "and"/"or" are never chosen between, and describing words set aside to find a match are a closed list with no food
  in it. A parse at 80 or more is `parsed`; below it, `needs-review`, in the editors' review queue (PC-144). A
  person's reading is `confirmed` and is kept until the line's text changes; every other line is parsed again on each
  save that writes it, and an hourly sweep parses again every line not yet settled. A visitor sees a line's structure only when it is parsed or confirmed (PC-145). Matching reads
  Recipes' projection of Catalog's ingredients, never Catalog itself (PC-141). A step references a line by id. A reference to a line a save
  **removes** is dropped and the answer's `warnings` say so; one naming a line the recipe never had is refused. The
  reference table's line-side foreign key cascades, so a reference can never outlive its line (PC-118). A step
  cannot reference a line created in the same request, because that line has no id yet (PC-120).
- Times: prep, cook and rest are entered, each a whole number of minutes from 0 to 43,200, where 0 is an answer and
  null is not; total is computed, never entered. Total is the sum of the parts entered, null when none is, worked
  out on every read and stored nowhere; a request that sends one is refused (RP.1.5, `rp-1-5-recipe-times.md`,
  PC-122, PC-123).
- Yield keeps the author's wording, the measured batch and the serving count separately. Servings are a whole number
  from 1 to 1,000. The measured batch is an amount or a range — never to taste — with a Catalog unit key or the
  author's word for what is counted ("2 loaves"), landed with RP.1.8's quantity type (PC-124, PC-147). The bounds are
  the family schema's, and a test holds them to it (PC-121).
- Difficulty is `easy`, `medium` or `hard` (PC-125).
- Taxonomy (cuisine, course, meal type, occasion, season, main ingredient, technique, equipment) comes from managed
  terms only; no free-text tags. The terms are **Catalog's**, and its editors change them there (RP.4.5); Recipes keeps a
  projection of them from `Catalog.TaxonomyTermChanged.v1`, backfilled from Catalog's internal read each time it
  starts, and stores a recipe's terms as Catalog's term ids in its editor's order (RP.1.6,
  `rp-1-6-recipe-taxonomy.md`, PC-127, PC-129, PC-130). An editor names a term by its key, at most ten to a facet. A
  save replaces the terms; a retired term the recipe already has may be kept, never added, and a visitor is never
  shown one (PC-131, PC-132). A main ingredient is a label to browse by, never a canonical ingredient: nothing about
  allergens or a pantry is decided from it.
- A term **merged** into another names its survivor on the event, and `TaxonomyMergeSweep` moves every recipe that names
  it, in any state, to the survivor — once, in the earlier place — and publishes the public ones again (RP.4.5,
  `rp-4-5-taxonomy-manager.md`, PC-392). The recipes that still name a merged term are the whole of the work: there is
  no queue to lose. A save that sends a merged key is written with the survivor, so no form can put the old term back.
  The editor's version of a recipe is not moved by it.
- Slugs are unique and stable; a rename keeps the old slug as a redirect. Every slug a recipe has ever had is a row
  (`RecipeSlugs`), uniqueness is over all of them, and a read by a retired slug answers the recipe with
  `redirectedFromSlug` set, which is what the page turns into a 301 (RP.1.2, `rp-1-2-recipe-core.md`, PC-98, PC-99).
  An **editor** chooses a slug and is refused a taken one. A **member's submission** has no slug field at all: the
  server takes the first free slug from the title — the root, then the root and a number — and while the recipe has
  never been published the slug follows the title, the one it leaves behind being **deleted rather than retired**,
  because nothing could ever have linked to a draft (RP.3.5, PC-306). The author is shown no slug until the recipe
  has a public page.
- A picture or a video on a recipe is a **Media asset id** and never a URL. A recipe may name only an asset Media has
  published as ready, which Recipes knows from `Media.MediaReady` into its own projection (PC-100); there is no byte
  of an image and no URL column in the `recipes` schema.

## Scaling and conversion

- Domain code performs arithmetic with rational-friendly values and one versioned rounding table, so web, SSR and apps
  agree. Countable items never become fractions below a sensible minimum ("0.33 eggs" is a defect). The table is
  `KitchenRounding` (`kitchen-v2` since RP.2.2, PC-237), named on every scaled read; a change to a figure is a new
  version, and `Scaling/Fixtures/seed-recipes-scaled.json` shows what it moved (RP.2.1, `rp-2-1-scale-servings.md`,
  PC-227). It lives, with the exact fractions, the unit sizes and the count wording, in the building block
  `PantryCooks.BuildingBlocks.Kitchen`, because a shopping list adds amounts up with the same table (RP.5.3, PC-421);
  what is about a recipe — densities, how an ingredient is measured, which lines may be scaled — stays in Recipes.
- A scaled read is the public read with `?servings=` (1–100): each line carries `scaled`, the measure it begins with
  rewritten and the rest of the author's words kept; its `text` and `structure` stay as written, and so do the method,
  the times and the yield (PC-229, PC-231). Only a trusted line is scaled (PC-145); a line with an amount left alone
  is `not-scaled` and the page says so (PC-228). Counts are halves below three, never below ½, and a recipe with no
  serving count is not scaled (PC-226). A scaled read is not a view (PC-232).
- Unit conversion distinguishes mass, volume, count and temperature; volume↔weight uses the ingredient's density and
  an ingredient with none keeps its unit and says so. The rules are `Managers/Scaling/MeasureConversion` (`units-v1`,
  RP.2.2, `rp-2-2-units.md`, PC-234), on the public read's `?units=us|metric`: exact NIST factors, a density as Catalog's
  editor entered it, rounded once by the rounding table. Catalog answers how a recipe measures each ingredient —
  weighed, by volume, poured, or unanswered (PC-235) — which decides grams or millilitres in metric, and cups or a
  weight in US units; Recipes projects it with the density (PC-236). Spoons stay spoons in metric. Temperatures and
  the method are not converted.
- "To taste", package sizes and pan constraints are review flags, not scaled numbers.

## Diet, allergens, nutrition

- Diet tags and allergen flags are computed from canonical ingredients on every read and stored nowhere, so an edit, a
  confirmed parse or a Catalog answer that changes shows on the next read (RP.1.9, `rp-1-9-diet-allergen-tags.md`,
  PC-149). The facts are Catalog's, per ingredient: its nine allergen answers and its vegetarian, vegan and gluten-free
  answers; dairy-free is the milk allergen's answer (PC-153). Low-carb and high-protein are not confirmed until
  nutrition per serving exists (PC-150).
- A line is known for a tag only when its parse is trusted, it names a canonical ingredient, and Catalog has answered
  for that ingredient. Anything else — an unparsed or waiting line, a line confirmed as naming no ingredient, an
  unanswered ingredient — makes the recipe **not confirmed** for that tag, never "free of" or "suitable"; a recipe with
  no lines is not confirmed for anything. Excluding an allergen in search also excludes not-confirmed recipes.
- The tags in effect travel on `RecipeVersionPublished` as optional `dietTags`/`allergenTags` (RP.1.16, PC-196),
  computed by the same code the public page uses, so the event never says more than the page. Because they are
  computed and stored nowhere, **three** things publish a recipe again: a change to its lines, parses or publication;
  a moderator setting or clearing an override; and a Catalog answer that moves — the last through
  `recipes.RecipeTagRefreshes`, written in the projection's own transaction and worked through by
  `TagRefreshSweep` a page of recipes at a time (PC-197). A consumer that went on saying a recipe is free of an
  allergen after Catalog said otherwise is the staleness these exist to prevent.
- A moderator override carries a reason and is recorded, append-only, with who and when (PC-151, PC-152). The
  record is the **admin audit log's** since RP.3.1, which took RP.1.9's interim rows over (PC-253); the recipe's own
  `GET /api/v1/admin/recipes/{id}/tags/audit` answers the same shape out of it. An override
  that tells a cook they may go ahead — free of an allergen, suited to a diet — is refused over what the ingredients
  are known to contain or not to suit, and over a diet the allergens contradict; it holds only for the lines and the
  Catalog answers it was made against and lapses when either changes. A cautious one holds until cleared. Dairy-free
  is never overridden: it follows milk.
- Nutrition records its method and source and is labeled estimated; missing data is shown as missing, never as zero.
- No health or medical claim in any label.

## A member's own submissions

A member writes a recipe behind `/api/v1/me/submissions` (CM-01, RP.3.5, `rp-3-5-recipe-submission.md`): a draft
that saves as they go, sent for moderation, and a state its author can see. The author is the session's account and
the source is `community`; neither is ever a request field (PC-134, PC-135), which is what makes "nothing public
before moderation" a property of the route rather than a rule to remember — there is no operation on it that writes
`published`.

- What a recipe may **be** is `RecipeContentBusiness`, which the editors' save uses too: one answer to that
  question, not one per route (PC-304, `.claude/rules/backend.md`). What is the submission's own is whose recipe it
  is, which states its author may still change it in, and what sending it costs.
- Only a **draft** is written. A recipe with the moderators, one that is public and one that was refused each
  answer `recipes.submission.not_editable.conflict`; an edit to a published recipe is a new version for review and
  waits for RP.10.13 (RC-11). The server answers `editable`, so no page reasons about states.
- A recipe with **no ingredient lines, or no steps**, is not sent: there would be nothing for a moderator to judge
  (`recipes.submission.incomplete.unprocessable`, said under the part that is short).
- The **rate limit** is counted from the account's own rows (PC-307): how many drafts it has in hand, and how many
  it has sent in a rolling day, both against `Submissions:*` in configuration and both answered on the author's own
  list. `recipes.RecipeSubmissions` is one append-only row per send, because a recipe returned and sent again
  reaches the queue twice and is one row in `Recipes`.
- A member shows **their own photographs**: the uploader of every picture a submission names must be the caller,
  refused with the same words as a picture that was never there (PC-310). The editorial desk's routes are not held
  to this.
- A **parse preview** (`POST /api/v1/me/submissions/ingredient-lines/preview`) reads lines as they are typed and
  writes nothing: the same deterministic parser a save runs, against the same projection, so the preview is what the
  save will store rather than a second opinion.
- An author's own write records **nothing** in the admin audit log: that log is what staff did, and every action it
  declares names the platform role it was taken in (PC-309). Moderation's own transition is recorded, as RP.3.2
  records it.
- **Why** a submission was refused is Community's, not Recipes': the decision event carries no reason (PC-257), and
  the author reads the words at `GET /api/v1/me/moderation/decisions` (PC-305, `.claude/rules/community.md`).
  Neither service calls the other; the author's page reads both.
- **AI reads a draft over when its author asks, and proposes** (AI-04, RP.3.6,
  `rp-3-6-submission-assist.md`): taxonomy terms, which canonical ingredient each `needs-review` line names, and
  what each line contributes. `POST /api/v1/me/submissions/{id}/ai-help` saves the draft and writes one
  `Ai.RunAiTask` per kind worth asking about, metered against **that author's own** allowance (PC-312), and the
  answers land in `recipes.RecipeAiProposals` beside the recipe. **Nothing is on the recipe**: the one write is the
  author's own accept, which appends the terms and confirms the readings — a person's reading, which is what
  `confirmed` means (PC-145, PC-315) — and only onto a line that still says the words the reading was made of, which
  a fingerprint on the proposal holds it to, as a moderator's permissive tag override is held to the lines it was made
  against (PC-320). A kind with no question in it is not asked at all and says why instead of
  showing a blank (PC-318), and a proposal records the version it was read at rather than being withdrawn when the
  draft moves (PC-319). The nutrition estimate is **per line**, summed and divided by the serving count by Recipes,
  with the lines it could not read counted beside the figures and never as zero (PC-314); it has no public surface,
  which is RP.10.12's.

## The recipe box

An account's recipe box is account-owned data in the **Recipes** service (`.claude/rules/tenancy.md`, "Data zones"),
behind `/api/v1/me/recipe-box` and a global query filter on the session's account (RP.1.19,
`rp-1-19-recipe-box.md`, BR-03). It is the first filtered zone in the `recipes` schema, so the context takes
`ICurrentCaller` and refuses a write for any other account, as `IdentityDbContext` does (PC-45).

- A save is one row per account per recipe, which is what makes saving idempotent in the database and not only in
  the code above it. Only a recipe the caller could read may be saved: a draft, a hidden or retired recipe, an
  account's private copy and a recipe that does not exist all answer `recipes.recipe.not_found` (PC-217).
- A save remembers the recipe's title as it was when it was saved, and that title is read **only** when the recipe
  can no longer be read: a recipe taken down stays in the box as "no longer available", with no link and no
  picture, because an entry its owner cannot name is a row they cannot tell from the next one (PC-218). The
  remembered title is never refreshed from a recipe the account may not read, and never shown to anyone else.
- The private note is the save's, one per saved recipe, so unsaving takes the note with it — and every screen that
  offers the removal says so first (PC-219). A note is written from the version it was read at, and that version is
  the note's alone: a move does not spend it (PC-225).
- Folders are shelves and nothing else. Deleting one never deletes a save: its saves become unsorted, which the
  database does, so tidying up cannot lose a recipe or a note (PC-220). A folder's name is unique per account
  ignoring case.
- A page of cards asks once which of the recipes on it this account has saved; the toggle's state is the server's
  answer and is never assumed and then corrected. Nothing of the box is in a public page's server HTML, and nothing
  of it is cached at a shared layer.

## Community data on a recipe

Ratings, reviews, tweaks, made-its, Q&A and photos reference the recipe and the version they were written against;
see `.claude/rules/community.md`. Aggregates (average rating, made-it count) are maintained incrementally and
reconciled by a job — a rating's are Community's own count and sum, divided into an average in one place (RP.3.7,
PC-323), and a recipe's made-it count and gallery count are columns on the same row (RP.3.8, PC-340), all four
reconciled by one nightly pass (PC-324). Recipes holds none of them: the recipe page reads a recipe's figures from
Community when it renders, and Search draws every card's stars from `Community.RecipeRatingChanged`. What Recipes
owes Community is its publications — Community keeps a copy of them, so a rating and a check-in are only ever written
for a recipe that is public (PC-327).
