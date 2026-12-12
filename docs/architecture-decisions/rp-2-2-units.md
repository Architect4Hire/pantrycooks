# RP.2.2 US and Metric Units Decisions

Decisions taken while building the US / metric toggle (RP.2.2, CK-02): a recipe's ingredient lines shown in the other
measuring system, with weight for baking ingredients in metric, converted by Catalog's densities. They continue the
numbering of [`rp-2-1-scale-servings.md`](rp-2-1-scale-servings.md). The owner approved the conversion rules
(`units-v1`) and the move to `kitchen-v2` before implementation, and chose on three questions:

- what tells a weighed ingredient from one measured by volume: a three-way answer per ingredient in Catalog, set by a
  starter review and editable on the ingredient page, with butter, oats and nuts measured by volume (PC-235);
- that a metric weight becomes cups in US units only for ingredients a recipe measures by the cup — meat, fish, cheese
  and produce stay weights (PC-234);
- that a signed-in cook's saved preference switches the page after it loads (PC-238).

Date: 2026-12-12.

| ID | Decision | Status |
| --- | --- | --- |
| PC-233 | `?units=us\|metric` on the public read; every read says which system it is written and shown in | Decided |
| PC-234 | The conversion rules, `units-v1`: exact, by NIST's definitions, rounded once | Decided by the owner |
| PC-235 | Catalog answers how a recipe measures each ingredient: weighed, by volume or poured | Decided by the owner |
| PC-236 | Catalog publishes the density as entered and the answer; Recipes catches up at the same version | Decided |
| PC-237 | `kitchen-v2`: 100–499 g or ml round to the nearest 5 | Decided by the owner |
| PC-238 | A signed-in cook's own system applies after the page loads, unless the address chose | Decided by the owner |

```text
Catalog  Ingredients + Measure (weighed | by-volume | poured | null)             one nullable column
         Catalog.IngredientChanged.v1 + measures { density { grams, amount, unit, gramsPerMillilitre }?, measure? }
         GET /internal/v1/catalog/ingredients   the same measures
         POST/PUT /api/v1/admin/catalog/ingredients  + measure; left out keeps it, "unanswered" clears it
         starter-measures.json (measures-2026.12.1): 19 weighed, 62 by volume, 45 poured, 225 unanswered
         the ingredient editor: "How a recipe measures it"
Recipes  Ingredients + DensityGrams · DensityAmount · DensityUnit · Measure · HasMeasures
         GET /api/v1/recipes/{slug}?units=us|metric   + units { written, asked, conversions: "units-v1" }
         Managers/Scaling/MeasureConversion · KitchenRounding (kitchen-v2) · RecipeScaler.Line
Web      pc-segmented US | Metric beside the stepper; ?units= in the address; the account's system after load
```

## PC-233 `?units=` on the public read

The system is a query parameter beside `?servings=`, for RP.2.1's reasons (PC-231): the server's page renders
`?units=metric` converted, so a shared link and a page with JavaScript off show it, and every client reads one contract.
A line's `scaled` part is now the line *as the read asked for it* — at the count and in the system asked for — and is
null wherever the author's text is already right: a line already in that system, a spoon in metric, a count. A line
left alone says `not-scaled` only when that could mislead: scaled, every line says what became of it; converted only,
just a line written in the other system does ("not converted to metric").

Every read carries `units { written, asked, conversions }`. `written` is the system most of the recipe's trusted
measured lines are in — US for a recipe of spoons and counts, which belong to both, and the launch market (NF-12).
The toggle starts on it. `asked` is null when the read asked for none.

A read that names a system is not another view (PC-232's reason): the toggle, and a signed-in cook's preference
applied after load, read the same page again. Anything but `us` or `metric` is a 400 under `units`.

## PC-234 The conversion rules: `units-v1`

```text
Metric   oz, lb                     → g, kg
         a volume under ¼ cup       → tsp and tbsp — a US spoon is within 1.5% of the metric 5 and 15 ml spoons
         ¼ cup and up, weighed      → g by the ingredient's density; with none, ml, noted "no weight is known"
         ¼ cup and up, otherwise    → ml, L
US       ml, L                      → tsp, tbsp, cups (RP.2.1's ladder)
         g, kg, answered ingredient → cups by its density (weighed, by volume or poured)
         g, kg, otherwise           → oz, lb
```

The factors are NIST Handbook 44's definitions as exact fractions: 1 oz = 28.349523125 g, 1 tsp = 4.92892159375 ml.
A density is used **as Catalog's editor entered it** — "125 g per 1 cup" — not as the six-place grams per millilitre,
so a cup of flour is the cited 125 g exactly. The amount is scaled, converted and expressed in the target family's base
unit (g, ml, oz or tsp) and only then rounded, once, by the rounding table, which chooses the unit as it does for a
scaled amount.

A count, a container and a container's size in brackets are never converted. A line left as written for any of RP.2.1's
reasons — waiting for review, a second measure in brackets, a judged amount — stays so. An amount that would overflow
exact arithmetic is left as written rather than failing the read.

## PC-235 Catalog answers how a recipe measures each ingredient

"Weight for baking ingredients" turns on a fact Catalog did not hold. The owner chose three answers over a poured/solid
flag, because butter, oats and nuts are solids that recipes measure by volume:

- **weighed** — flour, sugar, cocoa, chocolate, coconut, leaveners, gelatin: grams in metric, cups in US units;
- **by volume** — butter, oats, rice and grains, pulses, nuts, seeds, dried fruit, crumbs, spoonable dairy, thick
  condiments: millilitres in metric, cups in US units;
- **poured** — milks, creams, syrups, extracts, oils, vinegars, thin sauces, broths, wines, juices: likewise;
- **unanswered** — meat, fish, produce, cheese, bread, spices: millilitres in metric, and a weight stays a weight in US
  units. This is why "unanswered" is kept apart from "by volume": it is what keeps 500 g of chicken from becoming cups.

It is one nullable column on the ingredient, held to the editors' rules, carried by a merge from the source when the
survivor has none, and editable on the ingredient page. A save that leaves it out keeps it — a client that predates it
cannot clear it — and `unanswered` clears it, as RP.1.9 did for diets. The starter review (`measures.mjs`) classifies
every one of the 351 starter ingredients, and stops if one is missing; it loads once per version onto ingredients no
editor has answered.

## PC-236 Catalog publishes the measures; Recipes catches up

`IngredientChanged.v1` and the internal read gain an optional `measures` object: the density as entered (grams, amount,
unit, and grams per millilitre) and the answer. A new producer always sends the object, its parts null when unknown,
so a consumer tells "nothing known" from a message that predates measures. Additions only; `events-v1.json` was
regenerated and read.

Recipes' projection keeps the four figures and `HasMeasures`. A row written before measures takes them from a later copy
of the same version — the backfill when the service next starts — exactly as RP.1.9's `HasFacts` does, so conversion
does not wait for each ingredient's next edit. A density that is not a positive weight for a positive amount of a volume
unit, or an answer this service does not know, is dropped to unknown and logged; it never makes the ingredient
unprojectable. The measures are not part of a tag's fingerprint: a density says nothing about allergens.

## PC-237 `kitchen-v2`

Grams and millilitres from 100 to 499 round to the nearest 5 rather than 10, so a cup of flour reads 125 g and not
130 g. Two of RP.2.1's 378 figures moved: 125 ml of wine at half a recipe (130 → 125 ml) and 166.7 ml (170 → 165 ml).

## PC-238 A signed-in cook's own system, after the page loads

RP.0.7 keeps each account's preferred system. Once the page has loaded in the browser and the session says the visitor
is signed in, the page reads the account's preference and, if it is the other system, reads the recipe again in it. The
server's page stays the same for every visitor; the address is not changed, because the cook did not choose; and an
address that already names a system wins, because it is the cook's latest word. A signed-in metric cook sees the
amounts change a moment after the page appears — the owner's accepted cost.

## What the implementation differs from, and what it leaves

- **1 cup of liquid is 235 ml**, not the 240 ml the proposal quoted: `kitchen-v2`'s nearest 5.
- **The editor sends `unanswered` explicitly** on every save, rather than leaving the field out.
- **The migration's startup project is the Domain**: only the Domain projects reference EF's design tools, so
  `dotnet ef migrations add … --startup-project <Domain>` is what works, where CLAUDE.md names the Api.
- **A few US readings are long**: 50 g cocoa reads "9 1/2 tbsp" (RP.2.1's tablespoon fallback below a cup). Compound
  amounts ("1/2 cup + 1 1/2 tbsp") would be a new table version.
- **A container's size in brackets is not converted**: "2 cans (15 oz each)" keeps its ounces in metric.
- **Temperatures in the method are not converted**, nor is any amount in a step: the page says the method is as written.
- **No preference is saved from the toggle.** Pressing Metric changes this page, not the account.

## Review

`@test-gap-analyzer` ranked nine items. **Two were defects and are fixed**, each with a test shown to fail without the
fix:

- **A blank `measure` cleared an answer** on save — a third path beside "left out keeps it" and "`unanswered` clears
  it". A blank answer is now refused under `measure`, on a create and on a save.
- **A weight kept as a weight in US units, for want of a density, said nothing**, where `.claude/rules/recipes.md` says
  an ingredient with no density keeps its unit and says so. Such a line now carries `no-volume` ("no volume is known
  for it, so it stays a weight"), as its metric twin carries `no-weight`. The fixture moved by exactly that note on
  "150 g ground almonds".

**The page's sentence about a conversion is reworded** to match the rules: a fluid ounce becomes tablespoons in metric,
so "spoons as written" was not quite true. **Two gaps are closed**: the ¼-cup boundary in metric, and a line waiting for
review on a units-only read.

**Recorded rather than changed:**
- **A later starter review cannot tell an editor's "no answer" from never answered** — both are null — so a new review
  version could answer an ingredient an editor deliberately cleared. RP.1.9's diet review has the same shape. A marker
  for "answered by an editor", or a rule that a new version never touches a row an editor has saved, is the owner's call.
- **No end-to-end journey** of a Catalog edit reaching a converted read; it needs Docker and `aspire run` stopped.
- **A signed-in cook preferring the other system costs one preferences read and one recipe read per page view.**
- The controller's `Get` carries several `<remarks>` blocks, as it did before.

## Verification

- **The fixture in both systems**: every line of the nine seed recipes — US-written and metric-written — in US units
  and in metric, at the recipe's own count and at one serving, parsed against the real starter catalogue and converted
  by the densities and answers Catalog publishes from its starter files (`seed-recipes-converted.json`, 252 figures,
  each read before it became the expectation).
- Tests: Recipes, Catalog and web suites; see the prompt's delivery note.
