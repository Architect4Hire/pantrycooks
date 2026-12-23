namespace PantryCooks.Household.Domain.Managers.Realtime;

/// <summary>
/// What a live notice is about (SL-06, NF-05, RP.5.7). One kind per thing a page reads: the list it has open, the
/// household's set of lists, the household's stores, and the week of the plan it has open (MP-01, RP.5.8).
/// </summary>
public static class HouseholdChangeKinds
{
    /// <summary>Something on or about one list: a line added, ticked, put back or taken off, a rename, a store chosen.</summary>
    public const string List = "list";

    /// <summary>The household's lists themselves: one made or deleted (RP.5.5).</summary>
    public const string Lists = "lists";

    /// <summary>The household's stores and their aisle orders (RP.5.4).</summary>
    public const string Stores = "stores";

    /// <summary>
    /// The household's meal plan (MP-01, RP.5.8): a recipe planned, moved or taken out. It does not say which week, as
    /// it does not say which line: a page re-reads the week it has open, and a page open on another week has nothing to
    /// correct.
    /// </summary>
    public const string Plan = "plan";
}

/// <summary>
/// A notice that something a household shares has changed, sent to every member's open page (SL-06, RP.5.7).
/// </summary>
/// <remarks>
/// <para>
/// <b>It carries no content.</b> It says which list changed and who changed it, and the page then re-reads through the
/// ordinary authorised read, so a household's membership is checked in exactly one place — the read — rather than once
/// at a socket's handshake and never again. The worst an open socket can tell somebody who has since left the household
/// is that <i>something</i> happened; the re-read that follows answers them 404.
/// </para>
/// <para>
/// <paramref name="By"/> is the name the person chose in this household (PC-410), never an account id, and null where
/// they have left or their account is gone.
/// </para>
/// </remarks>
/// <param name="Change">One of <see cref="HouseholdChangeKinds"/>.</param>
/// <param name="ListId">The list it is about, or null when it is about no one list.</param>
/// <param name="By">Who made the change, as the household knows them.</param>
public sealed record HouseholdLiveNotice(string Change, Guid? ListId, string? By);
