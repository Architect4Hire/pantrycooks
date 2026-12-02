namespace PantryCooks.BuildingBlocks.Messages;

/// <summary>
/// A message one service sends another over Service Bus, declared in a <c>*.Contracts</c> assembly as a
/// <c>&lt;Name&gt;V&lt;N&gt;</c> record carrying ids and the facts a consumer needs — never a whole aggregate, a
/// secret, a token, a prompt body, or a member's diets and allergens (<c>.claude/rules/messaging.md</c>,
/// "Envelope"). Every concrete type carries exactly one <see cref="IntegrationEventAttribute"/> or
/// <see cref="IntegrationCommandAttribute"/>.
/// </summary>
public interface IIntegrationMessage;

/// <summary>A fact others may react to, published on the producer's topic <c>&lt;service&gt;-events</c>.</summary>
public interface IIntegrationEvent : IIntegrationMessage;

/// <summary>Work exactly one other service must do, sent to that service's queue and owned by its Contracts.</summary>
public interface IIntegrationCommand : IIntegrationMessage;

/// <summary>A message about household-owned data: its <c>HouseholdId</c> travels in the envelope too.</summary>
public interface IHouseholdMessage
{
    Guid HouseholdId { get; }
}

/// <summary>A message about account-owned data: its <c>AccountId</c> travels in the envelope too.</summary>
public interface IAccountMessage
{
    string AccountId { get; }
}

/// <summary>
/// A message a consumer must handle in order with the others for the same aggregate (a shopping list's lines, a
/// pantry item's deltas). Its <see cref="OrderingKey"/> — the aggregate id — becomes the Service Bus session id,
/// and the subscription or queue that receives it is declared session-enabled in the AppHost.
/// </summary>
public interface IOrderedMessage
{
    string OrderingKey { get; }
}

/// <summary>
/// Names an event: <c>&lt;Service&gt;.&lt;Name&gt;</c> and its version, on the wire <c>&lt;Service&gt;.&lt;Name&gt;.v&lt;N&gt;</c>.
/// </summary>
/// <remarks>
/// The first segment of the name is the producer: an event is only ever published by the service that owns it, on
/// that service's topic.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class IntegrationEventAttribute(string name, int version) : Attribute
{
    public string Name { get; } = name;

    public int Version { get; } = version;
}

/// <summary>Names a command and the queue that receives it.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class IntegrationCommandAttribute(string name, int version, string queue) : Attribute
{
    public string Name { get; } = name;

    public int Version { get; } = version;

    public string Queue { get; } = queue;
}
