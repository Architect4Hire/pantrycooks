using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Data;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Business;

/// <summary>
/// What a contributor's page may be, and what a reader is told about one (ED-09, RP.4.3).
/// </summary>
/// <remarks>
/// <para>
/// A contributor's page is a piece of editorial content of kind <c>contributor</c>, so everything about <em>what may
/// happen to it next</em> is the workflow's and nothing here repeats it: a writer drafts a profile, an editor passes
/// it, a publisher publishes it, and the moves are taken on the desk's own transitions route. What is this
/// Business's is what only a contributor has — where they come from, their own site, and whose byline it is — and
/// the one rule the prompt asks for: <b>a byline links to a profile only when it is public</b>, which here means
/// there is no public page at all until the desk has published one.
/// </para>
/// <para>
/// The shape rules a name and the sentence under it are held to are <see cref="EditorialFields"/>'s, which the
/// desk's generic save asks as well: one answer to "what may a title be", not one per route.
/// </para>
/// </remarks>
internal interface IContributorBusiness
{
    /// <summary>One page of the desk's contributors, newest change first.</summary>
    Task<OperationResult<ContributorDeskServiceModel>> ListAsync(
        EditorialActor actor, string? state, string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>One contributor as the desk reads them, whatever state their page is in.</summary>
    Task<OperationResult<ContributorServiceModel>> GetAsync(
        EditorialActor actor, Guid itemId, CancellationToken cancellationToken);

    /// <summary>Creates a contributor's page as a draft, written by the caller.</summary>
    Task<OperationResult<ContributorServiceModel>> CreateAsync(
        EditorialActor actor, CreateContributorViewModel input, CancellationToken cancellationToken);

    /// <summary>Saves a contributor's page from the version the caller read.</summary>
    Task<OperationResult<ContributorServiceModel>> SaveAsync(
        EditorialActor actor, Guid itemId, SaveContributorViewModel input, CancellationToken cancellationToken);

    /// <summary>
    /// A contributor's public page, which exists only while the desk has published it. A draft, one in review, one
    /// approved and one archived all answer the same 404 as an address nobody has taken.
    /// </summary>
    Task<OperationResult<ContributorPageServiceModel>> PublicAsync(
        string? slug, CancellationToken cancellationToken);
}

internal sealed class ContributorBusiness(IContributorDataLayer contributors) : IContributorBusiness
{
    public async Task<OperationResult<ContributorDeskServiceModel>> ListAsync(
        EditorialActor actor, string? state, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (state is not null && !EditorialStates.IsKnown(state))
        {
            return OperationError.ForField(
                EditorialErrorCodes.DeskInvalid,
                "The desk does not hold that state.",
                "state",
                $"Ask for one of: {string.Join(", ", EditorialStates.All)}.");
        }

        if (limit is { } size && (size < 1 || size > EditorialPaging.MaxPageSize))
        {
            return OperationError.ForField(
                EditorialErrorCodes.DeskInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {EditorialPaging.MaxPageSize}.");
        }

        (DateTimeOffset At, Guid Id)? after = null;

        if (!string.IsNullOrWhiteSpace(cursor))
        {
            after = EditorialCursor.Read(cursor);

            if (after is null)
            {
                return OperationError.ForField(
                    EditorialErrorCodes.CursorInvalid,
                    "That is not a cursor this page wrote.",
                    "cursor",
                    "Leave it out to read from the start.");
            }
        }

        var take = limit ?? EditorialPaging.DefaultPageSize;
        var (page, more) = await contributors
            .PageAsync(state, after, take, cancellationToken)
            .ConfigureAwait(false);

        return new ContributorDeskServiceModel(
            [.. page.Select(row => Describe(row, actor))],
            more ? EditorialCursor.Write(page[^1].Item.UpdatedAt, page[^1].Item.Id) : null);
    }

    public async Task<OperationResult<ContributorServiceModel>> GetAsync(
        EditorialActor actor, Guid itemId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        return await contributors.ReadAsync(itemId, cancellationToken).ConfigureAwait(false) is { } row
            ? Describe(row, actor)
            : NotFound();
    }

    public async Task<OperationResult<ContributorServiceModel>> CreateAsync(
        EditorialActor actor, CreateContributorViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);

        // Making a page is a writer's or an editor's, as every other piece's is.
        if (!actor.HoldsAny(EditorialTransitions.WritingRoles))
        {
            return EditorialAvailability.NotTheirs("Making a contributor's page is a writer's or an editor's.");
        }

        if (EditorialFields.ReadTitle(input.Name) is not { } name)
        {
            return BadName();
        }

        if (!EditorialSlugs.IsWellFormed(input.Slug))
        {
            return BadSlug();
        }

        var bio = EditorialFields.Trimmed(input.Bio);

        if (EditorialFields.TooLong(bio))
        {
            return BadBio();
        }

        if (!ContributorOrigins.IsKnown(input.Origin))
        {
            return BadOrigin();
        }

        if (ReadUrl(input.ExternalUrl) is not { } url)
        {
            return BadUrl();
        }

        var written = await contributors.CreateAsync(
            name,
            input.Slug!,
            bio,
            input.Origin!,
            url.Value,
            // Whose byline it is comes from the session and nowhere else: a request never carries an account id
            // (.claude/rules/tenancy.md, "Resolution"), so the desk cannot point a profile at somebody else's
            // account. A page for a PantryPress creator or a guest is simply nobody's.
            input.Mine == true ? actor.AccountId : null,
            actor.AccountId,
            new AdminAuditEntryDraft(
                AdminAuditActions.EditorialCreated,
                AdminAuditSubject.Keyed(input.Slug!),
                To: EditorialStates.Draft),
            cancellationToken).ConfigureAwait(false);

        return written.Outcome is EditorialWriteOutcome.Written
            ? Describe(written.Contributor!, actor)
            : Refused(written.Outcome);
    }

    public async Task<OperationResult<ContributorServiceModel>> SaveAsync(
        EditorialActor actor, Guid itemId, SaveContributorViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);

        if (await contributors.ReadAsync(itemId, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return NotFound();
        }

        if (EditorialAvailability.MayWrite(row.Item, actor) is { } refusal)
        {
            return refusal;
        }

        if (!string.Equals(row.Item.State, EditorialStates.Draft, StringComparison.Ordinal))
        {
            return OperationError.Of(
                EditorialErrorCodes.StateConflict,
                "This page is no longer a draft, so its fields cannot be changed. An editor sends it back to change it.");
        }

        if (EditorialFields.ReadTitle(input.Name) is not { } name)
        {
            return BadName();
        }

        if (input.Slug is not null && !EditorialSlugs.IsWellFormed(input.Slug))
        {
            return BadSlug();
        }

        var bio = EditorialFields.Trimmed(input.Bio);

        if (EditorialFields.TooLong(bio))
        {
            return BadBio();
        }

        if (!ContributorOrigins.IsKnown(input.Origin))
        {
            return BadOrigin();
        }

        if (ReadUrl(input.ExternalUrl) is not { } url)
        {
            return BadUrl();
        }

        // Null leaves whose byline it is alone, which is what a save about the words sends; true claims it for the
        // session's account and false lets it go.
        var account = input.Mine switch
        {
            true => actor.AccountId,
            false => null,
            null => row.Body.AccountId,
        };

        // And whose byline a page is, is **that account's own to set and to let go**. A save that would take somebody
        // else's claim off the page, or put this caller's name on one another account holds, is refused rather than
        // quietly applied: an editor fixing a colleague's title must not un-claim their byline as a side effect, and
        // nothing about the page tells them it happened. Found by @test-gap-analyzer, which read the page's own form
        // sending `mine: false` for a colleague's page.
        if (row.Body.AccountId is { } held && held != actor.AccountId && account != held)
        {
            return OperationError.ForField(
                ContributorErrorCodes.Invalid,
                "That page is somebody else's own byline.",
                "mine",
                "Only the account a page is linked to can claim it or let it go. Leave it as it is.");
        }

        var written = await contributors.SaveAsync(
            itemId,
            input.Version,
            name,
            input.Slug,
            bio,
            input.Origin!,
            url.Value,
            account,
            new AdminAuditEntryDraft(
                AdminAuditActions.EditorialSaved,
                AdminAuditSubject.Of(row.Item.Id, input.Slug ?? row.Item.Slug),
                From: row.Item.State,
                To: row.Item.State),
            cancellationToken).ConfigureAwait(false);

        return written.Outcome is EditorialWriteOutcome.Written
            ? Describe(written.Contributor!, actor)
            : Refused(written.Outcome);
    }

    public async Task<OperationResult<ContributorPageServiceModel>> PublicAsync(
        string? slug, CancellationToken cancellationToken)
    {
        // A malformed address is the same 404 as one nobody has taken: a public route tells a visitor nothing about
        // what the desk is working on (`.claude/rules/tenancy.md`, "Resolution").
        if (!EditorialSlugs.IsWellFormed(slug))
        {
            return NotFoundPage();
        }

        return await contributors.ReadPublishedAsync(slug!, cancellationToken).ConfigureAwait(false) is { } row
            ? new ContributorPageServiceModel(
                row.Item.Slug,
                row.Item.Title,
                row.Item.Summary,
                row.Body.Origin,
                row.Body.ExternalUrl,
                row.Item.PublishedAt)
            : NotFoundPage();
    }

    /// <summary>
    /// One contributor as the desk reads them: the piece their page is, with what this caller may do to it next, and
    /// the body hanging off it. A contributor's page carries no byline of its own — it is what a byline points at.
    /// </summary>
    private static ContributorServiceModel Describe(ContributorRow row, EditorialActor actor) => new(
        EditorialAvailability.Describe(row.Item, actor, []),
        row.Body.Origin,
        row.Body.ExternalUrl,
        Mine: row.Body.AccountId == actor.AccountId,
        Claimed: row.Body.AccountId is not null);

    /// <summary>
    /// The site as the column holds it, or nothing when it is not an address the desk links. The outer null is "the
    /// caller sent something that is not a URL"; the inner one is "they sent nothing", which is allowed.
    /// </summary>
    private static Wrapped<string?>? ReadUrl(string? url) =>
        !ContributorUrls.WasGiven(url) ? new Wrapped<string?>(null)
        : ContributorUrls.Read(url) is { } read ? new Wrapped<string?>(read)
        : null;

    private static OperationError NotFound() => OperationError.Of(
        ContributorErrorCodes.NotFound, "There is no such contributor.");

    private static OperationError NotFoundPage() => OperationError.Of(
        ContributorErrorCodes.NotFound, "There is no contributor at that address.");

    private static OperationError BadName() => OperationError.ForField(
        ContributorErrorCodes.Invalid,
        "A contributor needs a name.",
        "name",
        $"Up to {EditorialLengths.Title} characters. It is the name a reader sees.");

    private static OperationError BadSlug() => OperationError.ForField(
        ContributorErrorCodes.Invalid,
        "That is not an address.",
        "slug",
        $"Lower-case letters, digits and single hyphens, up to {EditorialLengths.Slug} characters.");

    private static OperationError BadBio() => OperationError.ForField(
        ContributorErrorCodes.Invalid,
        "That is longer than the desk holds.",
        "bio",
        $"Keep it to {EditorialLengths.Summary} characters.");

    private static OperationError BadOrigin() => OperationError.ForField(
        ContributorErrorCodes.Invalid,
        "The desk does not credit a contributor that way.",
        "origin",
        $"Choose one of: {string.Join(", ", ContributorOrigins.All)}.");

    private static OperationError BadUrl() => OperationError.ForField(
        ContributorErrorCodes.Invalid,
        "That is not an address a page can link to.",
        "externalUrl",
        $"An http or https address, up to {ContributorLengths.ExternalUrl} characters.");

    private static OperationError Refused(EditorialWriteOutcome outcome) => outcome switch
    {
        EditorialWriteOutcome.NotFound => NotFound(),

        EditorialWriteOutcome.Stale => OperationError.ForField(
            EditorialErrorCodes.Stale,
            "Somebody else changed this page while you were reading it. Nothing was written.",
            "version",
            "Read it again and save from where it is now."),

        EditorialWriteOutcome.SlugTaken => OperationError.ForField(
            EditorialErrorCodes.SlugTaken,
            "Another contributor's page is already read at that address.",
            "slug",
            "Choose another."),

        _ => OperationError.Of(
            EditorialErrorCodes.StateConflict,
            "This page is no longer a draft. Read it again."),
    };

    /// <summary>A value that is allowed to be null, so "nothing" and "not a value at all" are different answers.</summary>
    private readonly record struct Wrapped<T>(T Value);
}
