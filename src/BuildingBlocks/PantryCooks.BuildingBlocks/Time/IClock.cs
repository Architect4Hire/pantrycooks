using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace PantryCooks.BuildingBlocks.Time;

/// <summary>
/// The single application clock. UTC only: a household's local day is derived with its own IANA zone where a plan
/// or reminder depends on it (<c>.claude/rules/api-contract.md</c>, "Shapes"), never from the server's.
/// </summary>
/// <remarks>
/// <c>BannedSymbols.txt</c> refuses <c>DateTime.UtcNow</c>, <c>DateTimeOffset.UtcNow</c> and the server-local
/// clocks everywhere outside tests, so a test that sets the time sets it for everything it exercises.
/// </remarks>
public interface IClock
{
    /// <summary>The current instant with a zero offset.</summary>
    DateTimeOffset UtcNow { get; }
}

/// <summary>The clock over a <see cref="TimeProvider"/>, so a test substitutes a fake provider.</summary>
public sealed class SystemClock(TimeProvider time) : IClock
{
    public DateTimeOffset UtcNow => time.GetUtcNow();
}

public static class ApplicationTimeServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IClock"/> and the system <see cref="TimeProvider"/> unless one is registered.</summary>
    public static IServiceCollection AddApplicationTime(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IClock, SystemClock>();
        return services;
    }
}
