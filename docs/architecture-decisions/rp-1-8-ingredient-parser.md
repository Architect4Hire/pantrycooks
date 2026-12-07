# RP.1.8 Ingredient Line Parser Decisions

Decisions taken while parsing a recipe's ingredient lines into quantity, unit, canonical ingredient, preparation and
optional flag, with a confidence score that sends an uncertain line to a person (RP.1.8, RC-02). They continue the
numbering of [`rp-1-7-recipe-provenance.md`](rp-1-7-recipe-provenance.md). The owner approved the grammar, the
confidence rule, the storage and routes and the cross-service contract before implementation, and chose on four
questions: where the fixture's real lines come from, whether the measured batch PC-124 deferred lands here, whether a
recipe with lines awaiting review may be published, and whether the change may touch Catalog as well as Recipes.

Date: 2026-12-07.

| ID | Decision | Status |
| --- | --- | --- |
| PC-140 | The matching form moves from Catalog to BuildingBlocks, so both services read words by one rule | Decided |
| PC-141 | Catalog publishes `Catalog.IngredientChanged.v1`; Recipes projects it and backfills from a paged internal read | Decided by the owner (two services) |
| PC-142 | The parse is the family schema's ingredient line, on the line's own row, in exact fractions | Decided |
| PC-143 | The grammar: deterministic, English, and never a guess | Decided |
| PC-144 | The confidence rule: 100 less named costs; 80 or more is used without a person | Decided |
| PC-145 | A person's reading replaces the parser's until the text changes; a visitor sees only trusted structure | Decided by the owner (publishing) |
| PC-146 | The fixture: 508 public-domain lines from NHLBI, 76.6% parsed without help | Decided by the owner (the source) |
| PC-147 | The measured batch lands here, closing PC-124 | Decided by the owner |
| PC-148 | What this prompt leaves to others | Decided |

```text
Catalog   Catalog.IngredientChanged.v1 { ingredientId, key, state, mergedIntoId?, version,
                                         names[{ locale, singular, plural? }], words[{ locale, form, kind }] }
          GET /internal/v1/catalog/ingredients?after={key}      service tokens only; 500 a page, key order
          catalog-events/recipes   + Catalog.IngredientChanged.v1

Recipes   Ingredients · IngredientNames · IngredientWords        projection; (Locale, Form) indexed, not unique
          RecipeIngredientLines + ParseStatus · ParseConfidence · ParseReasons · ParserVersion · ParsedAt
                                + QuantityKind · QuantityLow/High Numerator/Denominator · UnitKey · UnitText
                                + IngredientId (indexed) · Item · Preparation · IsOptional
          Recipes               + YieldBatchKind · YieldBatchLow/High Numerator/Denominator · YieldBatchUnitKey · YieldBatchUnitText

          POST/PUT /api/v1/admin/recipes                       unchanged lines; every line parsed on save
                                                               + yield.batch { quantity, unit?, unitText? }
          GET  /api/v1/admin/recipes/{id}                      lines[].parse { status, confidence, reasons[], parserVersion,
                                                                               parsedAt, structure }
          GET  /api/v1/recipes/{slug}                          lines[].structure — parsed or confirmed only, else null
          PUT  /api/v1/admin/recipes/{id}/ingredient-lines/{lineId}/parse    Editor: a person's reading
          GET  /api/v1/admin/recipes/ingredient-lines/needs-review           Editor or TestKitchen: the queue
```

## PC-140 The matching form moves from Catalog to BuildingBlocks

RP.0.9's `TermNormalizer` — compatibility decomposition, marks dropped, lower case, apostrophes removed, punctuation a
space (PC-57) — is now `PantryCooks.BuildingBlocks.Text.MatchingForm`, with its tests. Catalog stores every word in that
form and publishes it so; Recipes puts a line's words in the same form before it looks them up. Two copies of the rule
would drift, and a drift would be an ingredient the parser silently stopped recognising. The English plural rules came
with it. It is domain-neutral text handling, which is what BuildingBlocks holds; it names no ingredient.

## PC-141 Catalog publishes `Catalog.IngredientChanged.v1`; Recipes projects it and backfills from a paged read

The parser needs the catalogue's words on every save. Asking Catalog each time would put a second service on the
editor's write path (`.claude/rules/services.md`, "Communication"), so Recipes keeps a projection, as it does the
taxonomy (PC-127). The owner approved the change touching both services, and the contract was named before anything
else (`CLAUDE.md`, "Usage").

**The event** is PC-60's design, narrowed to what its first consumer reads: the ingredient's id, key, state, the
survivor when merged, its version, its names, and every word that means it **in matching form**, with its kind. Not
yet: allergens, density, aisle and nutrition links. RP.1.9 (allergen tags) and RP.2.2 (conversion) add them as optional
fields, which is a compatible change — as RP.1.9 did for the allergen and diet answers (PC-155). A merged ingredient is published with its `mergedIntoId` and no words — they went
to the survivor, which is published too — so `IngredientsMerged` stays designed and unbuilt: nothing yet needs to
rewrite rows on a merge, because a projection resolves the survivor on read.

**Every write publishes.** `IngredientEvents.StageAsync`, called by the ingredient repository immediately before each
of its two `SaveChanges`, puts one event in the outbox for every ingredient the change tracker holds as added or
modified — create, save, retire, reinstate, both sides of a merge, an ingredient an earlier merge pointed at the
source, and every ingredient of the starter load. One hook rather than a line per write, because a write changes more
ingredients than the one it is about, and a new kind of write gets its event without anyone remembering to add one. It
lives in `Data/` beside the DataLayer: the repository owns the save here because its race handling is inside it (PC-59's
review), and the hook keeps the outbox write in the same transaction.

**The backfill** (`GET /internal/v1/catalog/ingredients?after=`, service tokens only, 500 a page in key order) runs when
Recipes starts, behind startup and with backoff, as the taxonomy's does (PC-130). It is what fills the projection on an
existing database: the starter catalogue loaded before Catalog published anything, so no event for those 351 will ever
arrive. It is paged, unlike the taxonomy's read, because the catalogue is expected to grow to thousands. The AppHost
edge `(recipes, catalog)` already existed; its comment now names both reads.

**Two deliveries of one ingredient at once cannot let the older win.** The projection's guard reads the version and
the write replaces it; the subscription is unordered and the consumer host handles several messages at a time, so
version 4 read before version 5 committed could overwrite it. `Version` is a concurrency token: the later write finds
the row moved on, fails, and its message is delivered again — when the guard skips it. The review found this; the
taxonomy projection had the same flaw from RP.1.6 (PC-127), and is fixed the same way here.

**The projection** keeps a word under each ingredient that has it, with no unique index on the word: Catalog allows one
ingredient per word, but two messages applied in another order than they were written can briefly hold one word under
both (a merge hands words over). The parser treats a word two ingredients share as meaning neither. A retired
ingredient keeps its words, and the parser stops at them: they are reserved (PC-57).

## PC-142 The parse is the family schema's ingredient line, on the line's own row, in exact fractions

RP.1.4 brought the row forward for RP.1.8's columns (PC-115). They are the family schema's `ingredientLine` (PF-04), so
every line PantryCooks keeps makes a valid document: a quantity that is an amount, a range or "to taste"; Catalog's
unit key, or none for a unit it lacks, with the author's word kept beside it either way (`unitText`, 50); the canonical
ingredient as Catalog's id; the item as named and the preparation note (200 each); the optional flag. A test reads
`recipe.schema.json` and `vocabulary.json` to hold the bounds and the unit keys to them.

An amount is a **rational** in lowest terms (`Rational`), numerator and denominator each from 1 to 1,000,000,000 —
never a `double`, because a third of a cup scaled by three is one cup. The server writes the words a cook reads
("1 1/2", "2–3", "to taste") into `display`, so a page does no arithmetic. The ingredient is stored as an id, never a
foreign key: the projection it is read through fills by message, possibly after the line. A merged ingredient is shown
as its survivor; the line keeps the id it was parsed with until a save parses it again.

The author's text is never changed. A parse only adds beside it.

## PC-143 The grammar: deterministic, English, and never a guess

```text
line      := [label ":"] [quantity] [aside] [unit] [aside] ["of"] item [, preparation] [(aside)] [optional]
quantity  := amount | amount ("-" | "–" | "to" | "or") amount | "to taste"
amount    := 2 | 1.5 | .5 | ½ | 1½ | 1 ½ | 1/2 | 1 1/2 | 1-1/2 | 1⁄2 | one … twelve | a dozen | a, an
unit      := one of Catalog's 14 units in any of its words — capital T a tablespoon, lower-case t a teaspoon —
             or a count word Catalog lacks (clove, can, pinch, stalk …), kept as the author's word with no key
item      := up to the first comma, semicolon or dash outside brackets
```

- **The item is looked up** whole; then by the fixed English plural rules; then with describing words set aside one at
  a time from the front ("large", "low-sodium", "chopped", "99 percent lean") and shape words from the back ("chunks",
  "florets"), each step a candidate, so "nonfat plain yogurt" tries "plain yogurt" before "yogurt". The first form any
  ingredient has decides.
- **The describing words are a closed list with no food in it**, so "peanut butter" can never become "butter". Words
  that make a different ingredient or pantry item are deliberately not on it: ground, dried, frozen, canned, smoked, a
  colour, sweet, hot.
- **A phrase joining two foods** with "and", "or", "&" or "/" is looked up whole and never split: unless the catalogue
  knows "half-and-half", it goes to a person.
- **A can is canned first**: "1 can no-salt-added tomatoes" is the catalogue's canned tomatoes, not fresh ones.
- **Describing words before a comma join the item**: "boneless, skinless chicken breast" is one item.
- **"A" and "an" are one**, except before a vague word ("a few", "a little"). Amounts and ranges in words are read
  ("one-half", "two-thirds", "half a cup", "two to three"); a word amount must end at a space, so "half-and-half" is
  never half of anything. A thousands separator ("1,000 g") is read.
- **To taste and optional are read wherever they are written** and leave the note.
- **Lines that go to a person on purpose**: a compound amount ("1 cup plus 2 tablespoons", figures not kept), "juice of
  1 lemon", a heading typed as a line, a figure at the start that is no amount ("6-inch skewers"), and a reversed range.

The parser never throws for any text. Its version, `2026.12.1`, is stored with each parse.

## PC-144 The confidence rule: 100 less named costs; 80 or more is used without a person

Each reason is stored by its code, so an editor sees *why* a line was sent to them.

| Reason | Cost | | Reason | Cost |
| --- | --- | --- | --- | --- |
| `no-ingredient` | 60 | | `alternative-noted` | 25 |
| `range-reversed` | 50 | | `unreadable-amount` | 25 |
| `heading` | 50 | | `label-prefix` | 10 |
| `alternatives` | 40 | | `modifiers-dropped` | 10 |
| `another-ingredient` | 40 | | `note-too-long` | 10 |
| `compound-amount` | 40 | | | |
| `of-construction` | 30 | | `inflected` | 5 |
| | | | `package-size`, `aside-amount` | 5 each |

At 80 or more a parse is `parsed`, below it `needs-review`. Any one of the reasons meaning "the parser does not know"
sends a line to a person on its own, and none of the small ones does alone; a test holds both. The threshold and the
weights are versioned with the grammar, not configuration: the threshold says what a stored `parsed` means, and a
different number on another host would make the same line mean two things.

Two reasons were added beyond the design shown, both about **the other phrases in a line**, which the matcher checks
against the item's match:

- **`alternative-noted`**: every alternative offered after "or" — "(or margarine)", ", or almond extract", "(or 1 tsp
  dried)", ", or ⅛ tsp garlic powder" — costs 25 unless it is the matched ingredient by another name ("chickpeas (or
  garbanzo beans)", "sweet corn (or 2 ears fresh corn)"). A second ingredient may carry an allergen the first does not,
  and RP.1.9 will compute allergens from the matched one, so a person looks first. As built it first caught only a
  figure, "substitute" or "use" after "or"; the review showed "1 Tbsp butter (or margarine)" parsed confidently, and it
  now reads the alternative as a line of its own.
- **`another-ingredient`**: a part after the item's comma that is a different ingredient ("1 tsp salt, black pepper")
  costs 40, where it would otherwise be read as preparation and lost from the structure. A part that is no ingredient
  ("finely chopped", "cut into 4 portions") costs nothing.

## PC-145 A person's reading replaces the parser's until the text changes; a visitor sees only trusted structure

- **On save**, every line the save writes is parsed again — so a word Catalog adds reaches a line at its recipe's next
  save — except one a person has confirmed whose text is unchanged. A save that omits `ingredientGroups` touches no line
  (PC-116). A parse that comes out as it was is not rewritten, so a waiting line keeps its place in the queue.
- **The sweep** (`LineParseSweep`, a minute after the service starts and then hourly) parses again every line that is
  not settled — no parse yet (a line written before this prompt), waiting for a person, or parsed by an older grammar —
  so a word Catalog adds settles a waiting line, and every existing line is parsed, without an editor's save. It never
  touches a confirmation, never moves a recipe's version (a parse is derived, not an edit), and writes each line with
  one conditional statement that holds only while the text is the one it read and no person has confirmed it, so a save
  or a confirmation racing it wins. The review found that without it, lines written before this prompt stayed
  `unparsed` until an editor happened to send them.
- **`PUT …/ingredient-lines/{lineId}/parse`** (the `Editor` role, from the recipe's version) writes a person's reading:
  every field the whole answer, so one left out is cleared, and a line that names no ingredient is confirmed by sending
  none. An ingredient is named by key and must be one the catalogue offers; a retired one, or one the projection has not
  heard of, is refused under `ingredient`. Every problem is answered at once under its path. The status is `confirmed`,
  confidence 100, no reasons, no parser version. It moves the recipe's version, as any change does. The line's text is
  never changed here; changing it is a save, which parses it again.
- **`GET …/ingredient-lines/needs-review`** (the editors' read, so the `TestKitchen` role too) lists every waiting line in
  a recipe staff may see — never an imported or AI-adapted copy (PC-136) — oldest parse first, with the recipe, its
  version and the reasons. The cursor is the last line's parse time and id: a line's id is no clock, because SQL Server
  orders a `uniqueidentifier` by its last bytes.
- **The owner chose that a recipe with waiting lines may be published.** A visitor's read carries a line's `structure`
  only when it is `parsed` or `confirmed`; a waiting line is its text alone, which is all a page needs to show it, and
  it will feed nothing — pantry match, scaling — until a person has confirmed it.
- No new error code, continuing PC-110 and PC-114: a line the recipe does not have is `recipes.recipe.not_found`, with
  its own message.

## PC-146 The fixture: 508 public-domain lines from NHLBI, 76.6% parsed without help

The owner approved USDA MyPlate Kitchen as the source of real lines, chosen because they are public domain and not
written to suit the parser. MyPlate Kitchen did not resolve from the development machine, so the lines came from the
nearest equivalent: the **NHLBI Heart-Healthy Eating** collection (`nhlbi.nih.gov`), a US Government work in the public
domain (17 U.S.C. §105). Every ingredient line of all 54 recipes — 508 lines — is copied verbatim into
`Recipes.Tests/Parsing/Fixtures/nhlbi-ingredient-lines.json`, with its source and licence in the file.

Each line carries what a person choosing from the **starter catalogue** would record. Where the catalogue's own words
decide a reading a cook might question — "diced tomatoes" is its canned entry, "thyme" its fresh herb, "dill weed" its
fresh dill — the catalogue's reading is expected: the parser applies the catalogue and does not second-guess it. The
test matches the lines against the real `starter-catalogue.json`, read from Catalog's directory in the source tree, with
no project reference.

| | Lines |
| --- | --- |
| **Parsed without help** — confident and right | **389 (76.6%)** |
| Confident and wrong | **0** — the test fails on any |
| Sent to a person: no ingredient for it in the starter catalogue (lemon juice ×14, white pepper, "olive or canola oil") | 77 |
| Sent to a person: the parser was right but unsure (an alternative offered beside it, a label, several small costs) | 21 |
| Sent to a person: the catalogue has the answer and the parser did not find it ("Granny Smith apple", "kiwi fruit") | 21 |
| Sent to a person: the parser's guess differed from a person's ("oregano, minced (or 1 tsp dried)" read as dried oregano) | 2 |

The test also holds every line's amount and unit, whatever becomes of the ingredient, so a line sent to a person
arrives with its figures right. The floor is 75%.

**The share is optimistic, and says so.** The grammar was written with these lines in view: the describing-word list,
the size before a unit ("2 medium stalks") and the can rule each came from reading them. A second collection read cold
is the honest measure, and is a recorded gap.

## PC-147 The measured batch lands here, closing PC-124

PC-124 deferred a yield's measured batch to the quantity type and Catalog's unit keys, both of which RP.1.8 brings. The
owner chose to land it here. `yield.batch { quantity, unit?, unitText? }` takes an amount or a range — never to taste —
with a Catalog unit key or none ("2 loaves" is `unitText: "loaves"`), and is the family schema's `yield.batch`. It is a
fact like the others, so a `PUT` that omits it clears it (PC-126). An amount is required: a batch without one is refused
under `yield.batch.quantity`.

## PC-148 What this prompt leaves to others

- **AI suggestions** for a line in the queue are AI-04's (RP.3.6), as proposals a person accepts.
- **Allergens, diets and nutrition** from the parsed ingredients are RP.1.9's and the nutrition prompt's; the event gains
  the fields they need then.
- **Scaling and conversion** are RP.2.x's, which read only trusted parses.
- **No editor screen** for the queue or a confirmation; RP.1.2–RP.1.7 shipped none either.
- **No audit of who confirmed a line** until RP.3.1's admin audit log; nothing here records an account.
- **Recipes publishes nothing new**; `RecipeVersionPublished`, which will carry the parsed lines to Search and Household,
  arrives with its first subscriber.
- **No `[OperationLimit]`**, the gap every prompt since RP.0.8 has recorded.

## Review

`@test-gap-analyzer` read the change after it was built and found twelve things. **Two were defects and are fixed**,
each with tests:

- **A word alternative was parsed confidently.** "1 Tbsp butter (or margarine)" and "vanilla extract, or almond
  extract" scored 100, so a second ingredient that may carry an allergen never reached a person. Fixed as PC-144 says.
- **The projection could go back a version** under two concurrent deliveries of one ingredient (PC-141). Fixed with a
  concurrency token on both projections, and a test that stages version 4, commits version 5 in a second context, and
  sees version 4's save refused.

**Five gaps are closed:**

- a second ingredient after the comma is now `another-ingredient` (PC-144);
- amounts and ranges in words, a thousands separator and "L." are read (PC-143);
- the sweep parses lines no save has (PC-145);
- a re-save that parses a line the same way no longer moves it to the back of the queue;
- "whole wheat flour" is tested never to become another flour.

**Five are recorded**, below: no route lists confident lines for sampling, the queue cursor has not run on SQL Server,
a hyphenated size with no count ("8-ounce package cream cheese") always goes to a person, a save that omits
`yield.batch` clears it by PC-126's rule, and the queue shows a community draft's lines to staff, as the editors' list
already does.

## Known gaps

- **The share is measured on one collection the grammar was written against** (PC-146). A second collection, read cold,
  is the honest measure.
- **No route lists `parsed` lines for a person to sample.** A confident wrong parse is found only by reading a recipe.
  The queue is `needs-review` only; a `status` filter on it is the smallest addition when an editor screen needs one.
- **The queue's cursor compares line ids**, which EF Core translates to a `uniqueidentifier` comparison on SQL Server;
  it has run on SQLite only. The journey reads one page.
- **"8-ounce package cream cheese"** — a size with no count — always goes to a person with no quantity. "1 (8-ounce)
  package" is read.
- **A `PUT` that omits `yield.batch` clears it** (PC-126). An older editor client would clear a batch it never knew
  of. The same reasoning made PC-116 an exception for groups; it was not applied to a figure that can be typed again.
- **The queue shows staff a community draft's lines**, as the editors' list already shows its title (CM-01 decides
  what staff see of a draft).
- **The journey was extended but not run**: it needs Docker and `aspire run` stopped, and `aspire run` was live. It now
  waits for the projection, reads the parses against the real starter catalogue, finds "2 peppers" in the queue,
  confirms it and reads it back.
- **No `CHECK` constraints** on the parse's columns, the question RP.1.4 and RP.1.5 recorded for every table.
