using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Consumers;

/// <summary>
/// A model has read a member's draft and proposed the tags it would be browsed by (AI-04, RP.3.6). The proposal is
/// stored beside the recipe for its author to accept or not.
/// </summary>
/// <remarks>
/// <para>
/// <b>It changes nothing about the recipe.</b> A term reaches a recipe's taxonomy only through its author's own
/// accept, and there is no path from here to one (<c>.claude/rules/ai.md</c>: AI output is a proposal until the user
/// accepts it).
/// </para>
/// <para>
/// Run inside the consumer host's transaction with the inbox row, so a duplicate delivery never reaches it. An answer
/// Recipes cannot place — the recipe is gone, or has been read again since — is completed rather than retried.
/// </para>
/// </remarks>
internal sealed class RecipeTagsProposedConsumer(IRecipeAssistAnswerFacade answers)
    : IIntegrationMessageHandler<RecipeTagsProposedV1>
{
    public Task HandleAsync(
        RecipeTagsProposedV1 message, MessageContext context, CancellationToken cancellationToken) =>
        answers.TagsProposedAsync(message, cancellationToken);
}

/// <summary>
/// A model has said which canonical ingredient each unread line names (AI-04, RP.3.6). Stored as a proposal.
/// </summary>
/// <remarks>
/// <b>Nothing is parsed by this.</b> A line's parse is trusted only when it is <c>parsed</c> or <c>confirmed</c>, and
/// <c>confirmed</c> is a person's reading (PC-145). The line is exactly as the parser left it until its author
/// accepts, which is what keeps a model out of the ingredient a recipe's allergen flags are computed from.
/// </remarks>
internal sealed class RecipeLineParsesProposedConsumer(IRecipeAssistAnswerFacade answers)
    : IIntegrationMessageHandler<RecipeLineParsesProposedV1>
{
    public Task HandleAsync(
        RecipeLineParsesProposedV1 message, MessageContext context, CancellationToken cancellationToken) =>
        answers.LinesProposedAsync(message, cancellationToken);
}

/// <summary>
/// A model has estimated what each ingredient line of a draft contributes (AI-04, RP.3.6). Stored per line; the
/// figures a cook reads are totalled and divided by the serving count on every read, by Recipes.
/// </summary>
internal sealed class RecipeNutritionEstimatedConsumer(IRecipeAssistAnswerFacade answers)
    : IIntegrationMessageHandler<RecipeNutritionEstimatedV1>
{
    public Task HandleAsync(
        RecipeNutritionEstimatedV1 message, MessageContext context, CancellationToken cancellationToken) =>
        answers.NutritionEstimatedAsync(message, cancellationToken);
}

/// <summary>
/// The AI service could not do a piece of work Recipes asked for (AI-04, RP.3.6). The proposal reads
/// <c>unavailable</c> with the reason, so the author is told rather than shown an absence that reads like "there was
/// nothing to suggest".
/// </summary>
/// <remarks>
/// <para>
/// Recipes does not ask again. A failure the AI service called retryable is one <em>it</em> could be asked again
/// about, and nothing here decides to spend a cook's own allowance a second time without them; the author's panel
/// offers to ask again, which is the person deciding.
/// </para>
/// <para>
/// The subscription is filtered to the event rather than to the kind, so another capability's failure may be
/// delivered here. One naming a kind that is not one of these three, or a task Recipes never asked for, is completed
/// and ignored (<c>.claude/rules/messaging.md</c>).
/// </para>
/// </remarks>
internal sealed class RecipeAssistFailedConsumer(IRecipeAssistAnswerFacade answers)
    : IIntegrationMessageHandler<AiTaskFailedV1>
{
    public Task HandleAsync(AiTaskFailedV1 message, MessageContext context, CancellationToken cancellationToken) =>
        answers.UnavailableAsync(message, cancellationToken);
}
