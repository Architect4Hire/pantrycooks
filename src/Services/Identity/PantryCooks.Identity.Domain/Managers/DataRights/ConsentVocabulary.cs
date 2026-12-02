namespace PantryCooks.Identity.Domain.Managers.DataRights;

/// <summary>
/// What an account may be asked to consent to (NF-09). Each purpose is one decision, and nothing but
/// <see cref="Essential"/> is assumed.
/// </summary>
public enum ConsentPurpose
{
    /// <summary>
    /// The session cookie, its antiforgery token and the key ring they are protected with. Not a choice: without
    /// them nobody can sign in at all, so it is stated in the banner and never offered as a toggle.
    /// </summary>
    Essential,

    /// <summary>First-party product analytics (RP.0.11). Denied means anonymous counts only.</summary>
    Analytics,

    /// <summary>
    /// Whether any identifier may reach an ad network (MN-01). Denied or not, an ad never receives a diet, an
    /// allergen, an account or a household (<c>.claude/rules/commerce.md</c>, "Ads").
    /// </summary>
    Advertising,

    /// <summary>
    /// Newsletter and product email (AC-04, ED-10). Transactional email — a confirmation link, a password reset,
    /// the notice that an account was deleted — is not consent-gated: it is the account's own security.
    /// </summary>
    MarketingEmail,
}

/// <summary>Where a decision was made, which is part of the proof of consent.</summary>
public enum ConsentSource
{
    /// <summary>The banner, on first visit or after the policy version changed.</summary>
    Banner,

    /// <summary>The privacy page, where a decision is reviewed and changed.</summary>
    Settings,
}

/// <summary>
/// The consent vocabulary and its policy version. The page is drawn from these lists, so it holds none of its
/// own, exactly as the preferences page is drawn from <c>PreferenceVocabulary</c>.
/// </summary>
/// <remarks>
/// <para>
/// <strong>No answer is a refusal.</strong> A purpose with no decision reads as denied, and nothing acts on it;
/// consent is never inferred from silence, from a page view or from a dismissed banner.
/// </para>
/// <para>
/// <strong>The policy version is part of a decision.</strong> When what PantryCooks does with the data changes,
/// <see cref="PolicyVersion"/> is raised; every decision taken under an older version then reads as undecided and
/// the banner asks again. A decision is never silently carried over to a policy the person has not seen.
/// </para>
/// <para>
/// There is no "do not sell or share my personal information" switch, and that is not an omission: PantryCooks
/// sells and shares no personal data at all (NF-09), so the CCPA right is met by the statement on the privacy
/// page rather than by a choice that would always have the same answer.
/// </para>
/// </remarks>
public static class ConsentVocabulary
{
    /// <summary>
    /// The version of the privacy policy a decision was taken under. Raise it when what PantryCooks does with
    /// the data changes, never for wording.
    /// </summary>
    public const int PolicyVersion = 1;

    /// <summary>Every purpose, in the order the banner and the privacy page list them.</summary>
    public static readonly IReadOnlyList<ConsentPurpose> All =
        [ConsentPurpose.Essential, ConsentPurpose.Analytics, ConsentPurpose.Advertising, ConsentPurpose.MarketingEmail];

    /// <summary>The purposes a person decides. <see cref="ConsentPurpose.Essential"/> is not one of them.</summary>
    public static readonly IReadOnlyList<ConsentPurpose> Optional =
        [ConsentPurpose.Analytics, ConsentPurpose.Advertising, ConsentPurpose.MarketingEmail];

    public static readonly IReadOnlyList<string> Sources = ["banner", "settings"];

    /// <summary>The wire spelling of every purpose, which the page sends and the row stores.</summary>
    public static IReadOnlyList<string> Purposes { get; } = [.. All.Select(Wire)];

    public static string Wire(ConsentPurpose purpose) => purpose switch
    {
        ConsentPurpose.Analytics => "analytics",
        ConsentPurpose.Advertising => "advertising",
        ConsentPurpose.MarketingEmail => "marketing-email",
        _ => "essential",
    };

    public static string Wire(ConsentSource source) => source == ConsentSource.Settings ? "settings" : "banner";

    /// <summary>The purpose a wire value names, or null when it names none.</summary>
    public static ConsentPurpose? ReadPurpose(string value) => value switch
    {
        "essential" => ConsentPurpose.Essential,
        "analytics" => ConsentPurpose.Analytics,
        "advertising" => ConsentPurpose.Advertising,
        "marketing-email" => ConsentPurpose.MarketingEmail,
        _ => null,
    };

    public static ConsentSource? ReadSource(string value) => value switch
    {
        "banner" => ConsentSource.Banner,
        "settings" => ConsentSource.Settings,
        _ => null,
    };

    /// <summary>
    /// A stored value, which this service wrote and so must be one of the terms. Throws naming the column and
    /// never the value, which is one person's own decision.
    /// </summary>
    public static ConsentPurpose RequirePurpose(string value) =>
        ReadPurpose(value) ?? throw Unknown(nameof(AccountConsentDecision.Purpose));

    /// <inheritdoc cref="RequirePurpose"/>
    public static ConsentSource RequireSource(string value) =>
        ReadSource(value) ?? throw Unknown(nameof(AccountConsentDecision.Source));

    private static InvalidOperationException Unknown(string column) =>
        new($"{nameof(AccountConsentDecision)}.{column} holds a value that is not one of its managed terms.");
}
