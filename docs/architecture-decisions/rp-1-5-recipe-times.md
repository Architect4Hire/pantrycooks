# RP.1.5 Recipe Times, Yield, Servings and Difficulty Decisions

Decisions taken while adding a recipe's prep, cook and rest times, its computed total time, its yield, its serving
count and its difficulty (RP.1.5, RC-05). They continue the numbering of
[`rp-1-4-recipe-steps.md`](rp-1-4-recipe-steps.md). The owner approved the fields and the computation before
implementation, and chose on the three questions the design could not settle: what total time is when only some
parts are entered, when the measured batch lands, and what happens to a total a client sends.

Date: 2026-12-06.

| ID | Decision | Status |
| --- | --- | --- |
| PC-121 | Times, yield, servings and difficulty are columns on the recipe, held to the family schema's limits | Decided |
| PC-122 | Total time is the sum of the parts entered, null when none is, computed on every read and stored nowhere | Decided by the owner |
| PC-123 | A total time in a request is refused under its own path, not silently dropped | Decided by the owner |
| PC-124 | The measured batch arrives with RP.1.8's quantity type | Decided by the owner |
| PC-125 | Difficulty is `easy`, `medium` or `hard`, a closed list | Decided |
| PC-126 | The `PUT` replaces them: one left out is cleared | Decided |

## PC-121 Times, yield, servings and difficulty are columns on the recipe, held to the family schema's limits

A recipe has one prep time, one cook time, one rest time, one yield wording, one serving count and one difficulty,
so each is a nullable column on `recipes.Recipes` and there is no new table:

```text
Recipes   + PrepMinutes int? · CookMinutes int? · RestMinutes int?
          + YieldText nvarchar(100)? · Servings int? · Difficulty nvarchar(40)?
```

The limits are the family schema's (PF-04, RP.0.10, `urn:pantrycooks:schema:v1:recipe`), so a recipe PantryCooks
keeps is always a valid document to hand to PantryPress and CreatorPantry:

| Field | Rule |
| --- | --- |
| Each time | A whole number of minutes from 0 to 43,200 (thirty days: a cure or a ferment takes weeks, and a larger figure is far likelier to be seconds typed as minutes) |
| Servings | A whole number from 1 to 1,000 — RP.1.5's "positive whole number" |
| Yield wording | At most 100 characters after trimming; blank is none |

`TimesAndYieldTests.The_limits_are_the_family_schema_s` reads the schema file itself, so a change to either side
fails a test and is decided in one place. The test reads a file from Catalog's folder of the source tree; it does
not reference a Catalog project, which `ServiceBoundaryTests` would refuse.

**0 is an answer and null is not.** A cook time of 0 is a no-cook salad; a missing one is a recipe that does not
say. Both are kept as given and answered as given, and a response never turns a missing figure into a zero (the same
rule `.claude/rules/recipes.md` sets for nutrition).

The non-integer cases are refused before Business sees them: `2.5` and `true` for a count are a model-binding 400.
ASP.NET's web JSON defaults read a quoted whole number (`"4"`) as the number, as they do for every integer field in
every service. It is still a positive whole number, so nothing was tightened for this field alone.

## PC-122 Total time is the sum of the parts entered, null when none is, computed on every read and stored nowhere

RC-05's restriction is "Total time is computed, never entered". The owner chose what it is computed **from**:

- the sum of whichever of prep, cook and rest were entered — prep 20 with nothing else is a total of 20;
- null only when none of the three was entered, and then the response carries no `times` at all, so a page that
  has `times` always has a total to show.

The alternative put to the owner — a total only when both prep and cook are known — would have hidden the total of
every recipe whose author left out the part they consider obvious, to avoid showing a short one. A part that is
missing is something the author has not said, and the sum of what they did say is the honest figure.

The total is worked out in `RecipeFactRules.TotalMinutes` and attached in `RecipeMapping`, on every read, for the
reason a step's number is (PC-117). The browser does no domain arithmetic (`.claude/rules/frontend.md`), and the
page, the SSR render, the schema.org `totalTime` RP.1.10 writes and the apps must not each add it up. It has no
column, so it cannot disagree with the parts it is the sum of. Three parts at the ceiling sum to 129,600, well
inside an `int`.

Search's time facet (SR-03) will need the total as a fact it can filter on. It will get it from
`RecipeVersionPublished`, computed by this same rule when the event is first published. It is not a reason to store
the total here.

## PC-123 A total time in a request is refused under its own path, not silently dropped

The API skips a JSON property it does not know (`UnmappedMemberHandling.Skip`, the ASP.NET default). Left at that, a
client sending `times.totalMinutes` would get a `200` and believe it had been kept. The owner chose to refuse it:
`RecipeTimesViewModel` names `TotalMinutes` and documents it as always refused, and Business answers
`recipes.recipe.invalid` under `times.totalMinutes` ("Total time is worked out from the prep, cook and rest times; it
is not entered"). It is refused when it arrives alone too, and when it equals the sum of the parts.

The cost is a request field in the OpenAPI document whose only accepted value is null. The alternative, a clean
request schema with the value silently dropped, was put to the owner and declined.

## PC-124 The measured batch arrives with RP.1.8's quantity type

`.claude/rules/recipes.md` keeps a yield as three things: the author's wording, the measured batch and the serving
count. RP.1.5 ships two of them. The measured batch — "2 loaves", "22–26 cookies" as an amount or a range in a
unit — needs an exact quantity value and Catalog's unit ids. Both are RP.1.8's (RC-02's parser): the rational
quantity an ingredient line carries and the unit vocabulary it resolves against.

Building a second quantity shape here, with the unit as free text, would have left two places that shape a quantity
until RP.1.8 reconciled them. The owner chose to defer it. RP.1.8 adds the batch beside `YieldText` and `Servings`,
as an optional request and response field, which is a compatible change
(`.claude/rules/api-contract.md`, "Compatibility").


*Later:* the batch landed in RP.1.8 with the quantity type, as `yield.batch { quantity, unit?, unitText? }`
(`rp-1-8-ingredient-parser.md`, PC-147).

## PC-125 Difficulty is `easy`, `medium` or `hard`, a closed list

The mockups' recipe page and search cards show "Level: Easy" and "Medium", and SR-03 makes difficulty a search
facet, which needs a closed vocabulary. `RecipeDifficulties` holds the three keys, easiest first. A value is
trimmed, blank is none, and anything else is refused under `difficulty` — including `Easy`, because the key is
what is compared and the page writes the word. The page decides how a key is displayed, as it does for every other
key.

Identity's `skillLevel` preference (AC-03) is `beginner | intermediate | advanced`: a word about a cook, not about a
recipe. Matching one to the other ("recipes for my level") is a ranking rule for the prompt that builds it, and is
not decided here by sharing a vocabulary.

## PC-126 The `PUT` replaces them: one left out is cleared

The editors' `PUT` replaces, with three exceptions, each because what an omission destroys cannot be put back
(PC-116). Times, yield and difficulty are not exceptions. An editor can type a cook time again; they cannot get back
a retired slug or a deleted method. So `times`, `yield` and `difficulty` follow the replace rule as the summary
does. Leaving one out clears it, and so does leaving out a part inside it: `times: { prepMinutes: 5 }` clears a cook
time the recipe had.

An editors' screen therefore sends back what it was answered with. The answer's `times` carries a `totalMinutes`
the request refuses (PC-123), so a screen copies the three parts and not the object. `RecipesHost.TimesOf` is the
test suite's copy of that rule.

## Review

`@test-gap-analyzer` raised eight points. The outcomes:

**Two test gaps were closed.**
- A malformed number in a request now has its answer pinned. `2.5`, `"2.5"`, `true` and `3000000000` for
  `yield.servings` are each a model-binding 400 naming `$.yield.servings`. None is a 500, and nothing is written.
- The journey now proves PC-126 on real SQL Server. Its rename `PUT` sends no times, and the visitor's next read
  answers `times`, `yield` and `difficulty` as null.

**Six points are recorded rather than changed.**
- **A malformed number's 400 carries no `code` or `retry`.** It is ASP.NET's own validation problem, raised before
  the request reaches a controller. That is true of every numeric field in every service — RP.1.4's
  `timerSeconds`, every `version` — so the fix belongs in BuildingBlocks' API behaviour, for all of them at once.
  See Known gaps.
- **The read model is not a family-schema document.** It answers `"text": null`, `"cookMinutes": null` and a
  `totalMinutes`, and the family schema forbids all three. The read model is PantryCooks' own API. The family
  document is what a mapper writes from it, and a mapper leaves out what is null and the total, as the schema's own
  description says. What this prompt guarantees is that every value PantryCooks keeps is one that document accepts,
  and `The_limits_are_the_family_schema_s` holds that.
- **No `CHECK` constraints.** These were already listed in Known gaps; they remain a question about every table.
- **Title and summary are still checked first, and refused alone.** This ordering is RP.1.2's. The new comment says
  only that the times, yield, difficulty and groups are answered together, which they are.
- **The family schema has no difficulty**, and length is counted differently. See Known gaps.
- **No event carries these fields.** This is by design, as recorded below.

## Known gaps

- **No measured batch** (PC-124), until RP.1.8.
- **No `[OperationLimit]`**, the same gap RP.0.8, RP.0.11 and RP.1.1–RP.1.4 recorded.
- **No `CHECK` constraints** for the bounds. As RP.1.4 recorded, that is a question about every table. Business is
  the only writer today.
- **A malformed number's 400 has no stable `code`** (see Review). This is a BuildingBlocks change for every service.
- **The family schema has no difficulty.** PF-04's v1 carries none, so a recipe handed to PantryPress or
  CreatorPantry loses its level. Adding an optional `difficulty` to the family schema is a minor version
  (`.claude/rules/api-contract.md`), for the prompt that first sends a recipe to a sibling.
- **Yield wording is measured in UTF-16 units**, as every text column here is and as `nvarchar(100)` holds it. The
  family schema counts code points. PantryCooks is therefore the stricter of the two: 60 emoji are refused here and
  would be accepted there. Everything kept here still validates there, which is the direction PC-121 needs.
- **No event carries them.** Recipes publishes no `RecipeVersionPublished` yet. When it does, it carries the total
  computed by PC-122's rule for Search's facets.
