# RP.1.9 Diet and Allergen Tag Decisions

Decisions taken while computing a recipe's diet tags and allergen flags from its canonical ingredients, recomputing
them on edit, and letting a moderator override one with a reason (RP.1.9, RC-07). They continue the numbering of
[`rp-1-8-ingredient-parser.md`](rp-1-8-ingredient-parser.md). The owner approved the rule per tag, the unknown-status
handling and the override before implementation, and chose on three questions: where the diet facts come from
(Catalog, per ingredient, with a starter review), what low-carb and high-protein are before nutrition exists (not
confirmed, a moderator's override only), and how "audited" is met before RP.3.1 (an append-only record in Recipes now).
A fourth question — whether the ingredient editor page gains the diet answers — was left open, and the page gained them
(PC-153).

Date: 2026-12-07.

| ID | Decision | Status |
| --- | --- | --- |
| PC-149 | Every tag is computed from the ingredients on every read; anything unknown is "not confirmed", never "free of" | Decided |
| PC-150 | Low-carb and high-protein are not confirmed until nutrition per serving exists; a moderator may set them | Decided by the owner |
| PC-151 | A moderator overrides one tag with a reason; a permissive override never overrules a known fact and lapses when the lines or their facts change | Decided |
| PC-152 | An append-only override record in Recipes until RP.3.1's admin audit log | Decided by the owner |
| PC-153 | Catalog answers each ingredient for vegetarian, vegan and gluten-free; dairy-free is the milk allergen | Decided by the owner |
| PC-154 | The starter diet review: 341 ingredients answered, conservatively, loaded once onto unanswered ones | Decided by the owner |
| PC-155 | Ingredient facts travel on `Catalog.IngredientChanged.v1`, by a reviewed exception to the event guard | Decided |
| PC-156 | What this prompt leaves to others | Decided |

```text
Catalog   IngredientDiets (IngredientId, DietKey → Diets) · Status suitable | not-suitable · Source editor-review · Citation
          POST/PUT /api/v1/admin/catalog/ingredients   + diets[] (a save without it keeps the answers; [] clears them)
          GET  /api/v1/catalog/ingredients/{key}       + diets[] — all three, unanswered ones not-confirmed
          Catalog.IngredientChanged.v1 + allergens[{ allergen, status }] + diets[{ diet, status }]   (optional)
          starter-diets.json (diets-2026.12.1), loaded once after the starter catalogue

Recipes   Ingredients + HasFacts · IngredientAllergens · IngredientDiets          the projection's facts
          RecipeTagOverrides (RecipeId, Tag) · State · Reason · LinesFingerprint · ModeratorAccountId? · SetAt
          RecipeTagAuditEntries  Id · RecipeId · Tag · Action · FromState · ToState? · Reason · ActorAccountId? · At
          GET  /api/v1/recipes/{slug}                       + tags { diets[], allergens[] }: { key, name, state, basis }
          GET  /api/v1/admin/recipes/{id}                   + tags: + computedState · lineIds · needsNutrition · override
          PUT  /api/v1/admin/recipes/{id}/tags/{tag}        Moderator: { version, state | null, reason }
          GET  /api/v1/admin/recipes/{id}/tags/audit        staff: every override set or cleared, newest first
```

## PC-149 Every tag is computed from the ingredients on every read; anything unknown is "not confirmed"

A line is **known** for a tag only when all four hold: its parse is trusted (`parsed` or `confirmed`, PC-145), it names
a canonical ingredient, the projection holds Catalog's answers for that ingredient, and one of them is about the tag.
Everything else is **unknown**: a line not yet parsed, one waiting for a person, one whose ingredient has no answer for
the tag, and **one a person confirmed as naming no ingredient** — "no ingredient" cannot tell wooden skewers from a food
the catalogue lacks, and treating it as harmless would let confirming "lemon juice" as no ingredient make a recipe free
of everything. A moderator's override is how skewers are settled.

| Tag | Answer | When |
| --- | --- | --- |
| Each of the nine allergens | `contains` | Any known line's ingredient contains it — an optional line too, because a cook may add it. |
| | `does-not-contain` | There is at least one line, and every line is known not to contain it. |
| | `not-confirmed` | Otherwise. |
| Vegetarian, vegan, gluten-free | `not-suitable` | Any known line's ingredient does not suit it. |
| | `suitable` | There is at least one line, and every line is known to suit it. |
| | `not-confirmed` | Otherwise. |
| Dairy-free | | The milk allergen's answer in effect, computed or overridden: contains is not suitable, does not contain is suitable (PC-153). Never overridden itself. |
| Low-carb, high-protein | `not-confirmed` | Always, until nutrition per serving (PC-150). |

The tags are **worked out on every read and stored nowhere**, as total time is (PC-122): an edit to a line, a parse a
person confirms, an answer Catalog changes and a merge all show on the next read with nothing to keep in step. Each tag
carries the lines behind it — those that make it `contains` or `not-suitable`, or those nothing is known about when it
is `not-confirmed` — so an editor sees what to fix. A recipe with no lines is not confirmed for anything.

The rules are deterministic code, never a model (`.claude/rules/ai.md`). The labels are the catalogue's own words for
each diet and allergen, and say nothing about health: `does-not-contain` means no ingredient is made from it, and
cross-contact is not assessed. A page that shows the tags (RP.1.10) says so.

## PC-150 Low-carb and high-protein are not confirmed until nutrition exists

Both depend on amounts per serving, which RC-08's nutrition (RP.10.11, v1) computes. Until then they are always
`not-confirmed`, flagged `needsNutrition` for editors, and a moderator may set either by an override. High-protein is not
one of Catalog's diets: the key is Recipes' own, beside Catalog's eight; pescatarian, keto and paleo, which Catalog has,
are not computed — RC-07 names six tags.

## PC-151 A moderator overrides one tag with a reason; a permissive override never overrules a known fact

`PUT /api/v1/admin/recipes/{id}/tags/{tag}` — the `Moderator` role's alone, from the recipe's version — sets a state the
tag's kind has (an allergen's three, a diet's three) or clears the override with `state: null`. A reason is required
either way, at most 500 characters. Each set or clear moves the recipe's version and is recorded (PC-152); clearing an
override there is none of writes and records nothing. A caller with no account is a defect and throws: no override is
ever recorded without the person who made it.

An override that tells a cook they may go ahead — `does-not-contain`, `suitable` — is **refused**:

- over a tag the ingredients are **known** to be against (`contains`, `not-suitable`). That is a fact about a food, and
  it is corrected where it lives — Catalog's answer, or the line's parse — never overruled on one recipe;
- for a diet the allergens in effect contradict: vegan while milk, eggs, fish or shellfish is `contains`; vegetarian
  while fish or shellfish is; gluten-free while wheat is — the rule Catalog holds each ingredient to (PC-153);
- for **dairy-free**, which is never overridden: it follows milk's state in effect, so overriding milk moves both and
  the two can never disagree.

It is allowed over `not-confirmed`: that is what it is for — wooden skewers, a line confirmed as naming no ingredient.

A permissive override holds **only for what it was made against**: it stores a fingerprint of the recipe's lines (each
line's id, text, parse status and ingredient) **and of what Catalog says about each line's ingredient** (whether it has
answers, and every allergen and diet answer). A read treats it as **lapsed** and shows the computed state when the
fingerprint differs, when the computed state has become known against it, or when the allergens in effect have come to
contradict it. A lapsed override stays visible to staff. Any other override — `contains`, `not-suitable`,
`not-confirmed` — only adds caution, and holds until cleared.

A visitor's read carries each tag's state and whether it was computed or overridden, never who or why. Reading the
editors' routes is now the `Moderator`'s too, because an override names the version read; every write there stays one
role's alone.

## PC-152 An append-only override record in Recipes until RP.3.1

The owner chose to record every override now rather than wait for AD-09's admin audit log (RP.3.1).
`RecipeTagAuditEntries` holds each set or clear — the tag, what a reader saw before, what was set, the reason, who and
when — and no route changes or deletes a row; it has no foreign key to the recipe, so it outlives what it is about.
Staff read it newest first at `…/tags/audit`. RP.3.1 takes the rows over.

The record and the overrides name a moderator, so both are account data: an account's deletion **anonymizes** them —
the rows stay, the recipe's, and lose whom they name — in the same erasure that clears a recipe's author (PC-137).

## PC-153 Catalog answers each ingredient for vegetarian, vegan and gluten-free

Catalog had diet words but no ingredient said what it was. Each ingredient now has an answer per diet, shaped as its
allergen answers are (PC-61): `suitable` or `not-suitable`, source `editor-review` (the law answers no diet), and a
citation; a diet with no answer is not confirmed. Only three diets are answered: **dairy-free is the milk allergen's
answer**, so the two can never disagree, under an override too (PC-151); low-carb, keto and paleo depend on amounts; pescatarian is not needed yet.

An answer may never say less than the allergens: vegan and made from milk, eggs, fish or shellfish, vegetarian and made
from fish or shellfish, gluten-free and made from wheat, and vegan but not vegetarian are each refused under `diets`. A
merge whose two ingredients disagree about a diet, or whose answers together would contradict the merged allergens, is
refused with `catalog.ingredient.merge_diets.conflict` (a reviewed state conflict, no retry); otherwise the survivor takes
the answers it lacks. A save that leaves `diets` out keeps the ingredient's answers, so a client that predates them
cannot clear them; `[]` clears them.

The ingredient editor page gained a Diets section beside Allergens — each diet's answer and what it rests on — so a
starter answer an editor disagrees with can be corrected without the API.

## PC-154 The starter diet review

`tools/catalog-starter/diets.mjs` writes `starter-diets.json` from explicit tables: every one of the 351 starter
ingredients is classified, or the run stops. It is conservative — an answer only where the food itself settles it —
and leaves a diet unanswered wherever a brand, a process or a tradition decides: rennet in hard cheeses (Parmesan, made
with calf rennet by its own rules, is not vegetarian), bone char in white sugar, fining in wine and beer, oats grown
beside wheat, sauces whose recipes vary, lard in refried beans and some tortillas. It never says less than the
allergens. The result: 341 ingredients with at least one answer — 271 vegetarian, 239 vegan, 276 gluten-free suitable;
44, 77 and 28 not suitable — and 10 with none.

It loads once per version (`diets-2026.12.1`), after the starter catalogue, onto each ingredient with that key that has
no diet answer yet and has not changed since the answers were checked — an editor's answer is never overwritten — each
held to the editors' rules, its own allergens included, and each with its event in the same save.

## PC-155 Ingredient facts travel on `Catalog.IngredientChanged.v1`, by a reviewed exception to the event guard

The event and the internal read gained `allergens[]` and `diets[]` as optional fields (PC-141 designed them in):
every answered allergen and diet, an unanswered one left out. Recipes' projection stores them, with `HasFacts`: a row a
message from before RP.1.9 wrote has no answers — nothing known, not confirmed — and a later copy of the **same**
version that carries them is applied, so the startup backfill fills the facts of every existing ingredient without
waiting for its next change. A merged ingredient is judged by its survivor's facts.

An answer the projection cannot hold — a key or a status missing or too long, or a key given twice — is **dropped**, and
reads as nothing known about that tag: not confirmed. It never makes the whole message unprojectable, which would leave
the older version's answers in force, and those may say "free of" what the newer version does not.

**The event guard is narrowed, not loosened.** `EventContract.Differences` refuses any message field whose name
contains "allergen" or "diet", which keeps a *member's* diets and allergens inside Identity and Household
(`.claude/rules/tenancy.md`). An ingredient's facts are platform reference data — a fact about a food, with no account,
household or person in it — which the rule allows and the guard's word-match cannot tell apart. The guard gained a
`reviewedReferenceFields` list that a service's own test names field by field (`Catalog.IngredientChanged.v1.Allergens`,
`….Diets`), with the reason beside it; every other field with those words in any service's events is still refused. The
fields were not renamed to slip past the guard.

## PC-156 What this prompt leaves to others

- **The recipe page** shows the tags in RP.1.10 (RC-12), with the words "from its ingredients — not a guarantee".
- **schema.org `suitableForDiet`** is RP.1.12's (NF-06), from `suitable` tags only.
- **Search's diet and allergen facets** (SR-03) need the tags on `RecipeVersionPublished`, which arrives with its first
  subscriber; Search must re-index when Catalog changes an answer, since the tags are computed.
- **A moderator screen** for overrides, and moving the record into RP.3.1's admin audit log.
- **A syndicated recipe's `allergenDeclaration`** (PF-04) only adds warnings; PF-02/PF-03's intake keeps it.
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.

## Review

`@test-gap-analyzer` read the change after it was built and ranked thirteen items. **Six were defects and are fixed**,
each with a test that fails without the fix:

- **A "free of" override survived a Catalog correction**: the fingerprint covered the lines and not the facts. It now
  covers both (PC-151). A test changes an ingredient's answers without making the overridden tag known against, so it
  fails when the facts are left out of the fingerprint.
- **A moderator could override a known `contains` to `does-not-contain`** — peanut butter, free of peanuts. Refused,
  and lapsed at read should it ever arise (PC-151).
- **Dairy-free and milk could disagree** once milk was overridden. Dairy-free now follows milk in effect and is never
  overridden itself.
- **A diet override could contradict an allergen** (vegan with milk). Refused, and lapsed at read.
- **One unusable answer in a newer Catalog message threw out the message**, leaving the older answers in force. The
  answer is now dropped (PC-155).
- **An override could be recorded without an actor** when the caller's account did not parse. It now throws.

**Three gaps are closed with tests:** a `Moderator` reads the editors' routes and is refused every write there; a
public read of an overridden tag carries no reason, actor or override; a moderator reads the record.

**Four are recorded**, below: no tag event for Search, gluten-free unchecked against barley and rye, a low-carb or
high-protein override that rests on opinion, and no test with a lagging survivor. The thirteenth item confirmed that the
starter generator reproduces `starter-diets.json` byte for byte.

The reviewer also asked whether a permissive override over `not-confirmed` breaks "unknown is never free of". It is the
design the owner approved: an unknown line stays not confirmed until a person — a moderator, with a reason, on the
record — settles it, and the override lapses the moment the lines or their facts change.

## Known gaps

- **No tag event.** An override, a clearing and a Catalog answer that changes a tag publish nothing from Recipes.
  Search's diet and allergen facets (RP.1.13, RP.1.15) must re-index on all three; the tags are computed, so the event
  is designed with its first subscriber.
- **An override moves the recipe's version**, so an editor's save that read the version before it is refused as stale
  and must read again.
- **Gluten-free cannot be checked against barley or rye.** The nine allergens name wheat only, so Catalog's
  contradiction rule cannot catch a gluten-free answer on barley; the starter review answered them by hand.
- **A low-carb or high-protein override rests on a moderator's judgement**, with no nutrition behind it (PC-150, the
  owner's choice). It is a diet label, not a health claim, and RP.10.11 replaces it with figures.
- **A dead-lettered newer version** leaves the older answers in force until it is replayed, as any projection does.
- **Merge lag** is safe by construction (a survivor only gains answers it lacks) and has no test with a lagging
  survivor.
- **The journey was extended but not run**: it needs Docker and `aspire run` stopped. It now reads the journey
  recipe's tags against the real starter catalogue.
