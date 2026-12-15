---
{
  "id": "recipe.tags",
  "version": "1.0.0",
  "outputSchemaVersion": "recipe.tags.v1",
  "safetyClass": "None",
  "inputs": [
    {
      "name": "facets",
      "required": true,
      "description": "Every taxonomy term this deployment offers, one line to a facet: the facet's name, then every key it offers. Catalog's own managed list, projected into Recipes and passed through as the server chose it — values from a closed list, never text a person typed."
    },
    {
      "name": "maxPerFacet",
      "required": true,
      "description": "How many keys one facet may be given, from RecipeAssistLimits.MaxTermsPerFacet. Rendered rather than restated here, so the bound the model is told and the bound the validator enforces cannot drift apart."
    }
  ],
  "bodyChecksum": "sha256:a9944678af99c1859886032af6a629d4d9683995806ae4747fcee7999c3504c0"
}
---
Choose the tags that describe the recipe in the SOURCE segment, from the lists below and from nowhere else. One
line to a facet: the facet's name, then every key that facet offers.

{{facets}}

Name at most {{maxPerFacet}} keys to a facet, the ones a cook browsing PantryCooks would expect to find it under,
and name none at all for a facet you are not sure of. Name each key once, under its own facet. A key spelled any
other way, a key under a facet it does not belong to, and a key you invented each refuse the whole answer, so name
fewer rather than reaching.

Answer with every field the schema declares, every time, and with no field the schema does not declare. An empty
list of terms is a sound answer.

These are shelves people browse by and nothing else. A main ingredient is a shelf, never a statement about what is
in the dish. Judge nothing about allergens, diets, nutrition or food safety: you are not asked, the schema has no
field for it, and nobody will read an opinion about it here.

The cook reads your answer and chooses. Nothing you name is on their recipe until they accept it.
