---
name: add-recipe-feature
description: Implement PantryCooks recipe data, parsing, versions, taxonomy, diet/allergen tags, scaling, conversion, nutrition, or related domain behavior.
---

# Add a Recipe Feature

Read `.claude/rules/recipes.md` first.

1. Identify the recipe fields and the state affected (draft, submitted, published version, private import or AI
   variant), and whether the change creates a new version for review.
2. Preserve author-entered ingredient and instruction text. Parsed quantities, units and canonical ingredients are
   additive and carry a confidence; low confidence goes to a person.
3. Put scaling, conversion, rounding, nutrition and diet/allergen computation in deterministic domain code with the
   shared versioned rounding table, so web, SSR and apps agree.
4. Never convert across dimensions without the ingredient's density; never infer allergen absence from missing data.
5. Keep slugs stable and redirect renames; keep schema.org output in step (`.claude/rules/seo-ssr.md`).
6. Recompute dependent data (tags, nutrition, search index via the outbox, pantry-match inputs) on change.
7. Add tests for fractions, ranges, discrete items, "to taste", density conversion, unknown allergens and versioning.

For AI involvement, also use `add-ai-capability`: output is a labeled proposal and never silently changes recipe facts.
