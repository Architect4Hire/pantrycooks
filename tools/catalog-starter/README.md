# The starter ingredient catalogue

The Catalog service (RP.0.9) loads a starter catalogue the first time it starts on an empty database, and once more
whenever its version changes. This folder makes it.

| File | What it is |
| --- | --- |
| `ingredients.mjs` | The list: about 350 ingredients a US home kitchen reaches for most, with their names, plurals, synonyms, default aisles, allergen reviews and the USDA food each one is measured from. Written for PantryCooks. |
| `generate.mjs` | Reads the list and USDA FoodData Central's SR Legacy files, and writes `src/Services/Catalog/PantryCooks.Catalog.Domain/Managers/Starter/starter-catalogue.json`. |

## Sources and licences

- **The list itself** — names, plurals, synonyms, aisles and the allergen reviews — is PantryCooks' own work. No
  third party's catalogue was copied.
- **Densities and nutrition links** come from **USDA FoodData Central, SR Legacy (April 2018)**. FoodData Central data
  are in the public domain under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/); the suggested
  citation is: U.S. Department of Agriculture, Agricultural Research Service. FoodData Central. fdc.nal.usda.gov.
  Every density in the output cites its FDC food and portion ("1 cup, chopped = 160 g"), and every nutrition link is
  that food's FDC id.
- **Allergen flags** cite the nine major food allergens of FD&C Act §201(qq) (FALCPA 2004; sesame added by the FASTER
  Act 2021). Open Food Facts and Wikidata were considered and not used: the first is under ODbL, whose share-alike
  terms would reach the derived catalogue; the second has no aisles or densities (rp-0-9-ingredient-catalogue.md,
  PC-56).

## The allergen review

Each entry is reviewed `W` or `P` (`ingredients.mjs` says which):

- **`W`, a single-ingredient whole food**: every allergen it is made from is "contains" (source `regulatory-list`),
  and each of the other nine is "does not contain" (source `editor-review`, citing this review). Cross-contact is not
  assessed, and the citation says so.
- **`P`, partly reviewed**: a packaged or mixed food whose recipe varies by brand (soy sauce, broth, chocolate chips),
  or one the review was not sure of (oats, pine nuts, coconut, molluscs). Only what it certainly is made from is
  "contains"; every other allergen is left **not confirmed**, which is never read as "free of".

## The diet review

`diets.mjs` (RP.1.9) answers each starter ingredient for **vegetarian**, **vegan** and **gluten-free** — dairy-free is
the milk allergen's answer — and writes `starter-diets.json`, which Catalog loads once per version onto every starter
ingredient no editor has answered for any diet yet. Every starter key is classified in its tables, or the run stops.

It is conservative: an answer is given only where the food itself settles it, and a diet is left **unanswered** — not
confirmed — wherever a brand, a process or a tradition decides: rennet in hard cheeses (Parmesan is not vegetarian by its
own rules), bone char in white sugar, fining in wine and beer, oats grown beside wheat, sauces whose recipes vary, lard
in refried beans. It never says less than the allergens: made from milk or eggs is not vegan, made from fish or
shellfish is not vegetarian, made from wheat is not gluten-free. Every answer cites the review and says cross-contact is
not assessed.

From the repository root: `node tools/catalog-starter/diets.mjs`. It needs no download. When the tables change, raise
`VERSION` in `diets.mjs`.

`measures.mjs` (RP.2.2) answers how a recipe measures each starter ingredient — **weighed** (grams in metric), **by
volume** or **poured** (millilitres in metric; cups in US units for all three) — and deliberately leaves meat, fish,
produce, cheese, bread and spices unanswered, so a weight of them stays a weight in US units. It writes
`starter-measures.json`, which Catalog loads once per version onto every starter ingredient no editor has answered.
Every starter key must be classified, or the run stops. From the repository root: `node tools/catalog-starter/measures.mjs`;
when the tables change, raise `VERSION` in `measures.mjs`.

## Making it again

1. Download the SR Legacy CSV files (`FoodData_Central_sr_legacy_food_csv_2018-04.zip`) from
   [fdc.nal.usda.gov/download-datasets](https://fdc.nal.usda.gov/download-datasets) into a folder of its own, and
   extract it there.
2. From the repository root: `node tools/catalog-starter/generate.mjs <the extracted folder>`.
3. A description that is not exactly an SR Legacy food's stops the run and names the entry: nothing is guessed. Fix
   the description in `ingredients.mjs` (search `food.csv` for the food) and run it again.
4. When the list changes, raise `VERSION` in `generate.mjs`. A running catalogue loads a new version once, adding only
   entries whose key and words no ingredient has yet, so an editor's work is never overwritten.
5. Run the Catalog tests: `StarterCatalogueTests` checks every entry passes the editors' rules, every flag names its
   source, and every density cites its USDA food.
