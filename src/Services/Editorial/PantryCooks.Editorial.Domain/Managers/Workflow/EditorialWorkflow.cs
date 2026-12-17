using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Editorial.Contracts;

namespace PantryCooks.Editorial.Domain.Managers.Workflow;

/// <summary>
/// The editorial desk's roles (AD-01, RP.4.1, <c>.claude/rules/auth.md</c>, "Identity"). Platform roles, assigned
/// explicitly by Identity and carried on the gateway's user token, so Editorial reads them and assigns nothing.
/// </summary>
/// <remarks>
/// <para>
/// Four roles, and <b>none implies another</b>: a writer cannot approve their own piece, an editor cannot publish
/// one, and a publisher cannot write one. That is the whole point of having four — the separation is the workflow.
/// A person who does two jobs holds two roles, which is a decision somebody made and audited rather than one the
/// code made for them.
/// </para>
/// <para>
/// <b>The test kitchen has no transition of its own yet.</b> It is named here because the desk is its desk too, and
/// because a reader of this file should see the four the requirement asks for; what it <em>does</em> — marking a
/// recipe tested, with the tester's notes and the date — is RP.4.2's, which also retires the interim route Recipes
/// carries for it today (PC-138, <c>.claude/rules/recipes.md</c>). Until then a test-kitchen cook can open the desk
/// and read it, and that is all.
/// </para>
/// </remarks>
public static class EditorialRoles
{
    public const string Writer = PlatformRoleNames.Writer;

    public const string Editor = PlatformRoleNames.Editor;

    public const string TestKitchen = PlatformRoleNames.TestKitchen;

    public const string Publisher = PlatformRoleNames.Publisher;

    /// <summary>
    /// Who may open the desk at all, as one <c>[Authorize(Roles = …)]</c> value: any of the four. What each of them
    /// may <em>do</em> is <see cref="EditorialTransitions"/>'s and the Business's, because it depends on the piece —
    /// its state, and whose it is (<c>.claude/rules/tenancy.md</c>, "Authorization").
    /// </summary>
    public const string DeskPolicy = Writer + "," + Editor + "," + TestKitchen + "," + Publisher;

    public static IReadOnlyList<string> All { get; } = [Writer, Editor, TestKitchen, Publisher];
}

/// <summary>
/// One move through the workflow: what it is called on the wire, the state it goes from and to, who may take it,
/// whether it is refused without words, and the action the admin audit log records it as.
/// </summary>
/// <param name="Verb">What the route's caller asks for, e.g. <c>approve</c>.</param>
/// <param name="From">The state the piece must be in.</param>
/// <param name="To">The state it is in afterwards.</param>
/// <param name="Roles">The platform roles that may take it.</param>
/// <param name="RequiresNote">Whether it is refused without the actor's own words.</param>
/// <param name="RequiresInstant">Whether it is refused without a time to go live at.</param>
/// <param name="RequiresAnotherPerson">
/// Whether it is refused to the piece's own writer, whatever roles they hold. True of the editor's two answers: "a
/// writer cannot approve their own piece" is the separation the four roles exist for, and it would mean nothing if
/// one account holding both roles could pass its own work (<c>.claude/rules/auth.md</c>).
/// </param>
/// <param name="AuditAction">The <c>AdminAuditActions</c> constant it is recorded as.</param>
public sealed record EditorialTransition(
    string Verb,
    string From,
    string To,
    IReadOnlyList<string> Roles,
    bool RequiresNote,
    bool RequiresInstant,
    bool RequiresAnotherPerson,
    string AuditAction);

/// <summary>
/// The editorial workflow, as one table (AD-01, RP.4.1): <c>Draft → InReview → Approved → Scheduled → Published →
/// Archived</c>, and who moves a piece along each edge.
/// </summary>
/// <remarks>
/// <para>
/// <b>One table, read by everything.</b> The route's answer, the Business's refusal, the audit row's action and the
/// desk page's buttons all come from here, so there is one answer to "what can happen to this piece next" rather
/// than one per layer. A transition the table does not hold cannot be taken, which is what makes the state machine
/// structural rather than a rule to remember.
/// </para>
/// <para>
/// <b>Publishing at a scheduled time is not in it.</b> No one asks for that move: the Worker takes it when the
/// instant arrives (<see cref="ScheduledPublish"/>), recorded as the service rather than as a person, because there
/// was nobody asking. It is the same destination as <see cref="Publish"/> and deliberately not the same row — a verb
/// in this table is something a caller may POST, and a caller who could POST this one would be publishing a piece
/// that was not approved to go out yet.
/// </para>
/// <para>
/// <b>Nothing leaves <c>archived</c>.</b> The archive is where a piece stops (<c>EditorialStates.Archived</c>).
/// </para>
/// </remarks>
public static class EditorialTransitions
{
    public const string Submit = "submit";

    public const string Approve = "approve";

    public const string RequestChanges = "request-changes";

    public const string Schedule = "schedule";

    public const string Unschedule = "unschedule";

    public const string Publish = "publish";

    public const string Archive = "archive";

    private static readonly string[] WriterOrEditor = [EditorialRoles.Writer, EditorialRoles.Editor];
    private static readonly string[] EditorOnly = [EditorialRoles.Editor];
    private static readonly string[] PublisherOnly = [EditorialRoles.Publisher];

    /// <summary>Who may create a draft, and save one: its writer, or an editor working on it directly.</summary>
    public static IReadOnlyList<string> WritingRoles => WriterOrEditor;

    public static IReadOnlyList<EditorialTransition> All { get; } =
    [
        // A writer sends their own piece to an editor; an editor may send one on themselves.
        new(Submit, EditorialStates.Draft, EditorialStates.InReview, WriterOrEditor,
            RequiresNote: false, RequiresInstant: false, RequiresAnotherPerson: false,
            AdminAuditActions.EditorialSubmitted),

        // An editor's two answers. A refusal says why, in the editor's own words, because its writer reads them and
        // "changes requested" with no changes named is a piece nobody knows how to fix — the same rule moderation
        // follows (PC-258). An approval needs no justifying.
        new(Approve, EditorialStates.InReview, EditorialStates.Approved, EditorOnly,
            RequiresNote: false, RequiresInstant: false, RequiresAnotherPerson: true,
            AdminAuditActions.EditorialApproved),
        new(RequestChanges, EditorialStates.InReview, EditorialStates.Draft, EditorOnly,
            RequiresNote: true, RequiresInstant: false, RequiresAnotherPerson: true,
            AdminAuditActions.EditorialChangesRequested),

        // A publisher's. Scheduling and unscheduling are two names for one switch, so that a piece taken off the
        // schedule goes back to approved rather than to a state of its own.
        new(Schedule, EditorialStates.Approved, EditorialStates.Scheduled, PublisherOnly,
            RequiresNote: false, RequiresInstant: true, RequiresAnotherPerson: false,
            AdminAuditActions.EditorialScheduled),
        new(Unschedule, EditorialStates.Scheduled, EditorialStates.Approved, PublisherOnly,
            RequiresNote: false, RequiresInstant: false, RequiresAnotherPerson: false,
            AdminAuditActions.EditorialUnscheduled),
        new(Publish, EditorialStates.Approved, EditorialStates.Published, PublisherOnly,
            RequiresNote: false, RequiresInstant: false, RequiresAnotherPerson: false,
            AdminAuditActions.EditorialPublished),
        new(Archive, EditorialStates.Published, EditorialStates.Archived, PublisherOnly,
            RequiresNote: false, RequiresInstant: false, RequiresAnotherPerson: false,
            AdminAuditActions.EditorialArchived),
    ];

    /// <summary>
    /// The move the Worker takes when a scheduled instant arrives: the same destination as <see cref="Publish"/>,
    /// recorded as the same action, and <b>not</b> a verb a caller may ask for.
    /// </summary>
    public static EditorialTransition ScheduledPublish { get; } = new(
        Verb: Publish,
        From: EditorialStates.Scheduled,
        To: EditorialStates.Published,
        Roles: PublisherOnly,
        RequiresNote: false,
        RequiresInstant: false,
        RequiresAnotherPerson: false,
        AuditAction: AdminAuditActions.EditorialPublished);

    /// <summary>The transition that verb names, or null when the desk has no such move.</summary>
    public static EditorialTransition? Of(string? verb) =>
        verb is null ? null : All.FirstOrDefault(move => string.Equals(move.Verb, verb, StringComparison.Ordinal));

    /// <summary>Every verb, for the refusal that lists what a caller could have asked for.</summary>
    public static IReadOnlyList<string> Verbs { get; } = [.. All.Select(move => move.Verb)];

    /// <summary>
    /// Every move that starts from <paramref name="state"/>, whoever may take it.
    /// </summary>
    /// <remarks>
    /// Who may take one depends on the piece as well as on the caller's roles — a writer moves their own piece and
    /// nobody else's — so the Business filters this down to what a given caller may actually do, and the answer's
    /// <c>available</c> is that. Offering a move the next request would refuse is the same defect as hiding one the
    /// caller may take.
    /// </remarks>
    public static IReadOnlyList<EditorialTransition> From(string state) =>
        [.. All.Where(move => string.Equals(move.From, state, StringComparison.Ordinal))];
}
