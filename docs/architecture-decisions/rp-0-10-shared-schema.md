# RP.0.10 Shared Ingredient and Recipe Schema Decisions

Decisions taken while publishing the Pantry family's shared canonical ingredient and recipe schema (RP.0.10, PF-04)
from the Catalog service. They continue the numbering of
[`rp-0-9-ingredient-catalogue.md`](rp-0-9-ingredient-catalogue.md). Where the owner chose, the record says so. The
owner approved the design shown before implementation: the package, its versioning and the consumers' upgrade path.

Date: 2026-12-03.

| ID | Decision | Status |
| --- | --- | --- |
| PC-65 | The contract is data: JSON Schema 2020-12 and a vocabulary file, in a content-only package | Decided by the owner |
| PC-66 | What a recipe document holds, and what it never does | Decided |
| PC-67 | Quantities are exact fractions of three kinds | Decided |
| PC-68 | Ingredient keys are the catalogue's, resolved through its public lookup | Decided by the owner |
| PC-69 | Keys are open; the vocabulary file is generated from Catalog's | Decided |
| PC-70 | Semantic versions, a folder per major, frozen releases and a compatibility check | Decided |
| PC-71 | How the other products take it and upgrade | Decided |
| PC-72 | The tests' validator is Corvus.Text.Json.Validator, not JsonSchema.Net | Decided |

## What the other products have today

Read from their repositories before the design, without changing them:

- **PantryPress** (.NET 10, Angular 22, no private feed).
  - **Its ADR 0001** forbids any package, project reference or runtime call from another product into its code.
    CreatorPantry publishes to it through its own versioned "Publish Format" (ADR 0015).
  - **Recipes:**
    - quantities are exact fractions of three kinds: amount, range and to-taste;
    - units are kebab-case codes;
    - ingredients are free text, with no catalogue;
    - there are 15 allergen codes (the US nine and the EU's).
- **CreatorPantry** (.NET 10, Angular 22, no private feed).
  - Its immutable `RecipeSnapshotDocument` is close to a canonical recipe already.
  - Ingredients are keyed by Guid alone.
  - Quantities are stored as decimals, though its parser works in exact fractions.
  - Its unit codes differ from ours (`cup-us`, `floz-us`) and include some we lack (`clove`).

Neither repository mentions PantryCooks or PF-04, and neither has a JSON Schema file.

## PC-65 The contract is data: JSON Schema 2020-12 and a vocabulary file, in a content-only package

**The owner chose** schema files only, over adding C# types to the same package. PantryPress could not use C# types,
and CreatorPantry writes its own mapper to PantryPress's format already.

- **The package:** `src/Services/Catalog/PantryCooks.Catalog.Schema.Contracts/` holds `schemas/v1/` and a README
  for the consumers' engineers.
  - `dotnet pack` makes `PantryCooks.Schema.<version>.nupkg` in `artifacts/packages/`, with no assembly in it
    (`IncludeBuildOutput` false, no compile items, no references).
  - A product that does not use NuGet copies `schemas/v1/` at a version.
- **The files:** `recipe.schema.json`, `ingredient.schema.json`, `vocabulary.schema.json`, `vocabulary.json`, and
  three examples.
  - Each schema stands alone, with no reference between files, so a validator needs only the one file.
  - Their `$id`s are URNs (`urn:pantrycooks:schema:v1:recipe`). `pantrycooks.com` is not registered yet (the
    proposed items in the prompt document), so no URL is hard-coded into an identifier that can never change.
- **Why `.Contracts`:** the project ends in `.Contracts` so that Recipes, when RP.10.25 and RP.10.26 build its
  intake, may reference it as any service references another's contracts (`ServiceBoundaryShapeTests`). It is
  unlike the other Contracts projects in one way: it is the family's external contract, not an internal API or an
  event.
- **Which feed it is published to** is the owner's decision, still to be made. It is listed with the proposed items in
  the prompt document.

## PC-66 What a recipe document holds, and what it never does

Every field is the facts one product needs to hand a recipe to another (`recipe.schema.json`):

- **Always:**
  - `schemaVersion` and `locale`;
  - `source`: the product (`pantrypress`, `creatorpantry` or `pantrycooks`) and its own opaque recipe id;
  - `provenance.aiAssisted`, required so AI help is never left unsaid by omission (RP.10.26's "AI-assisted recipes
    say so");
  - a title, at least one ingredient line and at least one step.
- **When known:**
  - the source's own version, and when it last changed (`updatedAt`, UTC). A receiver applies a copy only when it is
    newer than the one it holds, so a late or repeated copy changes nothing;
  - the public canonical URL, which a syndicated copy points at;
  - a description;
  - a yield of three parts kept separately: the author's wording, the measured batch, the servings;
  - prep, cook and rest minutes;
  - notes;
  - images by URL with their size, role and alt text. Every URL is https with no user name or password in it, which
    the schema refuses, and the README asks for a lasting public URL rather than a signed one;
  - nutrition per serving, which says whether the author entered it or it was estimated and from what, and leaves
    out a value not known rather than send zero.
- **Lines and steps:**
  - A line has a stable local id and `originalText`, the authority (`.claude/rules/recipes.md`). Its structure adds to
    that text: quantity, a unit key or the author's word, an ingredient key, the item as written, a preparation note,
    and whether it is optional.
  - A step has a stable id, text, timers as ISO 8601 durations, and the ids of the lines it uses.
- **Allergens (the owner chose the contains-list only):** `allergenDeclaration.contains` lists what the source says
  the recipe contains. It can only add a warning, and an allergen not listed is not confirmed. PantryCooks works out
  allergens from canonical ingredients itself and keeps every declared one as well. The other two options were
  rejected:
  - leaving allergens out would have dropped a warning an author gave;
  - carrying diet labels would have invited a claim PantryCooks computes for itself.
- **Never:**
  - an account, an author, a household, an email address, or anything about a person. Attribution is PC-39's
    separate contract.
  - a total time, which the receiver adds up;
  - taxonomy terms, which Catalog does not have yet. RP.4.5 adds them, and a property for them is a minor version.

Every object refuses a property it does not name (`additionalProperties: false`), so personal data cannot travel in a
field the schema forgot. `FamilySchemaPrivacyTests` holds both rules: no open object, and no property name about a
person.

## PC-67 Quantities are exact fractions of three kinds

A quantity is `{ "kind": "amount", "value": { "numerator", "denominator" } }`, a `range` with a `low` and a `high`, or
`to-taste`. A line whose amount is not given in structure leaves it out, and its original text says what it is. An
absent quantity therefore means "not structured", never "no amount". A fraction need not be in lowest terms; the
receiver reduces it, so a rule asking for lowest terms is never needed (it would be a narrowing).

- **PantryPress** stores exact fractions, so a decimal form would lose 1/3 on the way in.
- **CreatorPantry's** decimals convert exactly: 0.25 is 1 over 4.
- **Domain arithmetic** (`.claude/rules/recipes.md`, "rational-friendly values") starts from the exact value.

A range's high must be greater than its low. JSON Schema cannot compare two values, so the schema states the rule in
its description, and the receiver refuses a range that breaks it.

## PC-68 Ingredient keys are the catalogue's, resolved through its public lookup

**The owner chose** the public lookup over two alternatives:

- a new route serving the ingredient document;
- a snapshot of the catalogue's keys in the package, which would go stale between releases as editors change the
  catalogue.

A line's `ingredient` is an RP.0.9 key (PC-55: chosen once, never changed). A product resolves its own words to keys
with `GET /api/v1/catalog/ingredients/lookup` and reads one with `GET …/{key}`. A merged key keeps answering, as its
survivor. The key is optional, so a line with only its original text is complete, and PantryCooks' parser (RP.1.8)
resolves it.

`ingredient.schema.json` describes a canonical ingredient as the catalogue holds it:

- its key, state and `mergedInto`;
- its names and synonyms per locale, and its aisle;
- its density in g/ml with a citation. It is an exact decimal string (0.01 to 5, at most six places, no trailing
  zeros), like a unit's size, because conversion is deterministic domain code (`.claude/rules/recipes.md`) and a
  floating-point number would not survive the trip;
- each allergen as `contains`, `does-not-contain` or `not-confirmed`.

PC-61 is written into the schema as three branches:

- `contains` rests on the regulatory list or an editor's review;
- `does-not-contain` rests on an editor's review only;
- `not-confirmed` carries no source.

No route serves this document yet. The public read `GET /api/v1/catalog/ingredients/{key}` answers in the catalogue's
own one-locale API shape, which the README says, so nobody validates it against this schema. `FamilySchemaCatalogueTests` therefore puts every one of the 351 starter
ingredients through the editors' own rules (`IngredientRules.Check`), writes each as a document, and validates it. The
same tests hold the schema's states, allergen answers and sources to Catalog's constants. They also hold its key rule
to `IngredientRules.IsValidKey`, case by case.

## PC-69 Keys are open; the vocabulary file is generated from Catalog's

- **Keys are checked by form, not by list.** A unit, allergen or ingredient key in a document is checked against its
  form (`^[a-z0-9]+(-[a-z0-9]+)*$`), never against an `enum`. A vocabulary key added in 1.1 therefore never makes a
  1.0 reader's validator refuse a document.
- **The readers' rule** (the README's "Reading a document"), for a reader on an older version than the document:
  - a property it does not know is ignored;
  - a key it does not know is unmapped, never absent, and an unknown allergen key holds the recipe for a person to
    review rather than being dropped;
  - a unit the vocabulary lacks is left out by the writer, with the author's word in `unitText`;
  - a value of a closed list it does not know has a rule of its own:
    - a quantity's `kind` leaves the line unstructured, on its original text;
    - an image's `role` or a nutrition `method` drops that image or that nutrition;
    - a `product`, an ingredient `status` or an allergen answer holds the document for a person.

  Closed lists stay closed for a writer, so a writer can never send a value its own version does not know.
- **`vocabulary.json` is Catalog's `CatalogVocabulary` exactly:**
  - 14 units, each with its dimension, its system and its exact size as a decimal string, so no precision is lost
    to a reader's floating point;
  - the nine allergens, the eight diets and the 13 aisles;
  - words per locale.
- **Held by a test:** `The_vocabulary_file_is_the_catalogues_vocabulary` fails when the two differ, and
  `UPDATE_FAMILY_VOCABULARY=1` regenerates the file. Every key in the examples is a vocabulary or starter-catalogue
  key.

## PC-70 Semantic versions, a folder per major, frozen releases and a compatibility check

`<Version>` in the project is the contract's semantic version, and a document's `schemaVersion` is its major and minor.
Each schema accepts only its own major.

- **Patch:** words only (titles, descriptions, a unit's label).
- **Minor:** an addition (an optional property, a vocabulary key, a looser limit, a `oneOf` branch appended).
- **Major:** a break (a property removed or renamed, one made required, a type, pattern or limit narrowed, a value or
  key removed, a unit's size or dimension changed, an `$id` changed).

How it is enforced:

- **Every version is compared with the release before it**, whether or not it is frozen itself, so freezing a
  version with `RELEASE_FAMILY_SCHEMA=1` never makes a break acceptable.
- **Released versions are frozen** in `PantryCooks.Catalog.Tests/FamilySchema/Released/<version>/`. A release is
  frozen with `RELEASE_FAMILY_SCHEMA=1`, which never rewrites one already there. 1.0.0 is frozen in this change.
  `The_current_version_is_released` fails until the version being shipped is frozen.
- **The version rules** (`ContractReleases`) fail when:
  - a released version's files change;
  - something breaks within a major;
  - an addition did not move the minor;
  - the version is behind a release;
  - an older major is not still shipped exactly as released.
- **A new major is published beside the old one** (`schemas/v2/` with `schemas/v1/`). PantryCooks accepts both
  for a stated window and retires the old one by a decision record, as events are (`.claude/rules/messaging.md`).
- **The comparison** (`SchemaCompatibility`) understands exactly the keywords the schemas use, and reports any other
  as breaking. `Every_schema_uses_only_keywords_the_compatibility_check_judges` refuses an unknown keyword before it
  is ever released.
  - `oneOf` branches are matched by position. An appended branch is an addition only when every branch is told
    apart by one required property's constant and the new branch's constant is new. Otherwise it is a break, because a
    document an old branch accepts could match the new one too, and `oneOf` would refuse it.
  - A vocabulary term's words are compared per locale: words removed in a locale are a break, words added are an
    addition, words corrected are editorial. A key listed twice is a break.
  - A subschema the comparison cannot judge (a boolean schema, a tuple of items, `additionalProperties` as a schema)
    is reported as a break, never thrown.
  - The rule is the writer's: within a major, everything an older version accepted is still accepted, because
    documents travel into PantryCooks from products on older versions. Readers ignore properties they do not know.

## PC-71 How the other products take it and upgrade

- **To start:** a product pins a package version, or copies `schemas/v1/` at that version, and writes its own mapper.
  It validates what it writes with any 2020-12 validator. The README gives the mapping notes for each product (unit
  codes, decimals to fractions, free-text items, allergen codes beyond the nine).
- **Minor and patch releases** need no change.
- **A major release** runs beside the old one for the window PantryCooks announces.
- **Their side is out of bounds here.** Each product adopts the schema by a record of its own, in its own
  repository. PantryPress's ADR 0001 is not in the way, because a data contract is not code.
- **The transport** (who calls whom, with what key, and the attribution contract) is RP.10.25's and RP.10.26's.

## PC-72 The tests' validator is Corvus.Text.Json.Validator, not JsonSchema.Net

The tests validate with an independent 2020-12 implementation, as another product would. They use it to check:

- each schema against the 2020-12 meta-schema;
- that `format` is asserted;
- that each example passes;
- that every broken document is refused.

- **Not JsonSchema.Net.** Its 9.x binaries are distributed under an "Open Source Maintenance Fee" agreement, which
  asks a fee of organisations with revenue of US$10,000 a year or more. That is the owner's decision to take, not a
  test dependency's.
- **Corvus.Text.Json.Validator 5.8.13** (Apache-2.0) runs in the tests alone.
  - Its sibling package carries an analyzer (CTJ001) that would have every JSON property name in the project written
    as a UTF-8 literal, existing tests included.
  - The test project removes that one analyzer from its compilation and names why.

## Review

`@api-contract-checker` read the change after it was built. It found five blockers, and all are fixed:

- **A release could be frozen over a break.** The rules compared a frozen version only with its own frozen copy, so
  freezing a breaking 1.1.0 made it pass. Every version is now compared with the release before it as well.
  `Freezing_a_version_never_makes_a_break_acceptable` holds this.
- **An appended `oneOf` branch was always an addition.** A branch overlapping an old one (a second `amount`) would
  have made 1.0 documents match two branches and be refused. It is now a break unless a new constant tells it apart
  (PC-70).
- **Closed lists had no reader rule.** The README promised readers tolerance but said nothing about a `kind` or a
  `role` they do not know. An unknown quantity kind could have turned "2 cups" into a line with no amount. The rules
  are now written (PC-69), and an absent quantity means "not structured" (PC-67).
- **Density was a floating-point number**, against the exact-decimal rule the vocabulary keeps. It is an exact
  decimal string now, before 1.0 leaves PantryCooks.
- **The README sent consumers to `GET …/ingredients/{key}` for the ingredient document.** That route answers the
  catalogue's own shape. The README says so now.

Warnings applied:

- vocabulary words compared per locale, and a key listed twice reported as a break;
- unjudged subschemas reported rather than thrown, with the keyword check running on the frozen releases too;
- URLs with a user name or password refused, and the rules for opaque ids, signed URLs and free text written down;
- `source.updatedAt` added, so copies can be ordered;
- receivers reduce fractions;
- the recipe's `ingredient` key has the catalogue's two-to-sixty length;
- the meta-schema test runs with file and network resolution off;
- a test that a measured batch's quantity never drifts from a line's;
- the gaps below.

Declined, with the reason:

- **Checksums of the frozen releases.** A release is frozen in git, and the rules compare every version with the one
  before it, so a release changed in place fails against its predecessor or is visible in the diff. A checksum file
  would be changed in the same commit.
- **Pinning the rules stated in descriptions in a test.** No test can tell a reworded rule from a reworded sentence.
  The README says instead that a change in a stated rule is a major version, and the review of the release diff
  judges it.
- **Testing the package layout by packing in a test.** It was packed and listed by hand for 1.0.0 (below), and a
  layout change is a change to the project file, which is reviewed.

## Known gaps, accepted for now

- **Nothing in PantryCooks writes or reads these documents yet.** Recipes does not exist. RP.10.25 and RP.10.26 build
  the intake, and the end-to-end proof that a document from each product lands as a recipe.
- **No feed and no licence.** The package is packed locally. Which feed it goes to, and the licence it carries, are
  the owner's to choose before another product depends on it.
- **Rules stated in words that the receiver enforces.** Some cannot be written in JSON Schema at all:
  - a range's high above its low.

  Others could be, but only with `not` or `if`, which the comparison does not judge and the schemas therefore do not
  use:
  - `mergedInto` present exactly when the state is `merged`;
  - a step's `uses` and an image's `stepId` naming ids that exist;
  - each line and step id unique;
  - one `names` entry per locale, with `en-US` among them;
  - each allergen answered at most once;
  - an estimated nutrition naming its `source`.
- **No oven temperature in structure.** A temperature is in the step's text, so PantryCooks' temperature conversion
  cannot act on it yet. A structured temperature is an addition (a minor version).
- **The caps** (500 characters a line, 200 lines a group, 30 groups) are set from the two products' models, not
  measured against their data. Raising one is a minor version; lowering one would be a break.
- **Units the vocabulary lacks** (clove, pinch, can, package) travel as the author's word. Adding one is a Catalog
  change (PC-63) and a minor version.
- **PantryPress's six EU allergen codes** have no key. Adding allergen terms is a Catalog decision.
- **The other products' adoption** needs a record in each of their repositories.
