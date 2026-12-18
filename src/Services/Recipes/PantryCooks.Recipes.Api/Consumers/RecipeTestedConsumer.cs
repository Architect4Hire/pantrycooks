using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Api.Consumers;

/// <summary>
/// The test kitchen has recorded a verdict on a recipe, or taken one back (ED-01, RP.4.2): Recipes marks the recipe
/// tested with the date and the kitchen's notes, or takes the mark off. This is the only way a recipe becomes tested
/// — only the service that owns a thing changes it (<c>.claude/rules/services.md</c>, "Communication"), and since
/// this change no route of Recipes' own sets the mark at all (PC-138).
/// </summary>
/// <remarks>
/// <para>
/// Run inside the consumer host's transaction, with the message recorded in the inbox in that same transaction, so a
/// duplicate delivery never reaches it. It is idempotent beyond that too: a verdict no newer than the one in effect
/// writes nothing, so a withdrawal overtaken by a fresh test cannot take a live badge down, however the deliveries
/// arrive.
/// </para>
/// <para>
/// Applying it restages the recipe's publication, so Search's index, the hubs and the home feed carry the badge that
/// the recipe page carries.
/// </para>
/// </remarks>
internal sealed partial class RecipeTestedConsumer(
    IRecipeTestKitchenFacade kitchen, ILogger<RecipeTestedConsumer> logger)
    : IIntegrationMessageHandler<RecipeTestedV1>
{
    public async Task HandleAsync(
        RecipeTestedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var applied = await kitchen.ApplyAsync(message, cancellationToken).ConfigureAwait(false);

        if (applied == TestKitchenApplication.Unusable)
        {
            // A producer defect no retry will cure: no recipe, or no revision to order the verdict by.
            throw new PoisonMessageException("The test kitchen's verdict cannot be applied: it names no recipe or no revision.");
        }

        // What it did, never the recipe's title and never the kitchen's words.
        LogApplied(logger, applied);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The test kitchen's verdict left the recipe {Applied}.")]
    private static partial void LogApplied(ILogger logger, TestKitchenApplication applied);
}
