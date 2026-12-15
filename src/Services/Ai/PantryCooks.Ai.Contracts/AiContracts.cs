using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Ai.Contracts;

/// <summary>The AI service's names, as the rest of the platform refers to it.</summary>
public static class AiService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "ai";

    /// <summary>The queue a service sends AI work to (<c>.claude/rules/messaging.md</c>, "Topology").</summary>
    public const string RequestQueue = "ai-requests";
}

/// <summary>
/// What a requesting service asks the AI service to do (RP.3.3, AI-09). Published vocabulary rather than the AI
/// service's private codes: the asking service names the kind, and the AI service's own catalogue decides whether
/// this deployment offers it.
/// </summary>
/// <remarks>
/// RP.3.3 built the gateway, the metering and the guardrails every capability uses, and no capability. Moderation
/// pre-scoring (AI-07, RP.3.4) is the first member, added beside its handler, its prompt template and its per-call
/// estimate; the assistant, adaptation, review summaries, receipt extraction and plan generation follow in RP.7.x
/// and RP.8.6. A kind absent from here is refused before a hold is taken and before a template is looked for.
/// </remarks>
public static class AiTaskKinds
{
    /// <summary>
    /// Reads one thing waiting in the moderation queue and scores it for spam and toxicity (AI-07, RP.3.4).
    /// </summary>
    /// <remarks>
    /// Advisory, always: the score orders and flags the queue and <b>publishes and removes nothing</b>. A person
    /// takes every moderation decision (<c>.claude/rules/community.md</c>, "Moderation").
    /// </remarks>
    public const string ModerationScore = "moderation.score";

    /// <summary>
    /// Reads a member's own draft recipe and proposes the taxonomy terms it would be browsed by (AI-04, RP.3.6).
    /// </summary>
    /// <remarks>
    /// Proposals, always: the terms are shown to the author, who accepts them or does not, and nothing is on the
    /// recipe until they do. They are shelves to browse by and never a statement about the food — a main ingredient
    /// term decides nothing about an allergen or a pantry (<c>.claude/rules/recipes.md</c>).
    /// </remarks>
    public const string RecipeTags = "recipe.tags";

    /// <summary>
    /// Reads the ingredient lines the deterministic parser was not sure of and proposes, for each, which canonical
    /// ingredient it names — from candidates Recipes' own matcher found (AI-04, RP.3.6).
    /// </summary>
    /// <remarks>
    /// The model ranks what domain code already filtered (<c>.claude/rules/ai.md</c>). A proposal becomes a trusted
    /// parse only when its author confirms it, which is a person's reading and is what <c>confirmed</c> means
    /// (PC-145).
    /// </remarks>
    public const string RecipeLineParse = "recipe.line-parse";

    /// <summary>
    /// Estimates what each ingredient line of a member's own draft contributes, so Recipes can total it per serving
    /// (AI-04, RP.3.6).
    /// </summary>
    /// <remarks>
    /// <b>Per line, never per serving.</b> The model estimates one line at a time and totals nothing: the sum and the
    /// division by the author's serving count are Recipes' deterministic arithmetic, as every other figure a cook is
    /// shown is (<c>.claude/rules/ai.md</c>, "Deterministic work stays deterministic").
    /// </remarks>
    public const string RecipeNutrition = "recipe.nutrition";

    /// <summary>Every kind this version of the platform knows. A kind absent from here is refused.</summary>
    public static IReadOnlyList<string> All { get; } =
        [ModerationScore, RecipeTags, RecipeLineParse, RecipeNutrition];
}

/// <summary>
/// One piece of AI work a service asks for, on <c>ai-requests</c> (<c>.claude/rules/ai.md</c>): adaptation, a
/// summary, a receipt's figures, a moderation score, a plan re-rank. The AI service does it and answers by event;
/// the service that asked stores and owns the outcome.
/// </summary>
/// <remarks>
/// <para>
/// A command, not an event: exactly one service does the work, and it is done exactly once
/// (<c>.claude/rules/services.md</c>, "Communication"). The queue is the delivery guarantee and the inbox is the
/// idempotency; a redelivery finds the task already recorded and answers from it rather than paying a provider
/// twice.
/// </para>
/// <para>
/// <b>No prompt, no content, no credential and no diets or allergens travel here.</b> The command names what to do
/// and what it is about; the AI service reads the material itself, from the owners' internal APIs, inside the
/// account it is acting for. A member's allergens reach a prompt per call and are stored nowhere
/// (<c>.claude/rules/tenancy.md</c>, "Ownership across services").
/// </para>
/// </remarks>
/// <param name="TaskId">
/// The asking service's id for this piece of work, which is also the AI service's. Chosen by the asker so a
/// redelivery and a retry name the same task; version 7, so tasks are made in time order.
/// </param>
/// <param name="Kind">One of <see cref="AiTaskKinds"/>. A kind this deployment does not offer is refused.</param>
/// <param name="AccountId">
/// The account whose allowance pays for it and whose data may be read. Written by the producer's outbox and
/// revalidated by the AI service before anything is read for it (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </param>
/// <param name="SubjectId">
/// What the work is about, as the asking service names it — a recipe, a queued item, a receipt. Opaque to the AI
/// service, which passes it to the capability's handler.
/// </param>
/// <param name="RequestedAt">When the asking service wrote the command.</param>
[IntegrationCommand("Ai.RunAiTask", 1, AiService.RequestQueue)]
public sealed record RunAiTaskV1(
    Guid TaskId,
    string Kind,
    string AccountId,
    Guid? SubjectId,
    DateTimeOffset RequestedAt) : IIntegrationCommand, IAccountMessage;

/// <summary>
/// The AI service has finished a task (<c>.claude/rules/services.md</c>). The service that asked reads its own
/// result and stores it; the AI service keeps the provenance and the metering and nothing of the answer's meaning.
/// </summary>
/// <remarks>
/// <b>The answer is not here.</b> What a model produced is the asking service's to store, and its shape is that
/// capability's — a score, a summary, a set of proposed changes — so this says that there is one and where the work
/// stands. The prompt that adds the first capability decides how its result travels, which is the one thing a
/// foundation cannot decide in advance for every capability at once.
/// </remarks>
/// <param name="TaskId">The task, as the asker named it.</param>
/// <param name="Kind">One of <see cref="AiTaskKinds"/>.</param>
/// <param name="AccountId">The account the work was done for.</param>
/// <param name="CompletedAt">When it finished.</param>
[IntegrationEvent("Ai.AiTaskCompleted", 1)]
public sealed record AiTaskCompletedV1(
    Guid TaskId,
    string Kind,
    string AccountId,
    DateTimeOffset CompletedAt) : IIntegrationEvent, IAccountMessage;

/// <summary>
/// The AI service could not finish a task. The asking service shows the person a failed state rather than waiting
/// (<c>.claude/rules/services.md</c>, "Consistency").
/// </summary>
/// <remarks>
/// <see cref="Reason"/> is a stable code, never a provider's words and never a fragment of a prompt or an answer
/// (<c>.claude/rules/ai.md</c>: prompt bodies and generated content are not logged, and nothing carries them on the
/// wire either). <see cref="IsRetryable"/> is the AI service's own judgement, so an asking service does not have to
/// keep a table of which codes mean "try again": a safety block and an exhausted allowance are never retried, a
/// provider outage is.
/// </remarks>
/// <param name="TaskId">The task, as the asker named it.</param>
/// <param name="Kind">One of <see cref="AiTaskKinds"/>.</param>
/// <param name="AccountId">The account the work was asked for.</param>
/// <param name="Reason">A stable <c>ai.*</c> code.</param>
/// <param name="IsRetryable">Whether asking again could plausibly succeed.</param>
/// <param name="FailedAt">When it stopped.</param>
[IntegrationEvent("Ai.AiTaskFailed", 1)]
public sealed record AiTaskFailedV1(
    Guid TaskId,
    string Kind,
    string AccountId,
    string Reason,
    bool IsRetryable,
    DateTimeOffset FailedAt) : IIntegrationEvent, IAccountMessage;

/// <summary>
/// The AI service has erased what it held about an account (PC-53): its allowance, its periods, its holds, its tasks
/// and the provenance of every call made for it. Identity completes the deletion once every participant has
/// answered.
/// </summary>
[IntegrationEvent("Ai.AccountDataErased", 1)]
public sealed record AccountDataErasedV1(string AccountId, DateTimeOffset ErasedAt)
    : IIntegrationEvent, IAccountMessage;
