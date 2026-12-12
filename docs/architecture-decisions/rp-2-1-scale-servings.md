# RP.2.1 Scale Servings Decisions

Decisions taken while building the servings stepper (RP.2.1, CK-01): a recipe's ingredient lines rescaled to a serving
count and re-rounded to amounts a cook can measure, by one versioned table on the server. They continue the numbering
of [`rp-1-19-recipe-box.md`](rp-1-19-recipe-box.md). The owner approved the rounding table (`kitchen-v1`) and the design
before implementation, and chose on three questions: what a recipe with no serving count does (PC-226), what a count
below one becomes (PC-226), and whether a line waiting for review is scaled (PC-228).

Date: 2026-12-12.

| ID | Decision | Status |
| --- | --- | --- |
| PC-226 | A recipe with no serving count shows no stepper; a counted item is halves below three, never below ½ | Decided by the owner |
| PC-227 | One rounding table, `kitchen-v1`, on the server, named on every scaled read | Decided by the owner |
| PC-228 | Only a trusted line is scaled; a line with an amount left alone says so | Decided by the owner (PC-145 kept) |
| PC-229 | Only the measure a line begins with changes; the rest is the author's own words | Decided |
| PC-230 | The one counted word takes the number its amount needs, by fixed rules | Decided |
| PC-231 | `?servings=` on the public read, 1–100; the recipe's own count is not rounded at all | Decided |
| PC-232 | A scaled read is not another view of the recipe | Decided |

```text
Recipes  Api     GET /api/v1/recipes/{slug}?servings=1..100   + scaling { servings, recipeServings, factor, rounding }
                                                              + lines[].scaled { state, amount, rest, quantity, unit,
                                                                                 notes[] }
                                                              400 recipes.recipe.invalid under `servings` outside 1–100
         Domain  Managers/Scaling/   KitchenRounding (the table) · RecipeScaler · EnglishCount · Exact · ScalingModels
                 Managers/Parsing/   IngredientLineGrammar.ReadMeasure · IngredientUnits.IsJudged
                 no migration, no event, no topology, no gateway change
Web      core    RecipesApiService.getRecipe(slug, servings) · servingsParam
         public  recipe page: pc-servings-stepper at the top of the ingredients; scaled lines; "Serves" follows the
                 count; ?servings= in the address, read by the resolver on the server too
```

## PC-226 No stepper without a serving count; counted items are halves

A recipe that says what it makes but not how many it serves — the seed's cookies, "22–26 cookies" — shows no stepper,
and a scaled read of it is answered as written with `scaling` null. Scaling a batch ("make twice as many") is a
multiplier rather than a serving count, and is a later prompt's.

A count of things — no unit, `each`, a clove, a stick, a can — rounds to the nearest half below three and to whole
numbers from three, and never below a half: a third of an egg is "about 1/2 egg", never "0.33 eggs" (CK-01). The owner
chose halves over whole items only, which would have made a quarter of a lemon a whole one.

## PC-227 One rounding table, on the server

*Later:* RP.2.2 moved the table to `kitchen-v2`, rounding 100–499 g or ml to the nearest 5, and two of the fixture's
figures with it (`rp-2-2-units.md`, PC-237).

`KitchenRounding` is the table, in code, with its version (`kitchen-v1`) named on every scaled read. The arithmetic is
exact (`Exact`, a rational) until the table rounds once; an amount exactly halfway goes up. The unit is chosen from the
exact amount, within the author's own system — a US measure stays US and a metric one metric, because changing system
is RP.2.2's:

```text
US volume, in teaspoons   under 1 tsp          tsp    nearest ⅛, never below ⅛
                          1 tsp – under 1 tbsp tsp    nearest ¼            (3 tsp is 1 tbsp)
                          1 tbsp – under ¼ cup tbsp   nearest ½            (4 tbsp is ¼ cup)
                          ¼ – under ½ cup      cup    when ¼, ⅓ or ½ cup is within 5%; otherwise tbsp
                          ½ cup and up         cup    whole and ¼ ⅓ ½ ⅔ ¾; below 1 cup, tbsp when no cup is within 10%
fl oz, pint, quart, gallon                     kept while at least 1 of it (fl oz nearest ½, the rest ¼); below that,
                                               down the ladder above
US weight, in ounces      under 2 oz           oz     nearest ¼, never below ¼
                          2 oz – under 1 lb    oz     nearest ½            (16 oz is 1 lb)
                          1 lb and up          lb     nearest ¼
Metric, in g or ml        under 10             g, ml  nearest 1, never below 1
                          10 – 99              g, ml  nearest 5
                          100 – 999            g, ml  nearest 10
                          1000 and up          kg, L  nearest 0.05, written as a decimal
Counts                    under 3                     nearest ½, never below ½
                          3 and up                    whole
```

Three notes travel with an amount: `about` when the figure shown is more than 10% from the exact one (the page writes
"about 1/2"), `smallest` when the exact amount was below the unit's smallest step and was raised to it, and
`part-of-package` for a count of cans, jars or packages that is not whole. A container's size in brackets never scales.

A change to any figure is a new version, and the fixture (below) shows what it moved.

## PC-228 Only a trusted line is scaled, and a line left alone says so

The owner kept PC-145: a line whose parse waits for a person feeds nothing, scaling included. Each line on a scaled read
says which of three it is:

- **`scaled`** — its measure was multiplied and rounded.
- **`as-written`** — it has nothing to scale: no amount ("Lemon wedges, to serve", "A few sprigs of thyme") or "to
  taste".
- **`not-scaled`** — it has an amount the server left alone, and the page says "not scaled: adjust it for 2 servings".
  That is a line waiting for review, one that begins with no measure the grammar reads ("Juice of 1 lemon", "For
  garnish: 1 tbsp parsley"), one holding two ("1 cup plus 2 tbsp"), one whose person's reading differs from its words,
  and a judged amount — a pinch, a dash, a splash, a handful — which a cook adjusts by taste.

Whether a line has an amount is read from its words alone, so a line waiting for a person answers as it will once it is
trusted: "A pinch of salt" is `not-scaled` whether or not the catalogue knows salt (the review of the HTTP test found
it answered `as-written` while untrusted).

## PC-229 Only the measure changes

A scaled line is `amount` + `rest`: the measure the line begins with, rewritten by the server, and every word after it
as the author wrote them (spacing tidied). `IngredientLineGrammar.ReadMeasure` finds the measure by the grammar's own
rules — amount, an aside, a size, the unit word, an aside after it — and the scaler uses it only when it is the measure
the trusted parse found. So "2 cans (15 oz each) chickpeas, drained" at 6 servings is **3 cans (15 oz each)** +
"chickpeas, drained". The author's `text` and the parse's `structure` on the line are the recipe as written, at any
count, and so are the method, the times, the yield and the structured data.

## PC-230 The counted word takes its number

A unit word the server writes is in the right number (cup, cups); a count word of the author's is inflected (clove,
cloves); and where the line counts the item itself, the item's last word is ("1 red onion" → "2 red onions"). At most
one is singular. The rules are fixed English plurals with a short list of exceptions (leaf/leaves, tomato/tomatoes); a
word that is not plain letters, or an item the rest does not begin with, is left exactly as written.

## PC-231 `?servings=` on the public read; the recipe's own count is not rounded

The serving count is an optional query parameter on the public read rather than a route of its own, so the server's
page renders `/recipes/{slug}?servings=6` scaled in one read of Recipes — a shared link and a page with JavaScript off
both show the amounts for six — and every client reads one contract. It runs from 1 to 100; outside that, or not a
whole number, is a 400 under `servings`. The fields are optional and additions only (`openapi-v1.json`).

At the count the recipe already serves, `scaling` says so (factor 1) and no line carries `scaled`: the author's text is
right as it stands, and rounding it would only move "1 1/2 lb" for nothing. The page asks for its own count when the
stepper comes back to it, rather than reading as written, for PC-232's reason.

The page keeps the canonical URL bare (`canonicalUrl()` drops the query), and the JSON-LD is the recipe as written.

## PC-232 A scaled read is not another view

The public read records `recipe_viewed` for Search's trending row (PC-202). Each press of the stepper reads the recipe
again, so a scaled read records nothing: counting presses would rank a recipe by how often one cook changed their mind.
The cost is that a page opened from a shared `?servings=` link is not counted either.

## What the implementation differs from, and what it leaves

- **A range takes its low end's unit**, not its high end's as the design said: 2–3 tsp stays "2–3 tsp" rather than
  "½–1 tbsp".
- **Between ½ and 1 cup, tablespoons when no cup measure is within 10%** — the correction found while working the
  approved examples (9 tbsp is 9 tbsp, not "about ½ cup").
- **The metric tens step rounds 125 ml to 130 ml**, as the approved table says; a finer step for 100–250 would be a new
  version.
- **Measuring spoons have no ⅜ or ⅝ tsp**, and the table writes them (eighths below 1 tsp, as approved).
- **The stepper does nothing with JavaScript off.** The server's page renders a `?servings=` address scaled, but the
  stepper's buttons need the browser; a link per count would be a later change.
- **No nutrition, no batch multiplier, no pan sizes.** Nutrition per serving is RP.10.11/RP.10.12's; the page says
  the method's amounts, times and pan size are as written.

## Review

`@test-gap-analyzer` ranked seven items. **Three were defects and are fixed**, each with a test that fails without the
fix (checked by undoing each fix in turn):

- **A second measure in brackets was left beside a scaled amount**: "2 tbsp (30 ml) olive oil" at double read
  "4 tbsp (30 ml)". The grammar already tells a container's size ("(15 oz each)") from a second measure; a line with a
  second measure is now `not-scaled`, a confirmed one included (PC-228, PC-229).
- **A range whose ends round alike was not named as one amount is**: 2⅞–3 tsp read "3 tsp" where 3 tsp reads
  "1 tbsp".
- **An amount past the family schema's bound threw**, failing the read for every visitor asking for that count (the
  largest figure the grammar reads, times 100). Such a line is now `not-scaled`.

**Two gaps are closed**: the judged-amount guard is pinned with a confirmed "2 pinches salt", which the real parse
alone did not reach; and the web page's serving bounds are held to the server's by a test that reads both.

**Two are answered here rather than changed:**
- `each` leaking as a scaled line's unit cannot happen today — the grammar never reads a unit as `each`, and a line
  whose confirmed unit differs from its words is not scaled — but the line's `unit` is now null for any count all
  the same.
- A read at the recipe's own count records no view. That is PC-232 as designed: the stepper asks for that count on its
  way back, and the page drops `?servings=` at that count, so no link of its own carries it. A test says so.

The OpenAPI document does not state 1–100 on `servings`; the route documentation does, and a 400 answers outside it.

## Verification

- **The fixture**: every ingredient line of the nine seed recipes — the three the page seed publishes and the six
  development samples, 63 lines — at 1, 2, 3, 4, 6 and 12 servings, parsed against the real starter catalogue, in
  `Recipes.Tests/Scaling/Fixtures/seed-recipes-scaled.json`. Each of the 378 figures was read by hand before it became
  the expectation. Regenerate with `UPDATE_SCALING_FIXTURE=1` and read the diff.
- Tests: **794 Recipes** (129 new: the table band by band, the scaler, the counted words, the measure reader, the
  fixture, the read through the facade and over HTTP, and the review's findings). Platform guards (201) pass. Web: 622 library and 298 app specs.
- The built SSR host, behind a stand-in Recipes, in a browser at 390px and 1440px, light and dark: the stepper, the
  scaled lines and their notes, the address following the count, the return to the author's text, and the failure
  notice putting the count back.
