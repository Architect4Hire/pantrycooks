# PantryCooks.Schema — the Pantry family recipe and ingredient schema

The shared canonical ingredient and recipe schema of PantryCooks, PantryPress and CreatorPantry (PF-04). PantryCooks
publishes it; the other two read it. It is **data only**: JSON Schema 2020-12 documents and a vocabulary file, with no
assembly and no dependencies, so any product can use it whatever it is built with.

## What is in it

```text
schemas/v1/
├── recipe.schema.json        urn:pantrycooks:schema:v1:recipe
├── ingredient.schema.json    urn:pantrycooks:schema:v1:ingredient
├── vocabulary.schema.json    urn:pantrycooks:schema:v1:vocabulary
├── vocabulary.json           the keys: units, allergens, diets, aisles
└── examples/                 a PantryPress-style recipe, a CreatorPantry-style recipe, an ingredient
```

Each schema stands alone (no reference between files), so a validator needs only the one file.

- **A recipe** is one recipe as one product hands it to another.
  - **Text:** title, description, notes.
  - **Source:** the product, its own opaque recipe id and version, when it last changed, and the public canonical
    URL.
  - **`provenance.aiAssisted`:** required, so AI help is never left unsaid.
  - **Yield:** the author's wording, the measured batch and the servings, kept separately.
  - **Times:** prep, cook and rest minutes.
  - **Ingredient groups and their lines.**
  - **Step groups and their steps.**
  - **Nutrition per serving:** with its method and source.
  - **Allergen declaration:** what the source says the recipe contains.
  - **Images:** the source's own picture URLs.
- **An ingredient** is one canonical ingredient as the PantryCooks catalogue holds it.
  - Its key, state, and names and synonyms per locale.
  - Its aisle, and its density in g/ml as an exact decimal string.
  - What is known about each major allergen.
- **The vocabulary** has every key a document may use:
  - 14 units, each with its dimension and its exact size in g or ml;
  - the 9 major food allergens of FD&C Act §201(qq);
  - 8 diet labels;
  - 13 aisles.

  The PantryCooks catalogue generates it; its keys are the catalogue's own.

## The rules a document keeps

- **The author's text is the authority.** Every ingredient line has `originalText`, exactly as written. `quantity`,
  `unit`, `ingredient`, `item` and `preparation` add structure; they never replace the text, and a receiver never
  rebuilds the text from them.
- **Quantities are exact.** An amount is a fraction of two integers: 1 1/2 is `{ "numerator": 3, "denominator": 2 }`.
  There are three kinds:
  - `amount`, which has a `value`;
  - `range`, which has a `low` and a `high` (the high greater than the low);
  - `to-taste`.

  A decimal converts exactly: 0.25 is 1 over 4. A fraction need not be in lowest terms; the receiver reduces it.

  A line whose amount is not given in structure leaves `quantity` out, and its original text says what it is
  ("salt", "a knob of butter"). An absent `quantity` means "not structured", never "no amount".
- **Keys are open.** A unit, allergen or ingredient key is checked by its form, not against a closed list, so a newer
  vocabulary never makes an older document invalid. Two cases:
  - **A key you do not know:** treat it as unmapped, never as absent.
  - **A unit the vocabulary lacks** ("clove", "pinch"): leave `unit` out and keep the author's word in `unitText`.
- **Ingredient keys come from the PantryCooks catalogue.** Its public reads answer what a phrase or key means:
  - `GET /api/v1/catalog/ingredients/lookup?q=red%20onions&locale=en-US` gives the key a phrase means, or none.
  - `GET /api/v1/catalog/ingredients/{key}?locale=en-US` reads one ingredient.

  Both answer in the catalogue's own API shape, one locale at a time. They are **not** `ingredient.schema.json`
  documents, and no route serves that document yet. A merged ingredient's key keeps answering, as the ingredient it
  was merged into. `ingredient` is optional: a line with only its original text is a complete line, and PantryCooks
  resolves it.
- **Allergens only ever add a warning.**
  - In a recipe, `allergenDeclaration.contains` lists what the source says the recipe contains. An allergen not
    listed is **not confirmed**, never "free of". The receiver works out allergens from canonical ingredients itself
    and keeps every one declared as well. A receiver that meets an allergen key it does not know holds the recipe
    for a person to review rather than drop the key.
  - In an ingredient, `does-not-contain` always rests on an editor's review (the law names what a food is made from,
    never what it is free of), and `not-confirmed` has no source.
- **No personal data.** No document carries an account, an author, a household, an email address or anything else
  about a person, and every object refuses properties it does not name. Attribution of a creator is a separate
  contract, agreed when accounts are linked (PantryCooks PC-39). The structure guarantees this; the text is the
  author's. A source does the rest:
  - `recipeId` and `version` identify the recipe, never derived from an account or a person;
  - every URL is a lasting public https URL, with no user name or password (the schema refuses one) and no signed or
    expiring query string;
  - descriptions, notes and steps carry recipe text, not a reader's or customer's details.
- **Copies are ordered by `source.updatedAt`.** A receiver applies a copy only when it is newer than the one it holds,
  and applying the same copy twice changes nothing. Without `updatedAt`, copies are applied in the order they arrive.
- **Total time is not carried.** The receiver adds prep, cook and rest.
- **Nutrition is informational.** A value not known is left out, never sent as zero; diets are labels, never advice.

## Versions

The package version is the contract's semantic version, and each document says the version it was written to in
`schemaVersion` (`"1.0"`: major and minor).

| Change | Version |
| --- | --- |
| Words only: a title, a description, a unit's label | patch, 1.0.**1** |
| An addition: an optional property, a vocabulary key, a looser length or count limit, a new kind of quantity | minor, 1.**1**.0 |
| A break: a property removed or renamed, one made required, a type changed, any pattern or format changed, a key removed, a meaning changed | major, **2**.0.0 |

A rule stated in words (a description, or this README) changes meaning only by a major version, even though no
validator can see it.

- **Within a major, nothing ever accepted is refused again.** A document written to 1.0 is valid against every 1.x.
- **Writers validate strictly; readers are tolerant.** A product writes only what its version of the schema accepts.
  A product on an older minor that reads a newer document follows "Reading a document" below, rather than validating
  it against its older copy and refusing it.
- **A new major is published beside the old one.** `schemas/v2/` arrives with `schemas/v1/` still in the package,
  unchanged. PantryCooks accepts both for a stated window, and retires v1 only by a decision record that names the
  date.
- **A released version never changes.** PantryCooks keeps every release frozen and its tests refuse any change to
  one, any break inside a major, and any addition that did not move the minor.

## Reading a document

A product reading a document whose `schemaVersion` is newer than the schema it has does this:

- **A property it does not know:** ignored.
- **A key it does not know** (unit, ingredient, aisle): unmapped, never absent. An allergen key it does not know holds
  the recipe for a person to review; it is never dropped.
- **A `quantity` of a `kind` it does not know:** treated as not structured. The line stands on its original text
  ("2 cups" stays "2 cups"); it never becomes a line with no amount.
- **An image `role`, or a nutrition `method`, it does not know:** that image, or that nutrition, is ignored.
- **A `source.product` it does not know:** the document is held for a person, never guessed at.
- **In an ingredient, a `status`, an allergen `status` or a `source` it does not know:** that ingredient is held, and
  an allergen it cannot read is not confirmed.

Then it validates what is left against its own schema.

## Upgrading

- **Take a version:** pin the package version, or copy `schemas/v1/` at that version into your repository.
- **Map to it:** each product writes its own mapper from its recipe model to `recipe.schema.json`, and validates what it
  writes against the schema with any JSON Schema 2020-12 validator.
  - **PantryPress:** its fractions and amount, range and to-taste kinds map one to one, and its free-text item goes
    to `item`. Its allergen codes beyond the nine major ones have no key yet.
  - **CreatorPantry:**
    - decimal quantities convert exactly to fractions;
    - its catalogue's ingredients resolve to keys through the lookup;
    - `cup-us` → `cup`, `floz-us` → `fl-oz`;
    - a `clove` keeps the author's word in `unitText`.
- **A minor or patch release:** nothing to change; take it when you want the additions.
- **A major release:** move to `schemas/v2/` within the window PantryCooks announces; until then v1 keeps working.
