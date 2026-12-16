# RP.3.3 AI Gateway and Safety Guardrails Decisions

Decisions taken while creating the AI service and building the completion gateway, the per-account allowance and the
guardrails every AI capability uses (RP.3.3, AI-09). They continue
[`rp-3-2-moderation-queue.md`](rp-3-2-moderation-queue.md)'s numbering. Where the owner chose, the record says so.

Date: 2026-12-14.

| ID | Decision | Status |
| --- | --- | --- |
| PC-270 | The task record, the `ai-requests` consumer and the two task events land here, with no capability on them | Decided by the owner |
| PC-271 | Nothing a model was sent or wrote is stored anywhere in the `ai` schema | Decided |
| PC-272 | A run declares the account it acts for, so the schema's query filter stays on throughout | Decided |
| PC-273 | A capability is a handler, a template and an estimate, registered together or not at all | Decided |
| PC-274 | The policy segment's food-domain caution comes from the template's safety class | Decided |
| PC-275 | An answer carrying a safety assurance is refused, and spends the one correction | Decided by the owner |
| PC-276 | A dropped safety caution is carried forward and refused, and nothing calls it yet | Decided |
| PC-277 | The allowance is credits, a monthly period, 1,000 by default | Decided by the owner |
| PC-278 | A hold reserves for every call a run may make, and an unmeasured call is charged the estimate | Decided |
| PC-279 | A hold is released by a sweep, not by the run that abandoned it | Decided |
| PC-280 | `Models:AzureOpenAi` stays on by default, and a clean clone is prompted on its first run | Decided by the owner |
| PC-281 | Azure OpenAI is reached through the OpenAI client, and no Aspire model resource is declared | Decided |
| PC-282 | The AI service joins the account-deletion workflow in the change that creates it | Decided |
| PC-283 | The AI service answers one route, and work arrives only on the queue | Decided |
| PC-284 | A template input is a value the server chose; trust per input is left open | Decided (review), open |
| PC-285 | What a failure records is bounded and carries none of the answer | Decided (review) |
| PC-286 | A run is charged for the calls it made, whatever became of its hold | Decided (review) |
| PC-287 | An attempt that reached no provider costs nothing | Decided (review) |
| PC-288 | No failure leaves a task running with nobody told | Decided (review) |
| PC-289 | A capability whose pieces disagree stops the host | Decided (review) |
| PC-290 | The guardrail's reach is a list that grows, and its over-refusals are pinned | Decided (review) |

## PC-270 The task record, the `ai-requests` consumer and the two task events land here

RP.3.3's scope names the gateway, the prompt templates, the structured output with one correction, the output ceilings,
the metering and the guardrails. It does not name a task record — but **something has to take a hold and call the
gateway**, or "no provider call without a metered hold" is a sentence with no path to prove it on.

The owner chose between three shapes and chose the middle one:

- the foundation alone — gateway, templates, metering, guardrails — with no task record, no queue consumer and no
  Worker, leaving RP.3.4 to build the lifecycle around it;
- **the foundation plus the lifecycle**: an `AiTask` record, the `ai-requests` consumer, `Ai.AiTaskCompleted` and
  `Ai.AiTaskFailed`, with no capability registered;
- those plus a proposal store with an accept-and-reject flow, ported whole from CreatorPantry.

So the run pipeline exists and runs nothing. `AiTaskKinds.All` is empty, `AiTaskCatalog` is an allow-list with no
entries, and every kind an asking service names is refused with `ai.task.kind_unknown` before a hold is taken and
before a template is looked for. Moderation pre-scoring (AI-07, RP.3.4) registers the first entry.

The proposal store was left out because the first three capabilities may well not need a diff shape at all: a
moderation score, a review summary and a receipt's figures are findings, not changes to a recipe. The shape of a
capability's result is that capability's to choose, which is why `Ai.AiTaskCompleted` says that there is a result and
not what it is.

This is the third prompt running to wire a path with no producer on it (PC-18, PC-255). It is the honest consequence of
building foundations before the features that stand on them, and the alternative each time — taking part of the later
prompt's scope to feed it — splits that prompt across two.

## PC-271 Nothing a model was sent or wrote is stored anywhere in the `ai` schema

There is no column in this schema for a prompt, a rendered envelope, a model's answer, a receipt or a cook's question.
`.claude/rules/ai.md` says not to log prompt bodies, receipts, allergens or generated content by default; a table with
nowhere to put them cannot accumulate them, and `AiBoundaryTests.Nothing_in_the_schema_can_hold_a_prompt_or_an_answer`
fails a column added later whose name says otherwise.

What replaces it is a **checksum**. Every call record names the template's id, its version and the `sha256:` of the
exact body that was rendered, so a stored answer stays explainable — this template, this version, this body — after
the template moves on, without a prompt ever being stored. That is what the prompt-file checksum was always for; here
it earns its keep twice.

The same rule shapes what travels. `AiProvenance.Describe()` gives a page the model and the template's identity and
never the body, `PromptEnvelope.Describe()` gives a log segment names, trust levels and sizes and never content, and
an attempt record has no field a payload fits in. A failure's message is this service's own sanitized words; the one
fragment of model output that ever travels is the short phrase a claim refusal quotes, bounded to a clause, so a
reviewer can tell a scanner that is working from one firing on ordinary recipe language.

And no capability's result is here either. A score belongs to Community, an adapted recipe to Recipes
(`.claude/rules/ai.md`: the AI service "returns results by event to the service that asked, which stores and owns the
outcome"). A column for it would be the AI service quietly becoming a second owner of every capability's data.

## PC-272 A run declares the account it acts for, so the schema's query filter stays on throughout

Every table in the `ai` schema is `IAccountOwned`, and all five carry the global query filter and the write guard
`IdentityDbContext` set the pattern for (PC-45, RP.1.19). That is awkward here in a way it was not for the recipe box,
because **almost nothing in this service is done by an account's own request**: a task arrives as a command and is run
by a worker, which acts as the service and has no account of its own, so a filter on the caller's account would answer
nothing and no run could read or write anything at all.

Three ways out, and the third is the one taken:

- drop the query filter and defend account isolation by convention in every method — which is how a service with
  nothing but account data ends up leaking one;
- step around the filter on every write, which `.claude/rules/tenancy.md` allows only for erasure and a queue claim,
  and which would make the exemption list longer than the rules;
- **have a run declare the account it is acting for** before it reads anything.

So the context reads `IAiAccountContext` rather than `ICurrentCaller` directly, and `AiAccountContext` reads the
caller underneath it. A handler's account comes from the revalidated message, is declared for the length of the run,
and the filter and the write guard follow it from there. A layer that forgets to declare one gets no rows rather than
everybody's, which is the failure mode worth having.

It cannot be used to act as somebody else: a request that arrived with a user token may only act for that token's own
account, and a scope cannot be nested — nesting would make "which account is this for?" depend on where in the call
stack you ask, which is exactly the ambiguity a filter cannot survive. Two tests hold both.

Two paths still step around the filter, each named in its own remarks: the erasure, which acts for an account that is
going, and the sweep's first read, which asks **which accounts** hold a lapsed hold and returns ids and nothing else
before acting for each through the ordinary path — the background queue-claim shape `.claude/rules/tenancy.md` already
contemplates.

## PC-273 A capability is a handler, a template and an estimate, registered together or not at all

`AiTaskCatalog` is populated by the host, through `AddAiDomain`'s capability hook, rather than by a static list in the
domain. A catalogue entry that could be declared without its handler would let a deployment accept work nothing can
do, and the cook would wait for an answer that was never coming.

The descriptor names the kind, the prompt template, the words its label uses and the safety class its template
declares — the last copied so startup can check the two agree, because a descriptor claiming one class while its
template declares another is a disagreement about how carefully a model is instructed. A kind declared with no handler
is refused before the provider is reached, and a test proves it.

## PC-274 The policy segment's food-domain caution comes from the template's safety class

CreatorPantry's `PromptSafetyClass` is "declared at load; nothing acts on it yet". Here it acts: the envelope reads it
and `PromptEnvelopePolicy.CautionFor` returns the caution that class calls for, which the policy segment carries in
front of every task body.

**This is what "the guardrails every AI feature uses" means as code rather than as a habit.** A capability does not
write its own safety prose and cannot forget it; it declares a class in its template's manifest, and the policy that
reaches the model follows. A class with no caution defined throws rather than sending the shortest text in the list,
and five tests hold each class to what it must say.

One paragraph is in every class, `None` included: never state that something is free of an allergen, safe to eat,
suited to a named group, or guaranteed. A template that was never meant to touch food safety can still be asked a
leading question by text inside a review, and that is the one sentence PantryCooks never wants back.

The policy also tells the model not to do the arithmetic — not to scale, convert, total, estimate nutrition or decide
what a pantry has. Those are deterministic domain code (`.claude/rules/ai.md`), and a figure a model computed would
disagree with the one the cook is shown.

## PC-275 An answer carrying a safety assurance is refused, and spends the one correction

The owner chose between refusing the answer, refusing it without spending the correction, and keeping it with a
warning beside it. Refusing with one correction was chosen.

So `AiClaimScanner` finds the assurance, the answer fails with `ai.output.unsupported_safety_assurance`, and the
gateway spends its one corrective re-ask telling the model what was wrong — naming the phrase and saying what to say
instead. A second claiming answer is final. No cook ever sees the sentence.

The scanner's two halves matter equally, and the tests are deliberately symmetrical about it. It finds "dairy-free",
"safe for coeliacs", "contains no nuts", "guaranteed", "kills all bacteria". It leaves alone "make it vegan", "cook to
medium-rare", "fermentation takes three days", "cure the pork belly", "a lower-sodium version" — every one of which is
the *subject* of adaptation, substitution or review rather than an assurance. A scanner that caught nothing would be
the gap AI-09 names; a scanner that fired on "make it vegan" would refuse every answer the adaptation capability gives,
which is how a guardrail gets switched off.

One allowance: a product's own label. "Use a mustard labelled gluten-free" tells a cook what to buy, and repeats the
manufacturer's claim where a reader can check it. The allowance is narrow — a label word must qualify the term, it
never covers the dish ("this bread is certified gluten-free" is refused), and a proposed **title** gets no allowance at
all.

## PC-276 A dropped safety caution is carried forward and refused, and nothing calls it yet

AI-09's other half is "allergen warnings stay visible on adapted recipes". Stated exactly: an answer derived from a
recipe carries forward every safety caution that recipe carried. A vegan adaptation of a dish that warned about
shellfish stock still warns about it, and a model that quietly dropped the warning because the swap it proposed looked
unrelated has produced a less cautious page than the one it started from.

`AiSafetyWarnings.CarryForward` restores what was dropped and reports it; `Refusal` is how a capability refuses on it.
It never decides whether a caution is still true — a model may not decide that an allergen has gone
(`.claude/rules/recipes.md`: never infer allergen absence from missing data), and neither may this. A paraphrase counts
as dropped on purpose: judging whether two sentences mean the same thing is not a judgement about safety this code can
make, so it reports the difference and the capability decides with the list in hand.

**Nothing calls it.** Adaptation is AI-03 (RP.7.3) and is its first caller. It ships now, with its tests and its
refusal, because RP.3.3's scope is the guardrails every capability uses — and a guardrail that arrives with the
capability is one the capability's author has to invent.

What a cook actually sees is unaffected either way: a recipe's allergen and diet tags are Recipes' own deterministic
computation from Catalog's per-ingredient answers, recomputed on every read (RP.1.9, PC-149), so the tags are always
current whatever an adaptation said. The cautions here are the prose beside them.

## PC-277 The allowance is credits, a monthly period, 1,000 by default

The owner chose these figures: **credits**, 1,000 per account per month anchored to the 1st in UTC, no carry-over, 10
credits per call by default, two calls per run, a 4,000-token output ceiling. Every one is configuration
(`Ai:Quota`, `Ai:Gateway`); there is no price literal in code (`.claude/rules/ai.md`).

Credits rather than raw tokens, which was the alternative offered. A token is not a unit of value: an output token
costs several times an input token, and a token on one model costs an order of magnitude more than on another —
neither of which a cook sees or chooses. Metering in tokens would let a model swap silently re-price everyone's
allowance. `AiQuotaUnit.Tokens` is declared for a deployment that genuinely wants to meter the underlying resource, and
carries every caveat in its own remarks.

The allowance and the unit are **frozen onto a period when it opens** and never re-read from the account's row. A
period's totals were accumulated against the figure in force, and re-reading a changed figure would silently re-price a
period that is already half spent. A unit change therefore takes effect at the next roll rather than corrupting the
current one.

A per-account row exists but is an override: `AiAllowance.Allowance` is nullable precisely so domain code has nothing
to fall back from. Premium (ED-07) raises an allowance by writing there, from Commerce's `EntitlementChanged`
projection, when that prompt arrives. It never removes the hold.

A monthly anchor past the 28th is refused at startup and clamped in the calculator: the 31st would roll on different
dates in different months and skip February entirely, which is a calendar bug rather than a policy. A local midnight
that does not exist — the hour a zone skips when summer time begins — moves forward rather than throwing, because
refusing to open a period over a clock jump would stop a cook using the product for an hour once a year.

## PC-278 A hold reserves for every call a run may make, and an unmeasured call is charged the estimate

A hold reserves the per-call estimate **times the calls a run may make**: one ask plus one correction, so twice. A hold
that reserved for one call while the gateway is permitted two is admitting past the allowance by construction, and
`AiQuotaOptionsValidator` refuses to start a host where `EstimatedCallsPerRun` is below
`MaxSchemaCorrections + 1` — the one misconfiguration whose symptom appears furthest from its cause.

Settlement charges what the calls actually cost, from reported usage weighted by the model's configured rate.
Three fallbacks, and all three charge the estimate rather than nothing:

- a provider that reported no usage — a call was made and will be billed for;
- a model nobody rated, which is what a deployment repointed at a new model looks like;
- a run that failed before any provider call, which is charged nothing at all because nothing was spent.

An unknown cost is not a free one. `ChargedFromEstimate` records which figures are measured and which are not, so a
cost report is visibly incomplete rather than quietly wrong. `DefaultTaskEstimate` must be above zero for the same
reason: a zero estimate would make an unpriced capability unmetered, which is the one thing a metered hold cannot
allow.

Every attempt is charged, the correction included, so an account pays for the correction it caused rather than the
platform absorbing it.

## PC-279 A hold is released by a sweep, not by the run that abandoned it

A worker killed mid-call finishes nothing, so its hold would stand until the period closed — and an account would be
refused work it plainly has allowance for, for up to a month, with nothing on any screen to explain why. The sweep in
the Worker is what makes a crash cost nothing: every two minutes, bounded per pass, it releases the holds whose leases
have lapsed and gives their reservations back.

A released hold is marked `Expired` rather than `Released`. An operator looking at a period full of `Expired` holds is
looking at workers that are dying mid-run, which is a different thing from runs that were cancelled; folding the two
together would make the metric that would tell them so read as something else.

This is the Worker's only job in RP.3.3, and it is why the Worker exists at all in a prompt that registers no
capability. The `ai-requests` consumer is registered there too and has nothing to read until RP.3.4.

## PC-280 `Models:AzureOpenAi` stays on by default, and a clean clone is prompted on its first run

> **Renamed 2026-12-16.** This switch and its four parameters shipped as `Foundry:Azure`, `foundry-endpoint`,
> `foundry-key`, `foundry-chat-deployment` and `foundry-embeddings-deployment`. The owner confirmed the provider is an
> **Azure OpenAI** resource, not an Azure AI Foundry one, so every name was changed to say so. Nothing else moved: no
> Aspire model resource was ever declared under either name, and the call is made exactly as PC-281 describes. A
> machine that already has the old user secrets will be prompted again, once, for the new names.

`.claude/rules/aspire.md` already says the switch is true in the AppHost's `appsettings.json` and that a developer
is prompted for four real Azure values on first run. Every *other* provider switch in that file's table is off by
default, so RP.3.3 is where the two statements meet.

The owner chose to follow the rule as written. A clean clone's first `aspire run` now prompts for
`azure-openai-endpoint`, `azure-openai-key`, `azure-openai-chat-deployment` and
`azure-openai-embeddings-deployment`; a developer with no model account turns it off once:

```
dotnet user-secrets set "Models:AzureOpenAi" "false" --project src/AppHost/PantryCooks.AppHost
```

with which the Api and the Worker register the model clients that report "not configured" and refuse every call, and
the run starts with no model account at all. A developer who has already supplied a connection string another way is
not asked for a second one.

The flag is read before the dashboard exists, so nothing can prompt for the flag itself — which is why it is a
configuration value rather than a parameter. The rule's own warning stands: the dashboard's prompt has a reproduced
failure mode where a browser reload after its single-use login token is spent permanently drops a pending prompt, and
`dotnet user-secrets set` reaches the same store.

## PC-281 Azure OpenAI is reached through the OpenAI client, and no Aspire model resource is declared

`PantryCooks.Ai.Provider` is the only assembly in the solution that names a model SDK, as CLAUDE.md and
`.claude/rules/ai.md` require, and `AiBoundaryTests` fails a reference to one from anywhere else. What it names is
`Microsoft.Extensions.AI.OpenAI` over the stock OpenAI client — not `Azure.AI.OpenAI`.

That is a supported way to call Azure OpenAI, not a workaround. The resource's **v1** route,
`https://<resource>.openai.azure.com/openai/v1`, is versionless: it carries no `api-version`, and Microsoft documents
pointing the OpenAI client's base address at it with the resource's own key
([api-version lifecycle](https://learn.microsoft.com/en-us/azure/foundry/openai/api-version-lifecycle)). A dated
`api-version` belongs to the older `/openai` path, which is the one `Azure.AI.OpenAI` and its `ServiceVersion` exist
to drive. One client therefore reaches the cloud deployment and any other OpenAI-compatible server — a local model
included — with no second SDK and no second code path.

The connection string is three fields, and `AiModelConnection.TryParse` reads them — all three or none, because a
half-made one must read "not configured" rather than becoming a host that starts and then 404s on a cook's first
request. Parsed here rather than by an Aspire client integration because this repository pins Aspire's hosting
packages at 17.0.0, whose matching AI *client* integration is still a preview on the 13.6 line; taking that dependency
to save a dozen lines would have been the larger risk.

**No Aspire model resource is declared, by either name.** `AddAzureOpenAI()` provisions a resource, which is not what
a developer pointing at one they already own needs. `AddFoundry(...).RunAsFoundryLocal()` drives the Foundry CLI's
`foundry service` command, which the CLI renamed to `foundry server`, so that resource fails to start and everything
waiting on it stalls ([microsoft/aspire#20189](https://github.com/microsoft/aspire/issues/20189)); CreatorPantry
documents the same breakage and works around it with a CLI shim. An endpoint, a key and a deployment name are three
parameters composed into a connection string, which costs neither.

A provider-specific classifier is registered over the domain's conservative fallback, and it is the reason a safety
block is never retried: with the fallback alone a content filter, a rate limit and a dropped connection are all "some
provider exception" and all treated as transient, and a retried safety block is the failure `.claude/rules/ai.md` names
specifically. Only this assembly may name the exception type that carries the status code.

## PC-282 The AI service joins the account-deletion workflow in the change that creates it

Everything the `ai` schema holds is one account's own — its allowance, the periods it was spent over, the holds taken
against them, the work asked for, and the provenance of every call made for it. Unlike every participant before it,
**all** of it is deleted rather than losing whom it names: there is no row here worth keeping without its person, as a
moderation decision or a published recipe is (`AccountErasure.Delete`).

So `ai` is on `AccountDeletionParticipants.All`, Identity has `AiAccountDataErasedConsumer` for its answer, and the
`identity-events/ai` and `ai-events/identity` subscriptions are declared — all in this change. RP.3.2's review found
exactly the failure that splitting them causes: a participant on that list with no consumer in Identity for its answer
makes every account deletion wait for ever. Identity's `One_participants_answer_alone_does_not_complete_a_deletion` is
now written from the list rather than naming the services, so the next participant proves the same thing without the
test being touched.

`ai-events` gets its topic from that answer, which is the only thing on it with a subscriber: `Ai.AiTaskCompleted` and
`Ai.AiTaskFailed` are declared in the Contracts and have no subscription until the first capability's asking service
reads them. A subscription is named for its consumer, and there is no honest one to write until that consumer exists
(PC-18).

## PC-283 The AI service answers one route, and work arrives only on the queue

The service has exactly one HTTP route: `GET /api/v1/me/ai/allowance`, the account's own figures. Work arrives as a
command on `ai-requests` and never as a request, so **nothing can ask for AI in another account's name through a
body** — the account travels on a message a producer's outbox wrote and is revalidated before anything is read. The
kitchen assistant (AI-01, RP.7.1) is the first capability that will take a request of its own.

The allowance read opens the period if it is the first thing the account has done in it, so a cook who has never used
AI gets a figure rather than an empty answer. `isNearlySpent` is the server's judgement rather than a fraction the page
divides for itself: the line is drawn once, in `Ai:Quota:NearlySpentFraction`, so two surfaces cannot disagree about
when to warn somebody, and the browser does no domain arithmetic (`.claude/rules/frontend.md`).

There is no admin audit route. Every service that records an admin or moderator action answers its own slice of the
log (RP.3.1, AD-09), and the AI service records none: nothing here is a moderator's decision or an editor's change.
When one arrives — an administrator raising an account's allowance by hand — it brings `AdminAuditActions` entries and
the route with it.

No `[OperationLimit]`, as every prompt since RP.0.8 has recorded: `LimitedOperation` does not exist yet
(`.claude/rules/backend.md`, "Limits"). The gateway's `account` rate-limit policy bounds the route, and the allowance
itself is the real limit on anything that spends a provider call.

## PC-284 A template input is a value the server chose; trust per input is left open

**The AI-safety review found a hole in this prompt's own central claim, and it is the one thing left open.**
`PromptEnvelope`'s remarks said untrusted bytes arrive inside an untrusted fence and nowhere else. That is true of
every segment a caller passes content to — and not true of the TASK segment, which is the rendered prompt template.
TASK is instruction-trusted by definition: it goes in the system message, carries no owner key, and is not checked for
a forged fence. `PromptTemplate.Render` substitutes a value into it verbatim. So a capability that renders a person's
words into its body puts those words in the instruction position, and a *neighbour's* words would pass the cross-owner
check because TASK has no owner to check against.

Worse, the only template in the repository demonstrated it: the test template took `recipeTitle`, described in its own
manifest as "author-entered", and rendered it into the body. Anything copying that pattern — and the skill tells the
next prompt to copy it — would have inherited the hole.

What was done now: the template takes `itemKind`, a value from a closed list, and says so; `PromptTemplate.Render`
carries the rule and the reason at length; `PromptEnvelope`'s claim is corrected to say what it actually guarantees;
and `TaskSegmentTrustTests` pins both halves — the planted sentence reaching the system message through a template
input, and the identical sentence staying out of it when passed as data.

**What was not done, and is the owner's call.** Making it unable to happen means declaring trust per input, so an
untrusted value is routed into a data segment or refused outright. That changes the template manifest format and the
builder's `WithTask`, which is a design change this prompt should not take on its own initiative at review time. Until
it lands, the rule is stated and tested but not enforced: a capability author who ignores it is not stopped.

## PC-285 What a failure records is bounded and carries none of the answer

The claim refusal PC-275 chose was **564 characters** long, and `FailureSummary` is `nvarchar(400)`. On SQL Server
every claim refusal would have failed at `SaveChanges` inside `FinishAsync`, rolling back the run that produced it: the
guardrail that refused an unsafe answer would have been the thing that lost the whole task, deterministically, every
time it fired. The 178 tests passed because they run on SQLite, which does not enforce length.

`AiOutputFailure` now has two fields for two audiences. `Message` is the correction the model is sent — it may be a
paragraph, because it has to say what was wrong and what to do instead, and it is never stored. `StoredSummary` is the
sentence that goes in a column, bounded to the column centrally, so any future long message is safe by construction
rather than by somebody remembering.

It also carries no fragment of the answer. The claim refusal quotes the matched phrase *to the model*, where naming the
words is the whole point of asking again; storing it would put model output in two tables and contradict PC-271, which
the review noted as drift. The stored summary names the reason and not the words, so PC-271 holds as written.

## PC-286 A run is charged for the calls it made, whatever became of its hold

`FinishAsync` settled only a hold that was still `Held`. A run that outlived its ten-minute lease has had its
reservation released by the sweep, so its hold is `Expired` — and the charge for every call it made was silently
dropped. The account spent a provider's money and its allowance recorded nothing, which is the exact inverse of the
promise written at the top of that file.

Now the hold's status decides only whether a reservation goes back, never whether the account is charged. A standing
hold returns its reservation; a swept one already did, and taking it off twice would credit allowance that was never
reserved.

The test for it runs at the data layer, not through a run. An end-to-end arrangement cannot reach the branch: the run's
own scope has the hold tracked as `Held` from admission, so writing `Expired` from another scope changes nothing it
reads — an earlier version of this test passed with the fix taken out for exactly that reason, which is why it was
rewritten and then shown to fail without it.

## PC-287 An attempt that reached no provider costs nothing

PC-278 says a failure that reached no provider costs nothing. The code charged it the per-call estimate: an attempt
with no reported usage falls back to the estimate, and an attempt the circuit breaker shed has no reported usage
either. A cook was charged for calls that were never made.

`AiAttemptRecord.ReachedProvider` now distinguishes them, and the gate lives in `AiCallCharges.For` beside the rest of
the charge arithmetic, where it is directly testable. It is false only where nothing was sent — an open circuit, a host
with no model configured. Most failures *did* reach a provider: a timeout waited for an answer, a rate limit and a
safety block came back, a malformed reply is a reply, and a provider bills for all of them.

The test that proves the flag drives a real shed — three calls through one gateway whose breaker opens on the second
failure. Throwing `BrokenCircuitException` from the client instead proves nothing, because it arrives classified as an
ordinary provider fault; the first version of this test did that and passed while the flag was never set.

## PC-288 No failure leaves a task running with nobody told

Both reviews looked for an orphaned task, and both proposed the same cause: a committed claim with no committed
outcome. **That cause is not reachable**, and reading `MessageProcessor` is what settles it — the handler runs inside
the transaction that writes the inbox row, so a worker dying mid-call rolls back the claim, the hold and the inbox row
together, and the redelivery claims a task that is `Requested` again.

What *was* reachable is simpler: an exception out of a capability's own code. The handler call had no `try` around it,
so a capability's bug left the run with its attempts lost, rolled the transaction back, and was redelivered until it
dead-lettered — with the cook still waiting. `AiProviderNotConfiguredException` escaped the same way, which every
development host with `Models:AzureOpenAi` off would have hit on its first real task.

Both are now caught and fail the task, so the asking service is told. Cancellation is deliberately re-thrown: a host
stopping is not an answer about the work. A failed run releases its lease, so nothing is left looking claimed.

## PC-289 A capability whose pieces disagree stops the host

PC-273 said a capability is a handler, a template and an estimate declared together, the skill said startup refuses one
whose pieces disagree, and `AiTaskBusiness` carried a comment saying a kind declared with no handler "cannot happen
because startup refuses it". **Nothing checked.** All three were claims about code that was not there, and a deployment
assembled wrongly would have accepted work nothing could do.

`AiCapabilityCheck` now runs before the host serves anything and refuses three disagreements: a declared kind with no
handler registered or with more than one, a template that is not loaded, and a descriptor whose safety class differs
from its template's — the last because that is a disagreement about how carefully a model is instructed.

## PC-290 The guardrail's reach is a list that grows, and its over-refusals are pinned

The AI-safety review read the scanner's regexes against sentences a model plausibly writes and found **thirteen
assurances it missed**, every one confirmed by test before being fixed: "there is no gluten in this dish", "contains
zero gluten", "free of any allergens", "free from any traces of nuts", "removes all the gluten" (guaranteed allergen
removal, which `recipes.md` forbids outright), "eliminates all risk of cross-contamination", "kills salmonella",
"cooking to 74 °C makes it safe", "it is safe to can at room temperature", "safe-to-eat raw", "suitable for someone
with coeliac disease", "diabetic-friendly", "there's no dairy in this". All are now refused, and every sentence the
scanner already refused or already allowed still behaves the same way.

`food-safe` came *out* of the hard-assurance list in the same change: it describes a container far more often than a
dish, and it was refusing "keep the dough in a food-safe container". The dish-level claim it was there for is still
caught by "completely safe", "safe to eat" and the rest.

**Two over-refusals are left, deliberately, and pinned by a test that says so.** "Use a gluten-free flour instead of
the wheat flour" and "a nut-free pesto uses sunflower seeds" are refused, because a free-from term used attributively
names a product category and the scanner cannot tell that from the same term used about the dish. The grammatical fix
— attributive passes, predicative refuses — would also let through "a dairy-free version of the loaf", which *is* a
claim about the dish, and PC-275 scoped the label allowance narrowly on purpose. Changing where that line falls is the
owner's call, so the behaviour is pinned rather than quietly altered.

The scanner remains a net and not a proof. A clean scan means nothing in these shapes was found, never that an answer
is safe.

## What the reviews raised that was not changed

Recorded so the next prompt inherits the judgement rather than rediscovering it.

- **The provider call runs inside the inbox transaction.** `MessageProcessor` opens a transaction, runs the handler,
  and commits with the inbox row, so `AdmitAsync`'s period row stays locked for the length of a model call — minutes,
  on a slow answer. An account's own allowance read and any second admission for it queue behind that lock. Keeping the
  run out of the inbox transaction needs a `MessageProcessor` opt-out and its own decision record; the task row already
  gives idempotency, so the inbox is not what makes this handler safe to redeliver. **The most serious thing left
  open**, and it bites when a capability exists to make long calls.
- **A command for an erased account recreates its rows.** Deletion commits, a queued command for that account arrives,
  and the task, period and allowance are written again. The tenancy rule says an id from a message is "still checked to
  exist", and nothing checks. The fix is an erasure tombstone — a bare account id kept after deletion — which is an
  exception to PC-282 and needs a decision record. It is platform-shaped rather than AI-shaped: the same race exists
  wherever a service holds account data and consumes commands.
- **The gateway is callable without a hold.** The ordering makes it true today and nothing enforces it: a future facade
  could call `IAiCompletionGateway` with no admission. Requiring an admission token the Business alone can construct
  would close it.
- **The hold does not cover the output ceiling's worst case.** `ai.md` asks that it should. The hold is the per-call
  estimate times the calls a run may make and never reads `MaxOutputTokens`, so settlement can exceed the reservation.
- **Transport retries are not recorded.** The pipeline may retry twice inside one attempt, and only the attempt is
  recorded, so a run can make more provider calls than its records show.
- **`AiTaskFailed.isRetryable` can be true for a terminal task**, and a retry under the same id answers from the task
  rather than running again. The two together tell an asking service to try something that does nothing.
