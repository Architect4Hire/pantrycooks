namespace PantryCooks.Identity.Domain.Managers.DataRights;

/// <summary>
/// One decision about one purpose, at the moment it was taken (NF-09, AC-05). <strong>Append-only</strong>: a
/// change inserts a row and never updates one, so the table is both the current state — the latest row per
/// purpose — and the proof of when consent was given and withdrawn that GDPR Article 7 asks for.
/// </summary>
/// <remarks>
/// <strong>Account-owned</strong> (<c>.claude/rules/tenancy.md</c>, "Data zones"): every read is keyed by the
/// account the session named, and the account's rows are deleted when the account is
/// (<see cref="AccountDataMap"/>). A decision that repeats the current one writes nothing, so a person toggling a
/// switch cannot grow the table.
/// </remarks>
public sealed class AccountConsentDecision
{
    /// <summary>A version 7 <c>Guid</c>, so the row's id orders the same way as the moment it was taken.</summary>
    public Guid DecisionId { get; set; }

    /// <summary>The account that decided: the owner key, set server-side from the session.</summary>
    public Guid AccountId { get; set; }

    public ConsentPurpose Purpose { get; set; }

    public bool Granted { get; set; }

    public DateTimeOffset DecidedAt { get; set; }

    /// <summary>The policy version the person was shown. A decision under an older one reads as undecided.</summary>
    public int PolicyVersion { get; set; }

    public ConsentSource Source { get; set; }
}

/// <summary>
/// One request for an export of everything the account owns (AC-05). The row is the operation resource: when it
/// was asked for, when it became ready, and when it stops working.
/// </summary>
/// <remarks>
/// <para>
/// <strong>It holds no archive.</strong> The ZIP is built from the live rows when it is downloaded, so one
/// account's diets and allergens are never copied into a second place at rest that no scheduled job exists to
/// sweep up (the owner's choice for RP.0.8). The consequence, stated in the archive's own manifest: it carries
/// the data as it stands at download, not as it stood at request.
/// </para>
/// <para>
/// <strong>Account-owned.</strong> The account is the session's; a row belonging to another account is answered
/// as not found, never as forbidden.
/// </para>
/// <para>
/// Assembly is immediate because Identity is the only service that holds anything today. When a second one does,
/// the request becomes a choreographed workflow — Identity asks each service for the account's data by event and
/// the row waits — which is why the shape is an operation resource with a readiness of its own rather than a
/// download route.
/// </para>
/// </remarks>
public sealed class AccountExport
{
    public Guid ExportId { get; set; }

    public Guid AccountId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    /// <summary>When the archive could first be downloaded. The request's own instant today.</summary>
    public DateTimeOffset ReadyAt { get; set; }

    /// <summary>After this the export is gone (410) and a new one has to be asked for.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? LastDownloadedAt { get; set; }

    public int Downloads { get; set; }
}

/// <summary>The numbers the export routes and their validation share. Never a literal in a controller.</summary>
public static class DataRightsPolicy
{
    /// <summary>How long an export can be downloaded for. Short, because the data is the person's own and sensitive.</summary>
    public static readonly TimeSpan ExportLifetime = TimeSpan.FromHours(48);

    /// <summary>
    /// Exports one account may ask for in <see cref="ExportWindow"/>, counted from the rows the work writes inside
    /// the account's own filter (<c>.claude/rules/backend.md</c>, "Limits"). The edge's rate limit bounds a
    /// client; this bounds an account however many clients it uses.
    /// </summary>
    public const int MaxExportsPerWindow = 10;

    public static readonly TimeSpan ExportWindow = TimeSpan.FromHours(24);

    /// <summary>The file name the browser saves the archive as, with the export's own id.</summary>
    public static string ArchiveFileName(Guid exportId) => $"pantrycooks-export-{exportId:N}.zip";
}
