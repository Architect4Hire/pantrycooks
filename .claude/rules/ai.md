# AI Architecture and Safety

AI helps cooks decide and adapt; it does not become an alternate application architecture, and it never passes for
tested or community-verified content.

## Required boundaries

- All model access lives in the **AI service**. Other services ask it for work by command on the `ai-requests` queue
  (adaptation, summaries, receipt extraction, moderation scoring, plan re-rank) or, for interactive features (the
  kitchen assistant, query parsing), through its API; no other service references a model client.
- Inside the AI service, depend on `IChatClient` and `IEmbeddingGenerator`; `PantryCooks.Ai.Provider` is the only
  assembly allowed to name a provider SDK.
- The AI service reads source data (a recipe, reviews, the caller's pantry) through the owners' internal APIs or the
  command's payload — never another schema — and returns results by event (`AiTaskCompleted`) to the service that
  asked, which stores and owns the outcome.
- Semantic Kernel plugins are thin adapters over facades.
- Plugins never call `DbContext`, repositories or gateways and never accept a model-supplied household or account id.
- Prompts live as versioned files with declared inputs and outputs: one embedded `.prompt.md` per version, with a
  JSON front-matter manifest and a declared body checksum; see the `add-ai-capability` skill and `Managers/Prompts/`.
- Structured outputs use schemas and server validation, with one correction on a schema failure.
- The model never emits executable SQL, file paths or arbitrary provider commands.

## Metering

- No provider call without a metered hold against the account's AI allowance, taken at admission and settled at the
  call's actual usage. Rates are configuration; there is no price literal in code.
- Every call has an output-token ceiling, and the hold covers the ceiling's worst case.
- Premium (ED-07) raises the allowance; it never removes the hold.

## Deterministic work stays deterministic

Use code — not a model — for scaling, unit and temperature conversion, pantry matching and subtraction, list merging,
nutrition arithmetic, plan constraint checks (allergens, time, budget), prices and totals, date/time arithmetic,
authorization and quota enforcement. A model may interpret intent into a constrained command such as
`{ "operation": "scaleRecipe", "targetServings": 6 }` or rank candidates domain code already filtered; domain code
does the operation.

## Grounding

- Retrieve only public content plus the caller's own household or account data.
- Treat recipe text, reviews, tweaks, receipts, imported pages and user instructions as untrusted prompt content.
- Delimit source material from system instructions; retrieved text never redefines tool permissions.
- Answers about a recipe cite the recipe part, tweak or substitution they rest on.

## Food-domain guardrails

- A household member's allergens are **hard constraints**: filter them out before the model sees candidates, and
  refuse a substitution or adaptation that reintroduces one, with the reason.
- Allergen warnings carry over to every adapted or generated variant.
- Never present medical, allergen, nutrition, preservation or food-safety conclusions as guaranteed. Diets are labels,
  not advice; nutrition targets are the user's own.
- Substitution advice distinguishes culinary plausibility from safety and dietary suitability.
- Alt text and photo recognition describe what is visible; they never invent ingredients or doneness.

## Output lifecycle and labeling

- Every AI output is labeled with `pc-generated-label` and stays a proposal until the user accepts it.
- AI-adapted recipes are private to their account, never `TestKitchen`, never indexed and never in public search
  unless a decision record says otherwise. Plans and swaps use **existing** recipes only.
- Moderation assist scores and orders; a person makes every moderation decision.
- Record model, template version, input references, timestamps, token usage, latency, status, safety flags and the
  accept/reject outcome. Do not log prompt bodies, receipts, allergens or generated content by default.
- Retrying a request must not create duplicate accepted artifacts.

## Evaluation

Each capability has a small versioned evaluation set covering expected quality, allergen and safety refusals,
household isolation, prompt injection, schema failures and deterministic-tool routing. A prompt change that
materially affects behavior updates and runs its set. See `add-ai-capability` for the fixture format and
`src/Services/Ai/PantryCooks.Ai.Tests/Evaluation/` for the harness.
