namespace PantryCooks.Editorial.Domain.Managers.Workflow;

/// <summary>
/// What every piece of editorial content's own head may be: its title, the paragraph under it, and the whitespace
/// neither of them keeps (AD-01, RP.4.1).
/// </summary>
/// <remarks>
/// <para>
/// A Manager rather than a Business, because these are the shape rules a piece's head is held to rather than a
/// decision about a piece (<c>.claude/rules/backend.md</c>, "Service and module ownership"). Both the desk's generic
/// save and a contributor's own route (ED-09, RP.4.3) ask them, so there is <b>one answer</b> to "what may a piece's
/// title be" rather than one per route — RP.3.5's reasoning for <c>RecipeContentBusiness</c> (PC-304), applied to
/// rules that need no data to answer. The <em>words</em> of each refusal stay with the route, because a contributor
/// types a name into a field called "name" and reads about a name, not about a title.
/// </para>
/// <para>
/// On a contributor the same fields read differently and are the same fields: the title is the name a reader sees,
/// the slug is the address a byline links to, and the paragraph under it is their bio.
/// </para>
/// </remarks>
internal static class EditorialFields
{
    /// <summary><paramref name="title"/> as the desk holds it, or null when it is not a title at all.</summary>
    public static string? ReadTitle(string? title) =>
        Trimmed(title) is { } read && read.Length <= EditorialLengths.Title ? read : null;

    /// <summary><paramref name="value"/> trimmed, or null when it says nothing.</summary>
    public static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Whether a trimmed paragraph is longer than the column that holds it.</summary>
    public static bool TooLong(string? summary) => summary is { Length: > EditorialLengths.Summary };
}
