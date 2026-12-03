using System.Text;
using System.Text.Json;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// Recipes' one consumer, over the consumer host: duplicate delivery, out-of-order delivery, unknown fields and
/// poison input (<c>.claude/rules/messaging.md</c>, "Testing").
/// </summary>
public class ConsumerTests
{
    [Fact]
    public async Task A_ready_picture_is_projected_and_recorded_in_the_inbox()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var picture = TestPictures.Ready(Guid.CreateVersion7());

        var delivered = await recipes.DeliverPictureAsync(picture);

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.Equal(1, await recipes.Host.InboxCountAsync());
        Assert.Equal(picture.Renditions.Count, await recipes.RenditionCountAsync(picture.AssetId));
    }

    [Fact]
    public async Task The_same_delivery_twice_is_completed_once_and_changes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var picture = TestPictures.Ready(Guid.CreateVersion7());
        var messageId = Guid.NewGuid();

        await recipes.DeliverPictureAsync(picture, envelope => envelope.MessageId = messageId);
        var renditions = await recipes.RenditionCountAsync(picture.AssetId);

        var again = await recipes.DeliverPictureAsync(picture, envelope => envelope.MessageId = messageId);

        Assert.Equal(DeliveryKind.Completed, again.Kind);
        Assert.Equal(1, await recipes.Host.InboxCountAsync());
        Assert.Equal(renditions, await recipes.RenditionCountAsync(picture.AssetId));
    }

    [Fact]
    public async Task An_out_of_order_delivery_does_not_undo_a_newer_one()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var assetId = Guid.CreateVersion7();
        var now = recipes.Host.Clock.UtcNow;

        await recipes.DeliverPictureAsync(
            TestPictures.Ready(assetId, altText: "Newer."), envelope => envelope.OccurredAt = now);

        var older = await recipes.DeliverPictureAsync(
            TestPictures.Ready(assetId, altText: "Older."), envelope => envelope.OccurredAt = now.AddMinutes(-10));

        // Completed, not retried: an older event is handled by ignoring it (ProjectionGuard).
        Assert.Equal(DeliveryKind.Completed, older.Kind);

        var recipe = await recipes.PublishedAsync("Chicken", heroPictureAssetId: assetId);
        Assert.Equal("Newer.", recipe.HeroPicture!.AltText);
    }

    [Fact]
    public async Task An_unknown_field_a_newer_producer_added_is_ignored()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var picture = TestPictures.Ready(Guid.CreateVersion7());

        var body = JsonSerializer.SerializeToNode(picture, MessageEnvelope.JsonOptions)!.AsObject();
        body["somethingMediaAddedLater"] = "a value this version knows nothing about";
        body["renditions"]!.AsArray()[0]!.AsObject()["anotherNewField"] = 7;

        var envelope = new Envelope
        {
            MessageId = Guid.NewGuid(),
            EventType = MessageType.Of(typeof(MediaReadyV1)).EventType,
            OccurredAt = recipes.Host.Clock.UtcNow,
            CorrelationId = Guid.NewGuid().ToString("N"),
            Producer = "Media",
        };

        // A newer field on the envelope too: a consumer ignores what it does not know rather than refusing the
        // message (.claude/rules/messaging.md, "Versioning").
        envelope.Extra["SomeNewProperty"] = "ignored";

        var delivered = await recipes.Host.DeliverRawAsync(
            envelope.EventType!,
            envelope.ToProperties(),
            BinaryData.FromBytes(Encoding.UTF8.GetBytes(body.ToJsonString())));

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.Equal(picture.Renditions.Count, await recipes.RenditionCountAsync(picture.AssetId));
    }

    [Fact]
    public async Task A_message_with_an_asset_id_that_is_not_one_goes_to_the_dead_letter_queue()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // An id that is not one will never become one, however often it is delivered, so it is dead-lettered with a
        // reason rather than retried to the delivery limit.
        var delivered = await recipes.DeliverPictureAsync(
            TestPictures.Ready(Guid.Empty));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task A_body_that_is_not_the_event_goes_to_the_dead_letter_queue()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var envelope = new Envelope
        {
            MessageId = Guid.NewGuid(),
            EventType = MessageType.Of(typeof(MediaReadyV1)).EventType,
            OccurredAt = recipes.Host.Clock.UtcNow,
            CorrelationId = Guid.NewGuid().ToString("N"),
            Producer = "Media",
        };

        var delivered = await recipes.Host.DeliverRawAsync(
            envelope.EventType!,
            envelope.ToProperties(),
            BinaryData.FromBytes(Encoding.UTF8.GetBytes("not json at all")));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
    }
}
