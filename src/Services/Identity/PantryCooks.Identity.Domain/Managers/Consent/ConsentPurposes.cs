namespace PantryCooks.Identity.Domain.Managers.Consent;

/// <summary>
/// What PantryCooks asks consent for (RP.0.8, NF-09), each with the version of its wording. Raising a version makes
/// every earlier answer to that purpose unset again, so the person is asked again; the wording itself is served with
/// its key, so no client names a purpose's meaning on its own.
/// </summary>
/// <remarks>
/// There is no advertising purpose: an identifier sent to an ad network is sharing personal data, which NF-09 and
/// RP.0.8 rule out. Whether display ads (RP.4.7) may ever ask for it is the owner's call, made there; adding a purpose
/// is not a breaking change. Strictly necessary storage — the session, the antiforgery token, the theme and the consent choice itself — is not
/// a purpose: it is said in the banner, never offered as a choice. An unset purpose behaves as denied.
/// </remarks>
public static class ConsentPurposes
{
    public const int KeyMaxLength = 32;

    /// <summary>First-party funnel events with an identifier (RP.0.11, NF-11). Without it, anonymous counts only.</summary>
    public const string Analytics = "analytics";

    /// <summary>
    /// Keeping the account's diets and allergens (RP.0.7), which can be health data. Explicit, asked on the
    /// preferences page; withdrawing it erases them.
    /// </summary>
    public const string SensitivePreferences = "sensitive-preferences";

    /// <summary>Asked by the consent banner, on every page, signed in or not.</summary>
    public const string AskedByBanner = "banner";

    /// <summary>Asked on the preferences page, before diets or allergens are kept.</summary>
    public const string AskedByPreferences = "preferences";

    public static readonly IReadOnlyList<ConsentPurpose> All =
    [
        new(Analytics, 1, AskedByBanner,
            "Measure how PantryCooks is used",
            "Count what you view, save, plan and cook with an identifier, so we can tell what helps. Without it, we count "
            + "visits anonymously. Nothing is shared with an analytics company."),
        new(SensitivePreferences, 1, AskedByPreferences,
            "Keep my diets and allergies",
            "Store the diets you follow and the allergies you avoid, so PantryCooks can filter recipes for them. They are "
            + "never shared with an advertiser, an analytics company or a grocery partner. Withdraw this and they are erased."),
    ];

    /// <summary>The consent banner.</summary>
    public const string FromBanner = "banner";

    /// <summary>The privacy settings page.</summary>
    public const string FromSettings = "settings";

    /// <summary>The banner, answered before signing in, carried to the account at sign-in.</summary>
    public const string FromVisit = "visit";

    /// <summary>The preferences page.</summary>
    public const string FromPreferences = "preferences";

    public static readonly IReadOnlyList<string> Sources = [FromBanner, FromSettings, FromVisit, FromPreferences];

    public static ConsentPurpose? Find(string? key) => All.FirstOrDefault(purpose => purpose.Key == key);

    /// <summary>
    /// Whether an answer counts as yes now: it was yes, and it was given to the wording this purpose shows today.
    /// An answer to older words is unset, which behaves as denied — the rule the record's reads apply, applied here
    /// to the answer the account row carries (RP.0.11, PC-74).
    /// </summary>
    public static bool IsGrantedNow(string purposeKey, int? answeredVersion, bool granted) =>
        granted && Find(purposeKey) is { } purpose && answeredVersion == purpose.Version;
}

/// <param name="Key">Stable: renaming one is a breaking change.</param>
/// <param name="Version">The version of <paramref name="Label"/> and <paramref name="Description"/>.</param>
/// <param name="AskedBy">Where it is asked: <see cref="ConsentPurposes.AskedByBanner"/> or <see cref="ConsentPurposes.AskedByPreferences"/>.</param>
public sealed record ConsentPurpose(string Key, int Version, string AskedBy, string Label, string Description)
{
    /// <summary>
    /// The state the account's latest decision gives this purpose: unset when there is none, or when it answered an
    /// older version of the wording.
    /// </summary>
    internal string StateOf(ConsentDecisionRecord? latest) =>
        latest is null || latest.Version != Version
            ? ConsentStates.Unset
            : latest.Granted ? ConsentStates.Granted : ConsentStates.Denied;
}

/// <summary>A consent decision as the layers below the facade pass it. Never leaves the service.</summary>
internal sealed record ConsentDecisionRecord(string Purpose, int Version, bool Granted, string Source, DateTimeOffset RecordedAt);
