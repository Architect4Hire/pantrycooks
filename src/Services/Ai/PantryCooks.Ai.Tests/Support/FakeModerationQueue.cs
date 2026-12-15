using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Community.Contracts;

namespace PantryCooks.Ai.Tests.Support;

/// <summary>
/// Community's internal read, as a test drives it: it answers the item the test put there, or throws what the test
/// queued, and records what it was asked for.
/// </summary>
/// <remarks>
/// A fake rather than a stub, because what the capability does with each answer is the thing worth testing: an item
/// that is gone, a Community that is down, and an answer about a different item each take a different path.
/// </remarks>
public sealed class FakeModerationQueue : IModerationQueueGateway
{
    private readonly Dictionary<Guid, ModerationQueueItemV1> items = [];

    /// <summary>Every id it was asked about, in order.</summary>
    public List<Guid> Asked { get; } = [];

    /// <summary>What it throws instead of answering, or null.</summary>
    public Exception? Throws { get; set; }

    /// <summary>What it answers whatever it is asked, or null to answer from <see cref="Holds"/>.</summary>
    public ModerationQueueItemV1? AnswersInstead { get; set; }

    /// <summary>Puts one item there, as Community's queue holds it.</summary>
    public ModerationQueueItemV1 Holds(
        Guid itemId,
        string title,
        string kind = ModerationKinds.RecipeSubmission,
        string state = "pending")
    {
        var item = new ModerationQueueItemV1(
            itemId, kind, "recipes", Guid.CreateVersion7(), 1, title, state);

        items[itemId] = item;
        return item;
    }

    public Task<ModerationQueueItemV1?> FindAsync(Guid itemId, CancellationToken cancellationToken)
    {
        Asked.Add(itemId);

        if (Throws is { } exception)
        {
            throw exception;
        }

        return Task.FromResult(
            AnswersInstead ?? (items.TryGetValue(itemId, out var item) ? item : null));
    }
}
