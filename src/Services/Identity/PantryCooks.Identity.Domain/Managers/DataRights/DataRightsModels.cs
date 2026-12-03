namespace PantryCooks.Identity.Domain.Managers.DataRights;

// ViewModels: HTTP input.

/// <summary>The account's current password, which an account deletion is confirmed with.</summary>
public sealed record DeleteAccountViewModel(string? CurrentPassword);

// ServiceModels: application output.

/// <summary>
/// A data export, as an operation (<c>.claude/rules/api-contract.md</c>, "Resource conventions"). Today it is
/// <c>ready</c> as soon as it is asked for, because Identity is the only service holding account data; when another
/// service joins the export it may be <c>pending</c> first. After <see cref="ExpiresAt"/> it is <c>expired</c>.
/// </summary>
public sealed record DataExportServiceModel(Guid Id, string Status, DateTimeOffset RequestedAt, DateTimeOffset ExpiresAt);

public static class DataExportStatuses
{
    public const string Pending = "pending";
    public const string Ready = "ready";
    public const string Expired = "expired";
}

/// <summary>An archive to download: its file name and bytes.</summary>
public sealed record DataExportArchiveServiceModel(string FileName, byte[] Content)
{
    public const string ContentType = "application/zip";
}

public static class DataRightsPolicy
{
    /// <summary>How long an export may be downloaded after it was asked for.</summary>
    public static readonly TimeSpan ExportLifetime = TimeSpan.FromDays(7);

    /// <summary>
    /// An export asked for again within this time is the same export: a double click or a retry makes no second one,
    /// and a person cannot fill the table by asking over and over.
    /// </summary>
    public static readonly TimeSpan ExportReuseWindow = TimeSpan.FromHours(1);

    /// <summary>The most exports a list shows: the newest.</summary>
    public const int ExportsListed = 10;

    /// <summary>The version of the archive's layout, in its <c>manifest.json</c>.</summary>
    public const int ArchiveFormatVersion = 1;
}

public static class DataRightsErrorCodes
{
    /// <summary>No such export for this account: one that never existed and another account's are told apart from nothing.</summary>
    public const string ExportNotFound = "account.data_export.not_found";

    /// <summary>The export is past its expiry; ask for a new one.</summary>
    public const string ExportExpired = "account.data_export.gone";

    /// <summary>No password, or not the right one. Nothing was deleted.</summary>
    public const string DeletionInvalid = "account.deletion.invalid";
}
