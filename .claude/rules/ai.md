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
  JSON front-matter manifest and a declared body checksum; see the `add-ai-capability` skill and
  `PantryCooks.Ai.Domain/Managers/Prompts/`. A manifest's `safetyClass` is not decoration: the envelope reads it and
  puts the matching food-domain caution in the policy segment, so a capability neither writes its own safety prose nor
  forgets it (RP.3.3, PC-274).
- A capability is a handler, a prompt template and a per-call estimate, declared together in `AiTaskCatalog` or not at
  all: a kind a deployment accepts with nothing registered to do it is work a cook waits for for ever (PC-273), and
  `AiCapabilityCheck` stops a host whose declarations disagree (PC-289). Every host that runs tasks reads one list,
  `AiDomain.Capabilities`, and the per-call estimate and the output ceiling are in **both** hosts' `appsettings.json`,
  held to each other by a test: the Worker's figures are the ones every run is metered and bounded by, so a figure
  changed in the Api's file alone would read as the policy and be a different policy in fact (RP.3.4, PC-293).
- A capability's own result travels as its own event, which the **pipeline** writes to the outbox beside
  `AiTaskCompleted`, in the transaction that writes the task's final state and settles the hold
  (`AiTaskHandlerOutcome.Answered(provenance, attempts, result)`, RP.3.4, PC-292). A handler that published for itself
  could announce a result the run then rolled back. `AiTaskCompleted` says the work finished; the result event says
  what it found.
- A prompt template's inputs are values the server chose — an id, a count, a term from a closed list. **Never a
  person's words.** The rendered body is the instruction half of the prompt, so text substituted into it reaches the
  model as instruction, past the fence and past the cross-owner check (PC-284). A title, a review or an imported page
  goes in a data segment.
- Nothing a model was sent or wrote is stored in the `ai` schema. An answer is explained by its template's id, its
  version and the `sha256:` of the exact body that produced it — never by keeping the prompt (PC-271). **No entity the
  context maps has a column one fits in**, which is what makes it structural;
  `AiBoundaryTests.Nothing_in_the_schema_can_hold_a_prompt_or_an_answer` fails a column added later whose name says
  otherwise. The one exception, stated so it is not discovered: a capability's **result** event carries its own output
  through `ai.OutboxMessages` on its way to the service that owns it, which is transport rather than storage — nothing
  reads that body but the dispatcher, and the row is deleted seven days after the broker takes it (RP.3.4, PC-301).
  Nothing a model was *sent* travels at all.
- Structured outputs use schemas and server validation, with one correction on a schema failure. **Every field a
  document declares is required** (`[JsonRequired]`): an optional `int` a model omits deserializes to 0 and validates,
  which is how a moderation score for a title nobody scored read as a clean one (RP.3.4, PC-302). A validator is a
  capability's own code over a reply nobody controls, so one that throws is the attempt's own schema failure, recorded
  and charged like any other — never an exception that loses a provider call the account was billed for.
- A closed-list field is a list **the model is shown**. The schema exporter emits a plain string array for one, so the
  values go in the prompt body as a server-chosen template input rendered from the same constant the validator reads
  (RP.3.4, PC-303). Refusing an answer for a word nobody told the model about is the server's silence, not the model's
  fault. State every bound the validator enforces — a count, a length, which fields are required — in the body too.
- A capability that reads a cook's own material reads it through a **data** segment and never a template input:
  submission assist's three capabilities (AI-04, RP.3.6, `rp-3-6-submission-assist.md`) put the recipe in `SOURCE`
  and render only server-chosen values — the offered taxonomy keys, a count — into the body. Where a closed list is
  per item rather than per prompt, it travels beside that item in the data segment and the validator holds the answer
  to **that item's** list: a key offered beside another ingredient line is refused with the whole answer, which on the
  line-reading capability is an answer about the wrong ingredient (PC-303, PC-313).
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
- An answer that assures safety, absence or suitability is **refused**, and the model is asked once to say the same
  thing without the assurance (`AiClaimScanner`, RP.3.3, PC-275). A product's own label may be named — "a mustard
  labelled gluten-free" — but never in a title and never of the dish.
- An answer derived from a recipe carries forward every safety caution that recipe carried, and one that drops a
  caution is refused (`AiSafetyWarnings`, PC-276). Whether an allergen is still present is never a model's to decide.
- Allergen warnings carry over to every adapted or generated variant.
- Never present medical, allergen, nutrition, preservation or food-safety conclusions as guaranteed. Diets are labels,
  not advice; nutrition targets are the user's own.
- Substitution advice distinguishes culinary plausibility from safety and dietary suitability.
- Alt text and photo recognition describe what is visible; they never invent ingredients or doneness.

## Output lifecycle and labeling

- Every AI output is labeled with `pc-generated-label` and stays a proposal until the user accepts it. The label's
  words and its provenance line are the server's, on `AiProvenance`, so no feature invents either (PC-271).
- AI-adapted recipes are private to their account, never `TestKitchen`, never indexed and never in public search
  unless a decision record says otherwise. Plans and swaps use **existing** recipes only.
- Submission assist proposes and writes nothing (AI-04, RP.3.6): a tag reaches a recipe's taxonomy, and a reading
  reaches a line's parse, only through the author's own accept. A nutrition estimate is asked for one ingredient line
  at a time, because a total is arithmetic and arithmetic is the server's (PC-314); its schema has no field for one.
- Moderation assist scores and orders; a person makes every moderation decision (AI-07, RP.3.4,
  `.claude/rules/community.md`). Its output schema has no field for a decision, which is what makes that structural
  rather than a rule to remember.
- Record model, template version, input references, timestamps, token usage, latency, status, safety flags and the
  accept/reject outcome. Do not log prompt bodies, receipts, allergens or generated content by default.
- Retrying a request must not create duplicate accepted artifacts.

## Evaluation

Each capability has a small versioned evaluation set covering expected quality, allergen and safety refusals,
household isolation, prompt injection, schema failures and deterministic-tool routing. A prompt change that
materially affects behavior updates and runs its set. See `add-ai-capability` for the fixture format and
`src/Services/Ai/PantryCooks.Ai.Tests/Evaluation/` for the harness.
