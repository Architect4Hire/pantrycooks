using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Commerce.Contracts;

/// <summary>The Commerce service's names, as the rest of the platform refers to it.</summary>
public static class CommerceService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "commerce";
}

/// <summary>
/// What an affiliate link is for (GR-09, RP.4.6): one of Catalog's two kinds of thing a cook buys. Published
/// vocabulary, because the public read answers it and a page draws from the word.
/// </summary>
public static class AffiliateSubjectKinds
{
    /// <summary>A piece of equipment: one of Catalog's managed <c>equipment</c> terms.</summary>
    public const string Equipment = "equipment";

    /// <summary>A canonical ingredient. Which ones are special enough to need a link is an editor's judgement.</summary>
    public const string Ingredient = "ingredient";

    public static IReadOnlyList<string> All { get; } = [Equipment, Ingredient];

    public static bool IsKnown(string? kind) => kind is not null && All.Contains(kind, StringComparer.Ordinal);
}

/// <summary>
/// Commerce has erased everything it held about an account (<c>.claude/rules/tenancy.md</c>, "Ownership across
/// services"). One of the answers Identity waits for before an account's deletion is complete (PC-53).
/// </summary>
/// <remarks>
/// What Commerce holds about a person today is who took each recorded action on an affiliate link. The action stays
/// and loses whom it names (<c>AccountErasure.Anonymize</c>). An account that never took one still answers.
/// </remarks>
/// <param name="AccountId">The account that was erased.</param>
/// <param name="ErasedAt">When Commerce finished erasing it.</param>
[IntegrationEvent("Commerce.AccountDataErased", 1)]
public sealed record AccountDataErasedV1(string AccountId, DateTimeOffset ErasedAt)
    : IIntegrationEvent, IAccountMessage;
