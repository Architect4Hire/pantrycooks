using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Data.SqlClient;

namespace PantryCooks.EndToEnd;

/// <summary>
/// THROWAWAY (RP.0.3): the building blocks end to end on the emulator, through the two sample services. RP.0.5
/// replaces this journey with the first real service's.
/// </summary>
/// <remarks>
/// A request through the gateway writes a ping and its event in one transaction; the outbox dispatcher publishes it
/// to <c>samplepublisher-events</c>; the consumer's subscription, filtered to that type, delivers it; the consumer
/// projects it through its inbox; and the consumer reads the ping back from its owner with a service token minted by
/// the gateway. Then the bus is given a duplicate and two poison messages directly, as a broken producer would.
/// </remarks>
[Collection(AppHostCollection.Name)]
public sealed class SampleJourneyTests(AppHostFixture app)
{
    private const string Topic = "samplepublisher-events";
    private const string Subscription = "sampleconsumer";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private sealed record Ping(Guid PingId, string Message);

    private sealed record PongOrigin(Guid PingId, string ProjectedMessage, string OriginMessage);

    [Fact]
    public async Task A_ping_through_the_gateway_reaches_the_consumer_and_is_read_back_with_a_service_token()
    {
        using var created = await app.Gateway.PostAsJsonAsync("/api/v1/sample/pings", new { message = "journey" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var ping = (await created.Content.ReadFromJsonAsync<Ping>(Json, Cancel))!;

        // Eventually consistent: the outbox, the bus and the consumer, within seconds.
        await Eventually(async () =>
        {
            using var pong = await app.Gateway.GetAsync($"/api/v1/sample/pongs/{ping.PingId}", Cancel);
            return pong.StatusCode == HttpStatusCode.OK;
        });

        using var origin = await app.Gateway.GetAsync($"/api/v1/sample/pongs/{ping.PingId}/origin", Cancel);
        Assert.Equal(HttpStatusCode.OK, origin.StatusCode);
        var read = (await origin.Content.ReadFromJsonAsync<PongOrigin>(Json, Cancel))!;
        Assert.Equal("journey", read.ProjectedMessage);
        Assert.Equal("journey", read.OriginMessage);

        // One message on the publisher's side, sent; one handled message on the consumer's.
        Assert.Equal("Sent", await ScalarAsync<string>(
            "SELECT CASE [Status] WHEN 2 THEN 'Sent' ELSE 'Not sent' END FROM [samplepublisher].[OutboxMessages] WHERE [Body] LIKE @like",
            ("@like", $"%{ping.PingId}%")));
    }

    [Fact]
    public async Task Internal_routes_are_not_reachable_from_a_browser_and_refuse_a_caller_without_a_service_token()
    {
        using var throughGateway = await app.Gateway.PostAsync("/internal/v1/tokens", content: null, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, throughGateway.StatusCode);

        using var publisher = app.Client("samplepublisher-api");
        using var direct = await publisher.GetAsync($"/internal/v1/sample/pings/{Guid.NewGuid()}", Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, direct.StatusCode);
        Assert.Equal("application/problem+json", direct.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_message_delivered_twice_is_handled_once()
    {
        var messageId = Guid.NewGuid();
        var pingId = Guid.NewGuid();

        await SendAsync(messageId, $$"""{"pingId":"{{pingId}}","message":"twice"}""");
        await SendAsync(messageId, $$"""{"pingId":"{{pingId}}","message":"twice"}""");

        await Eventually(async () => await ScalarAsync<int>(
            "SELECT COUNT(*) FROM [sampleconsumer].[Pongs] WHERE [PingId] = @id", ("@id", pingId)) == 1);

        // Both deliveries have been processed once the queue is empty; the inbox holds the message once.
        await Eventually(async () => await ActiveMessageCountAsync() == 0);
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM [sampleconsumer].[InboxMessages] WHERE [MessageId] = @id", ("@id", messageId)));
    }

    [Theory]
    [InlineData("""{"pingId":"not-a-guid","message":"x"}""", "body.invalid")]
    [InlineData("""{"pingId":"0b8a2b2e-7c38-4f7c-9a59-3d6a0f0b2a11","message":" "}""", "handler.poison")]
    public async Task A_poison_message_is_dead_lettered_with_its_reason(string body, string reason)
    {
        var messageId = Guid.NewGuid();
        await SendAsync(messageId, body);

        await using var client = new ServiceBusClient(await app.ConnectionStringAsync("messaging"));
        await using var deadLetters = client.CreateReceiver(Topic, Subscription,
            new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });

        ServiceBusReceivedMessage? found = null;
        await Eventually(async () =>
        {
            foreach (var message in await deadLetters.PeekMessagesAsync(100, cancellationToken: Cancel))
            {
                if (message.MessageId == messageId.ToString())
                {
                    found = message;
                }
            }

            return found is not null;
        });

        Assert.Equal(reason, found!.DeadLetterReason);
        Assert.DoesNotContain("not-a-guid", found.DeadLetterErrorDescription ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>Puts a <c>SamplePublisher.Pinged.v1</c> on the topic with a complete envelope, as the outbox would.</summary>
    private async Task SendAsync(Guid messageId, string body)
    {
        await using var client = new ServiceBusClient(await app.ConnectionStringAsync("messaging"));
        await using var sender = client.CreateSender(Topic);

        var message = new ServiceBusMessage(BinaryData.FromString(body))
        {
            MessageId = messageId.ToString(),
            ContentType = "application/json",
            Subject = "SamplePublisher.Pinged.v1",
        };
        message.ApplicationProperties["MessageId"] = messageId.ToString();
        message.ApplicationProperties["EventType"] = "SamplePublisher.Pinged.v1";
        message.ApplicationProperties["OccurredAt"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        message.ApplicationProperties["CorrelationId"] = "end-to-end";
        message.ApplicationProperties["Producer"] = "SamplePublisher";

        await sender.SendMessageAsync(message, Cancel);
    }

    private async Task<long> ActiveMessageCountAsync()
    {
        await using var client = new ServiceBusClient(await app.ConnectionStringAsync("messaging"));
        await using var receiver = client.CreateReceiver(Topic, Subscription);
        return (await receiver.PeekMessagesAsync(10, cancellationToken: Cancel)).Count;
    }

    private async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(await app.ConnectionStringAsync("pantrycooks"));
        await connection.OpenAsync(Cancel);
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (T)(await command.ExecuteScalarAsync(Cancel))!;
    }

    private static async Task Eventually(Func<Task<bool>> condition)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(60);
        while (!await condition())
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail("The condition did not hold within 60 seconds.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), Cancel);
        }
    }
}
