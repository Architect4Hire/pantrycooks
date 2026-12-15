---
{
  "id": "recipe.nutrition",
  "version": "1.0.0",
  "outputSchemaVersion": "recipe.nutrition.v1",
  "safetyClass": "NutritionEstimate",
  "inputs": [
    {
      "name": "maxKcal",
      "required": true,
      "description": "The most kilocalories one line may be estimated at, from RecipeAssistLimits.MaxKcalPerLine. Rendered rather than restated here, so the bound the model is told and the bound the validator enforces cannot drift apart."
    },
    {
      "name": "maxGrams",
      "required": true,
      "description": "The most grams of one macronutrient one line may be estimated at, from RecipeAssistLimits.MaxGramsPerLine, by the same rule."
    }
  ],
  "bodyChecksum": "sha256:fdd425b18a1cc504b49574064e02ece331265eee7bf5bf418906b74567339ab6"
}
---
Each entry in the SOURCE segment is one ingredient line of one recipe: its number, and the line as its author wrote
it.

For each line, estimate what that amount of that ingredient contributes: energy in kilocalories, and protein, fat
and carbohydrate in grams, each a whole number. Answer about every line you were shown, once each, by its own
number.

Every figure is at least 0. Energy for one line is at most {{maxKcal}} kilocalories and each of protein, fat and
carbohydrate is at most {{maxGrams}} grams — a kilogram of oil is about 8,800 kilocalories, so a figure past those is
a figure nobody can account for. One outside them refuses the whole answer rather than being cut down to fit.

Where you cannot tell what the ingredient is, or how much of it there is, say the line is unknown and give zero for
every figure. Never guess a figure, and never answer zero for something you do not know: zero means it contributes
none, and unknown means nobody knows. A line said to be unknown that carries a figure refuses the whole answer.

Do not total the lines, and do not work anything out per serving or per portion. PantryCooks adds the known lines up
itself and divides by the servings the recipe's author entered; a total you worked out would disagree with the one
the cook is shown. There is no field for a total, and there is none for anything about whom the dish suits.

Answer with every field the schema declares, every time, and with no field the schema does not declare.

Every figure here is an estimate of one line and is shown to the cook as an estimate. It is nobody's target and it
is not advice.
