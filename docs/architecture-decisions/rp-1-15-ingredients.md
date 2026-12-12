# RP.1.15 Include and Exclude Ingredients Decisions

Decisions taken while adding ingredients in and out to recipe search (RP.1.15, SR-02): "chicken, no mushrooms", as
token chips in the search page's filters panel. They continue the numbering of
[`rp-1-14-search-budget.md`](rp-1-14-search-budget.md). The owner approved the query model before implementation and
chose on three questions: the model as proposed (PC-189), a library filters panel now rather than a row under the
toolbar (PC-193), and the panel only, with no reading of "no X" out of the search box (PC-194).

Date: 2026-12-12.

| ID | Decision | Status |
| --- | --- | --- |
| PC-189 | A word that is one active Catalog ingredient's means that ingredient, its merged duplicates and every word it has; any other word means itself | Decided by the owner |
| PC-190 | A recipe is matched by a line's trusted parse or by any run of one to four words in a line: broad on purpose | Decided by the owner |
| PC-191 | The document gains `ingredientPhrases`; a filtered search reads only documents that carry it | Decided |
| PC-192 | The document has a version; the Worker rebuilds every document from the copy once for a new one, resumably | Decided |
| PC-193 | `pc-filter-panel` and `pc-filter-group` join the library: a column where wide, a native disclosure where narrow | Decided by the owner |
| PC-194 | Ingredients come from the panel; the search box's words stay words | Decided by the owner |

```text
Search    Api     GET /api/v1/search/recipes?…&include=chicken&exclude=mushrooms   (repeatable; echoed as read)
                  search.IngredientWords (Word, IngredientId), search.Ingredients.MergedIntoId    migration IngredientFilters
                  IngredientTokens.Read → IngredientsNamedAsync (one indexed lookup) → IngredientTokens.Resolve
          Worker  index settings: filterable ingredientIds, ingredientPhrases; DocumentVersion 2 → rebuild "index-v2"
          Load    8% of the mix names ingredients; the in-process Api reads Catalog's starter words from SQLite in memory
Web       pc-filter-panel, pc-filter-group (library); pc-combobox `name`; page-contract rule `filter-panel`
          /search  filters panel › Ingredients: tokens, "Add an ingredient" (Catalog's suggestions), Include, Leave out
```

## PC-189 What a word means

**Decision.** A search names ingredients as words, `include` and `exclude`, repeated: at most ten in all, each at most 60
characters and four words, put in matching form (`MatchingForm.Normalize`). A blank is no ingredient, a repeat counts
once, and one word both included and left out is refused (`search.query.invalid`, on `exclude`). The answer echoes
what was read.

Each word is looked up in Search's copy of Catalog's words, which now has a row a word (`search.IngredientWords`).
When exactly one **active** ingredient holds it, the word means that ingredient: its id, the ids of duplicates merged
into it (`Ingredients.MergedIntoId`, new), and every word it has — names, plurals, synonyms and theirs. A word no
active ingredient holds, or one two hold for a moment while messages arrive out of order (PC-180's rule), means only
itself. Nothing is guessed: no plural is made up, and a retired ingredient's words mean only themselves.

**Why.** "Excluding an ingredient also excludes its synonyms" is the prompt's restriction, and Catalog's words are
the one list of synonyms in PantryCooks (PC-180). The starter catalogue has no plain "chicken" — it has breast,
thigh, wing, drumstick, stock and broth — so the prompt's own example can only work as a word.

**What it costs.** One indexed SQL lookup per search that names ingredients. Existing rows are seeded by the
migration from the words column; a merged row's version is reset to 0, so Catalog's read, which the Api makes every
time it starts, writes its survivor.

## PC-190 Broad on purpose

**Decision.** A recipe has an ingredient when one of its lines' **trusted** parses names one of its ids, or one of its
lines says one of its words as a whole run of words (`ingredientPhrases`: every run of one to four words of each
line, in matching form). Every include must hold; no exclude may.

**Why.** A line's id is set only when its parse is trusted (RP.1.8), so an unparsed "8 oz mushrooms" would slip
through an exclusion that read ids alone. Words matched whole keep "eggplant" out of "egg".

**What it costs.** "Chicken" finds chicken stock, and "no butter" leaves out peanut butter: for an exclusion, too much
is better than too little. It is still not an allergen promise; leaving out an allergen is RP.1.16's, through
Catalog's allergen answers. A Catalog word longer than four words is found only by a line's parse; a test holds the
four to the longest word in the starter catalogue.

## PC-191 The phrases, and an older document

**Decision.** `ingredientPhrases` and `ingredientIds` are filterable and not searchable: a word in the search box still
matches the lines' text the ordinary way. The filter is built in the gateway (`FilterFor`) as
`ingredientPhrases EXISTS AND (ids IN … OR phrases IN …) AND NOT (…)`.

**Why `EXISTS`.** A document written before the phrases has neither field, and so satisfies every exclude: while the
Worker rebuilds the index, a mushroom risotto would answer "no mushrooms". The test-gap review found it. Reading only
documents of the new shape makes a filtered search incomplete during a rebuild, never wrong.

## PC-192 A versioned document

**Decision.** `SearchIndexSchema.DocumentVersion` is 2. When the Worker starts it rebuilds every document from Search's
copy if the engine is empty (as before) **or** if the rebuild for this version has not finished
(`BackfillProgress` "index-v2"), recording each batch so a rebuild that stops resumes after the last one it wrote.

**Why.** A new filterable field is in no document already written, and no event would write it again. The rebuild
reads only Search's own copy (PC-177).

## PC-193 The filters panel

**Decision.** `pc-filter-panel` holds a library's filters beside its results, and `pc-filter-group` is one filter, a
`<fieldset>` named by its legend. By the panel's own width: a column at the results' left, always open, at 52rem and
over; a native `<details>` above the results, folded, its summary "Filters, 2 on", under it. The disclosure is the
browser's, so it opens with JavaScript off; the wide column shows through `::details-content` before script opens it,
so nothing moves. `pc-combobox` gains an optional `name`, so the ingredient field submits with a plain GET form. The
page contract's `filter-panel` rule fails a feature that draws its own filters column or disclosure.

**On the page.** The Ingredients group holds the ingredients in force as `pc-token-chip`s ("Stop including garlic"),
the field "Add an ingredient" with Catalog's suggestions (`/api/v1/catalog/ingredients/suggestions`, free text
allowed), and two buttons, Include and Leave out. An ingredient already on the other side moves. "Clear all" is a link
in the panel's corner. With JavaScript off the form carries the rest of the search as hidden fields, and the field and
the button pressed (`ingredient`, `add`) join it; the resolver reads them the same way the page does. The toolbar keeps
the search box and the order, and carries the ingredients in force so a new search keeps them.

## PC-194 Words stay words

**Decision.** "chicken, no mushrooms" typed into the search box is a search for those words. Reading intent out of
free text is the AI query parsing of SR-06.

## Review

`test-gap-analyzer` ranked nine gaps.

- **Fixed:** with JavaScript off, an ingredient added on one side stayed on the other and the search was refused (the
  resolver now moves it, with a spec); an exclude answered by documents not yet rebuilt (PC-191, with a test); tests
  for ten ingredients accepted, a padded sixty characters, one word in two spellings refused both ways, and an engine
  emptied after a finished rebuild.
- **Not taken:** "the word rewrite is not atomic" — the delete and the add run in the consumer's one transaction;
  "ingredient latency is not measured on the real engine" — the load harness's ingredient queries are filtered by the
  real engine, and only the word lookup is SQLite; an EndToEnd journey for the trusted-parse boundary, which is
  Recipes' and tested there (RP.1.13); two Workers rebuilding at once, which is idempotent.
- **Recorded:** the migration is not run by an automated test. It was run by hand on SQL Server 2025 (below).

## Verification

- Search: **89 tests pass**, 23 of them the relevance fixtures (`relevance-v1.json`, version 2: 8 new queries for
  ingredients in and out), run against a real `getmeili/meilisearch:v1.60.1`, after the review's fixes.
- The migration, scripted and run on SQL Server 2025 CU9 after `Initial` with an active and a merged ingredient
  seeded: three word rows written from the words column, the merged row's version 0.
- The budget, by hand (the rule in `seo-ssr.md` for a change to the documents), library v3, on this machine (16 cores),
  after the review's fixes; the report is beside this record (`rp-1-15-ingredients/search-load-local.json`):

  | Stage | Rate | Requests | p50 | p95 | p99 |
  | --- | --- | --- | --- | --- | --- |
  | steady (gated) | 20/s | 6,000 of 6,000, 0 errors | 14.4 ms | **31.8 ms** | 49.0 ms |
  | — of which ingredients | | 510 | 13.4 ms | 25.2 ms | |
  | headroom | 50/s | 3,000 | 15.3 ms | 40.9 ms | 88.5 ms |
  | engine's own processing | 20/s | 1,200 | 5.0 ms | 41.0 ms | 91.0 ms |

  A first run, before `EXISTS` was added, gave 39.0 ms at p95 and is discarded.
- Web: `npm run build` is clean; `npm test` passes: the page contract with the new rule, the library and the app
  specs. Prettier is clean on every `.ts`, `.html` and `.scss` this prompt touched.
- The page was looked at in a browser at 1440 and 393 wide, light and dark, served from this build against a stub of
  Search's answer: the running AppHost had built its bundle at start and its Search was not answering.

## Known gaps

- **Not run against a live AppHost** with the new Search, Worker and migration together.
- **Indexing a million recipes takes 4.3 to 4.9 minutes** where it took 1.1: each document now carries its lines'
  phrases. The scheduled job's 100-minute indexing ceiling is far off.
- **No `[OperationLimit]`**, as before (RP.1.13).
