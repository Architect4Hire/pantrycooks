using Microsoft.Extensions.AI;

namespace PantryCooks.Ai.Tests.Support;

/// <summary>
/// A chat client a test drives: it answers what the test queued, or throws what the test queued, and records what it
/// was sent.
/// </summary>
/// <remarks>
/// <para>
/// A fake rather than a stub with a canned answer. Every test that uses it says what the provider does — the right
/// answer, a malformed one, a reply cut off at the ceiling, a rate limit, a safety block — because the gateway's whole
/// job is deciding what to do with each of those.
/// </para>
/// <para>
/// It records the messages it was sent so a test can assert what reached the model: that the system message carries
/// the policy and the task, that untrusted text is in the user message and nowhere else, and that the ceiling was on
/// the request. Nothing else in this assembly is allowed to make a real provider call — only the opt-in live check
/// does, and only when a connection string is supplied.
/// </para>
/// </remarks>
public sealed class FakeChatClient : IChatClient
{
    private readonly Queue<Func<ChatResponse>> answers = new();

    /// <summary>Every call, in order: what was sent and with which options.</summary>
    public List<(IReadOnlyList<ChatMessage> Messages, ChatOptions? Options)> Calls { get; } = [];

    /// <summary>
    /// Run while the provider is "answering", for a test about what happens to a run that is still in flight.
    /// </summary>
    /// <remarks>
    /// The only way to arrange the state the architecture review found: a run whose hold the sweep expired while the
    /// call was still going. Nothing in the service calls this; it is the seam a test needs to stand inside a run.
    /// </remarks>
    public Action? OnCall { get; set; }

    /// <summary>What the model says next.</summary>
    public FakeChatClient Answers(string text, ChatFinishReason? finishReason = null, int? input = null, int? output = null)
    {
        answers.Enqueue(() => new ChatResponse(new ChatMessage(ChatRole.Assistant, text))
        {
            FinishReason = finishReason ?? ChatFinishReason.Stop,
            ModelId = "fake-model",
            Usage = input is null && output is null
                ? null
                : new UsageDetails { InputTokenCount = input, OutputTokenCount = output },
        });

        return this;
    }

    /// <summary>The provider throws next.</summary>
    public FakeChatClient Throws(Exception exception)
    {
        answers.Enqueue(() => throw exception);
        return this;
    }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);

        Calls.Add(([.. messages], options));
        OnCall?.Invoke();

        if (answers.Count == 0)
        {
            throw new InvalidOperationException(
                "The fake provider was called more times than the test said it would be. That is the finding: the "
                + "gateway is bounded to one ask plus at most one correction.");
        }

        return Task.FromResult(answers.Dequeue()());
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Nothing in PantryCooks streams a model's answer yet.");

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);

        return serviceType.IsInstanceOfType(this) && serviceKey is null ? this : null;
    }

    public void Dispose()
    {
    }
}
