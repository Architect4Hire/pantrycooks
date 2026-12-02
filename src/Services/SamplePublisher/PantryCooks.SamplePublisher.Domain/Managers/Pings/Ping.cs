using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Results;

namespace PantryCooks.SamplePublisher.Domain.Managers.Pings;

/// <summary>A ping: a line of text, recorded and published. Platform data with no owner, for the sample only.</summary>
public class Ping
{
    public Guid Id { get; set; }

    public string Message { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class PingConfiguration : IEntityTypeConfiguration<Ping>
{
    public void Configure(EntityTypeBuilder<Ping> builder)
    {
        builder.ToTable("Pings");
        builder.HasKey(ping => ping.Id);
        builder.Property(ping => ping.Id).ValueGeneratedNever();
        builder.Property(ping => ping.Message).IsRequired().HasMaxLength(PingRules.MessageMaxLength);
    }
}

public static class PingRules
{
    public const int MessageMaxLength = 200;
}

public static class PingErrorCodes
{
    public const string NotFound = "sample.ping.not_found";

    public const string MessageInvalid = "sample.ping.message_invalid";
}

/// <summary>HTTP input: a ping to record.</summary>
public sealed record CreatePingViewModel(string? Message);

/// <summary>Application output: a recorded ping.</summary>
public sealed record PingServiceModel(Guid PingId, string Message, DateTimeOffset CreatedAt);

internal static class PingErrors
{
    public static OperationError NotFound() => OperationError.Of(PingErrorCodes.NotFound, "There is no such ping.");

    public static OperationError MessageInvalid() => OperationError.ForField(
        PingErrorCodes.MessageInvalid,
        "The ping could not be recorded.",
        "message",
        $"A message is 1 to {PingRules.MessageMaxLength} characters.");
}
