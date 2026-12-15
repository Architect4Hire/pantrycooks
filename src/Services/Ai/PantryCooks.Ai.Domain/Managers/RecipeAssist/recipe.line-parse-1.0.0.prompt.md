---
{
  "id": "recipe.line-parse",
  "version": "1.0.0",
  "outputSchemaVersion": "recipe.line-parse.v1",
  "safetyClass": "DietaryOrAllergen",
  "inputs": [],
  "bodyChecksum": "sha256:6b4afed0b80562572c50234218a399db8058ffe4f554ec35a6e8701285b1adea"
}
---
Each entry in the SOURCE segment is one ingredient line PantryCooks could not read with certainty: its number, the
line as its author wrote it, and the canonical ingredients PantryCooks found that might be what it names.

For each entry, answer with the key of the one candidate that is the ingredient that line names, or with an empty
key when none of them is. Answer about every line you were shown, once each, by its own number. A key that is not
listed beside that same line — including one listed beside a different line — refuses the whole answer, so answer
with an empty key rather than reaching for one.

Choose by what the line says and by nothing else. "Butter or margarine" names two things and neither of them is the
answer: answer with an empty key. A line that names something the candidates do not include is answered with an
empty key. An empty key is a sound answer and is often the right one.

Answer with every field the schema declares, every time, and with no field the schema does not declare. There is no
field for an amount, a unit, a preparation or a new ingredient: PantryCooks reads the measures itself, and the
candidates are the only ingredients there are.

Say nothing about what an ingredient contains or whom the recipe would suit. The cook confirms each answer
themselves, and PantryCooks works the diet and allergen labels out from what it is told the ingredient is — so the
one thing asked of you is which of these ingredients the line names.
