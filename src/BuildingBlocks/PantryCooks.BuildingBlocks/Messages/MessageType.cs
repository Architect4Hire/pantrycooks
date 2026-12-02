using System.Collections.Concurrent;
using System.Reflection;
using System.Text.RegularExpressions;

namespace PantryCooks.BuildingBlocks.Messages;

/// <summary>What the envelope says about one message type: its wire name, owning service and destination.</summary>
/// <param name="ClrType">The contract type.</param>
/// <param name="EventType">The wire name, <c>&lt;Service&gt;.&lt;Name&gt;.v&lt;N&gt;</c>.</param>
/// <param name="Service">The first segment of the name.</param>
/// <param name="Destination">The topic (an event) or queue (a command) it is sent to.</param>
/// <param name="IsCommand">Whether it is a command.</param>
public sealed partial record MessageType(Type ClrType, string EventType, string Service, string Destination, bool IsCommand)
{
    private static readonly ConcurrentDictionary<Type, MessageType> Cache = new();

    /// <summary>Reads, and checks, a contract type's declaration. Throws for a type that is not a valid message.</summary>
    public static MessageType Of(Type type) => Cache.GetOrAdd(type, Describe);

    public static MessageType Of<T>() where T : IIntegrationMessage => Of(typeof(T));

    /// <summary>The topic a service publishes its events on: <c>&lt;service&gt;-events</c>.</summary>
    public static string TopicFor(string service) => service.ToLowerInvariant() + "-events";

    /// <summary>Every message type declared in an assembly, for the contract snapshot and for startup checks.</summary>
    public static IReadOnlyList<MessageType> DeclaredIn(Assembly assembly) =>
    [
        .. assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IIntegrationMessage).IsAssignableFrom(type))
            .Select(Of)
            .OrderBy(message => message.EventType, StringComparer.Ordinal),
    ];

    private static MessageType Describe(Type type)
    {
        var isEvent = typeof(IIntegrationEvent).IsAssignableFrom(type);
        var isCommand = typeof(IIntegrationCommand).IsAssignableFrom(type);
        if (isEvent == isCommand)
        {
            throw Invalid(type, "it must be exactly one of IIntegrationEvent and IIntegrationCommand");
        }

        var eventAttribute = type.GetCustomAttribute<IntegrationEventAttribute>();
        var commandAttribute = type.GetCustomAttribute<IntegrationCommandAttribute>();

        string name;
        int version;
        string? queue = null;

        if (isEvent && eventAttribute is not null && commandAttribute is null)
        {
            (name, version) = (eventAttribute.Name, eventAttribute.Version);
        }
        else if (isCommand && commandAttribute is not null && eventAttribute is null)
        {
            (name, version, queue) = (commandAttribute.Name, commandAttribute.Version, commandAttribute.Queue);
        }
        else
        {
            throw Invalid(type, "an event carries [IntegrationEvent] and a command [IntegrationCommand], and only that one");
        }

        if (!NamePattern().IsMatch(name))
        {
            throw Invalid(type, $"'{name}' is not <Service>.<Name> in PascalCase");
        }

        if (version < 1)
        {
            throw Invalid(type, "its version starts at 1");
        }

        if (!type.Name.EndsWith($"V{version}", StringComparison.Ordinal))
        {
            throw Invalid(type, $"a version-{version} contract is named <Name>V{version}");
        }

        if (isCommand && string.IsNullOrWhiteSpace(queue))
        {
            throw Invalid(type, "a command names the queue that receives it");
        }

        var service = name[..name.IndexOf('.', StringComparison.Ordinal)];
        return new MessageType(type, $"{name}.v{version}", service, queue ?? TopicFor(service), isCommand);
    }

    private static InvalidOperationException Invalid(Type type, string reason) =>
        new($"{type.FullName} is not a valid integration message: {reason}.");

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*\\.[A-Z][A-Za-z0-9]*$")]
    private static partial Regex NamePattern();
}
