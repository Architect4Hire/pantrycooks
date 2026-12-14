using System.Globalization;
using System.Net;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Data.SqlClient;

namespace PantryCooks.EndToEnd;

/// <summary>
/// The moderation queue (RP.3.2, AD-02) across the real stack: the queue refused to everyone but a moderator, a
/// submitted recipe travelling the real Service Bus emulator into the queue, and a moderator's decision travelling
/// back so Recipes publishes the recipe — the whole loop the recipe page, the search and the hubs hang from.
/// </summary>
/// <remarks>
/// <para>
/// <b>The submission is put on the bus by this journey</b>, with the envelope Recipes' outbox will write, because no
/// route submits a recipe until the guided form (CM-01, RP.3.5, PC-255). Everything after that is the system's own:
/// the subscription's filter, Community's inbox and transaction, its outbox, Recipes' consumer, and the public read.
/// </para>
/// <para>
/// The recipe is moved to <c>submitted</c> in Recipes' own table for the same reason, as the platform roles are
/// granted in Identity's own tables for want of a route (RP.0.9).
/// </para>
/// </remarks>
[Collection(AppHostCollection.Name)]
public sealed class ModerationJourneyTests(AppHostFixture app)
{
    /// <summary>The platform roles' fixed ids, as Identity's migration seeds them.</summary>
    private const string ModeratorRoleId = "0193a6c0-0000-7000-8000-000000000001";

    private const string EditorRoleId = "0193a6c0-0000-7000-8000-000000000002";

    private const string Queue = "/api/v1/admin/moderation/items";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_queue_is_a_moderators_and_a_decision_on_it_publishes_the_recipe()
    {
        // A visitor and a signed-in cook are refused; so is an editor, because no platform role implies another.
        using var visitor = new Browser(app);
        using var refusedAnonymous = await visitor.Client.GetAsync(Queue, Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, refusedAnonymous.StatusCode);

        using var cook = new Browser(app);
        await Journeys.SignedUpAndInAsync(app, cook);
        using var refusedCook = await cook.Client.GetAsync(Queue, Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, refusedCook.StatusCode);

        // An editor writes the recipe, as the submission form will on its author's behalf.
        using var editor = new Browser(app);
        var editorEmail = await Journeys.SignedUpAsync(app, editor);
        await GrantAsync(editorEmail, EditorRoleId);
        using var editorIn = await editor.PostAsync("/bff/sign-in", new { email = editorEmail, password = Journeys.Password });
        Assert.Equal(HttpStatusCode.OK, editorIn.StatusCode);

        var slug = $"moderated-soup-{Guid.CreateVersion7():N}";
        using var created = await editor.PostAsync("/api/v1/admin/recipes", new
        {
            title = "A moderated soup",
            slug,
            summary = "A good supper.",
            ingredientGroups = new[]
            {
                new { name = (string?)null, lines = new[] { new { text = "2 courgettes" } } },
            },
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var recipe = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync(Cancel), Journeys.Json);
        var recipeId = recipe.GetProperty("id").GetGuid();
        var version = recipe.GetProperty("version").GetInt32();

        using var editorRefused = await editor.Client.GetAsync(Queue, Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, editorRefused.StatusCode);

        // A moderator reads an empty queue.
        using var moderator = new Browser(app);
        var moderatorEmail = await Journeys.SignedUpAsync(app, moderator);
        await GrantAsync(moderatorEmail, ModeratorRoleId);
        using var moderatorIn = await moderator.PostAsync("/bff/sign-in", new { email = moderatorEmail, password = Journeys.Password });
        Assert.Equal(HttpStatusCode.OK, moderatorIn.StatusCode);

        var empty = await moderator.GetAsync<JsonElement>(Queue);
        Assert.Equal(0, empty.GetProperty("items").GetArrayLength());

        // The submission: the recipe leaves the editors' desk for moderation, and says so on the bus.
        await SubmitAsync(recipeId, version, "A moderated soup");

        var item = await EventuallyAsync(async () =>
        {
            var queue = await moderator.GetAsync<JsonElement>(Queue);
            foreach (var row in queue.GetProperty("items").EnumerateArray())
            {
                if (row.GetProperty("subjectId").GetGuid() == recipeId)
                {
                    return row;
                }
            }

            return null;
        }, "The submitted recipe did not reach the moderation queue.");

        Assert.Equal("recipe-submission", item.GetProperty("kind").GetString());
        Assert.Equal("pending", item.GetProperty("state").GetString());
        Assert.Equal("A moderated soup", item.GetProperty("title").GetString());

        // A refusal with no words is refused, because the author is shown it (PC-258).
        using var noReason = await moderator.PostAsync(
            $"{Queue}/{item.GetProperty("id").GetGuid()}/decisions",
            new { version = item.GetProperty("version").GetInt32(), decision = "rejected", reason = (string?)null });
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

        // The approval: Community records it, publishes it, and Recipes publishes the recipe.
        using var approved = await moderator.PostAsync(
            $"{Queue}/{item.GetProperty("id").GetGuid()}/decisions",
            new { version = item.GetProperty("version").GetInt32(), decision = "approved", reason = (string?)null });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        var published = await EventuallyAsync(async () =>
        {
            using var answer = await visitor.Client.GetAsync($"/api/v1/recipes/{slug}", Cancel);
            return answer.StatusCode == HttpStatusCode.OK
                ? JsonSerializer.Deserialize<JsonElement>(await answer.Content.ReadAsStringAsync(Cancel), Journeys.Json)
                : (JsonElement?)null;
        }, "Recipes did not publish the approved recipe.");

        Assert.Equal("A moderated soup", published.GetProperty("title").GetString());
    }

    /// <summary>
    /// Moves the recipe to <c>submitted</c> and publishes <c>Recipes.RecipeSubmitted.v1</c> with the envelope
    /// Recipes' outbox will write, since no route does either yet (PC-255).
    /// </summary>
    private async Task SubmitAsync(Guid recipeId, int version, string title)
    {
        await using (var connection = new SqlConnection(await app.ConnectionStringAsync("pantrycooks")))
        {
            await connection.OpenAsync(Cancel);
            await using var command = connection.CreateCommand();
            command.CommandText =
                "UPDATE [recipes].[Recipes] SET [Status] = 'submitted', [Source] = 'community' WHERE [Id] = @id";
            command.Parameters.AddWithValue("@id", recipeId);
            Assert.Equal(1, await command.ExecuteNonQueryAsync(Cancel));
        }

        await using var bus = new ServiceBusClient(await app.ConnectionStringAsync("messaging"));
        await using var sender = bus.CreateSender("recipes-events");

        var occurred = DateTimeOffset.UtcNow;
        var message = new ServiceBusMessage(BinaryData.FromObjectAsJson(
            new { recipeId, version, title, authorAccountId = (string?)null, submittedAt = occurred },
            Journeys.Json))
        {
            MessageId = Guid.CreateVersion7().ToString(),
        };

        // The envelope's property names, written out rather than referenced: this project knows the AppHost and the
        // wire, not the building blocks (.claude/rules/messaging.md, "Envelope").
        message.ApplicationProperties["MessageId"] = message.MessageId;
        message.ApplicationProperties["EventType"] = "Recipes.RecipeSubmitted.v1";
        message.ApplicationProperties["OccurredAt"] = occurred.ToString("O", CultureInfo.InvariantCulture);
        message.ApplicationProperties["CorrelationId"] = Guid.CreateVersion7().ToString("N");
        message.ApplicationProperties["Producer"] = "Recipes";

        await sender.SendMessageAsync(message, Cancel);
    }

    private async Task GrantAsync(string email, string roleId)
    {
        await using var connection = new SqlConnection(await app.ConnectionStringAsync("pantrycooks"));
        await connection.OpenAsync(Cancel);
        await using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO [identity].[AccountRoles] ([UserId], [RoleId]) SELECT [Id], @role FROM [identity].[Accounts] WHERE [Email] = @email";
        command.Parameters.AddWithValue("@role", Guid.Parse(roleId));
        command.Parameters.AddWithValue("@email", email);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Cancel));
    }

    private static async Task<JsonElement> EventuallyAsync(Func<Task<JsonElement?>> attempt, string whatDidNotHappen)
    {
        for (var tries = 0; tries < 60; tries++)
        {
            if (await attempt() is { } answer)
            {
                return answer;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), Cancel);
        }

        throw new InvalidOperationException(whatDidNotHappen);
    }
}
