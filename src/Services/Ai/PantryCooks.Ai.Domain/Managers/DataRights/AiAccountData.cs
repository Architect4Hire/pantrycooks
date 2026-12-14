using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Ai.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>ai</c> schema, with what an account's deletion does to it (RP.0.8).
/// </summary>
/// <remarks>
/// <para>
/// Unlike every service before it, <b>everything the AI service holds is one account's own</b>: its allowance, the
/// periods it was spent over, the holds taken against them, the work that was asked for, and the provenance of each
/// provider call. All of it is deleted with the account — <see cref="AccountErasure.Delete"/>, the only action for an
/// <see cref="IAccountOwned"/> table — which is why the AI service joins the deletion workflow in the change that
/// creates it (PC-53).
/// </para>
/// <para>
/// Nothing here is an answer, a prompt or a model's words: those are not stored
/// (<c>.claude/rules/ai.md</c>), so a deletion has none to find and an export has none to carry. What it carries is
/// what a cook would reasonably expect to be able to ask for — how much of their allowance went where, and on what.
/// </para>
/// <para>
/// Its funnel rows (RP.0.11) name nobody, because the AI service has not declared that it erases them
/// (<c>ErasesAnalyticsAccounts</c>, PC-82) and so records anonymous counts only.
/// <c>AccountDataCoverageTests</c> fails on a table left off, and on a column neither exported nor withheld with a
/// reason.
/// </para>
/// </remarks>
public static class AiAccountData
{
    private const string ExportPending =
        "The export's open question (PC-53): how a second service's part reaches Identity's archive is decided by the "
        + "prompt that joins the export. Deletion does not wait for it.";

    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("AiAllowances", AccountErasure.Delete,
            "One account's own allowance settings where they differ from the deployment's (RP.3.3): the allowance per "
            + "period, its unit, how long a period runs, which day it starts on, the zone its boundaries fall in, and "
            + "whether AI is switched off for the account.")
        {
            NotExportedBecause = ExportPending,
        },
        new("AiAllowancePeriods", AccountErasure.Delete,
            "One account's allowance for one period: what it was given, what is held against it, what has been spent, "
            + "and when the period opens and closes.")
        {
            NotExportedBecause = ExportPending,
        },
        new("AiHolds", AccountErasure.Delete,
            "The reservation each run was admitted under: what it reserved, against which period, when it was taken, "
            + "when its lease lapses, how it was resolved and what it finally cost.")
        {
            NotExportedBecause = ExportPending,
        },
        new("AiTasks", AccountErasure.Delete,
            "One piece of AI work the account's allowance paid for: its kind, the service that asked, what it was "
            + "about, when it ran, how it ended, and which model and prompt version answered. Never the prompt and "
            + "never the answer, neither of which this schema holds.")
        {
            NotExportedBecause = ExportPending,
        },
        new("AiCallRecords", AccountErasure.Delete,
            "One provider attempt made for the account: the provider, the model, the exact prompt body by its "
            + "checksum, when it ran and for how long, the tokens reported, what it was charged, and a sanitized "
            + "reason where it failed. No prompt text and no answer text.")
        {
            NotExportedBecause = ExportPending,
        },
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}
