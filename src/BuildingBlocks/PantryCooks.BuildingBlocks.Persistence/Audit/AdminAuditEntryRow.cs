using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Audit;

namespace PantryCooks.BuildingBlocks.Persistence.Audit;

/// <summary>
/// One admin or moderator action, in the recording service's own schema (RP.3.1, AD-09): what was done, to what, by
/// whom, in which role, why, and when.
/// </summary>
/// <remarks>
/// <para>
/// Platform-owned, like the outbox, the inbox and the funnel: the table is mapped into every service's schema by
/// <see cref="ServiceDbContext"/>, and only <c>AdminAuditRecorder</c> writes a row, so a service cannot record an
/// action the catalogue does not declare.
/// </para>
/// <para>
/// <b>Append-only, at the database.</b> <see cref="AdminAuditAppendOnly"/> puts a trigger on the table that refuses
/// every delete and every update but one: clearing <see cref="ActorAccountId"/>, which is what an account's deletion
/// needs. The row has no foreign key to what it is about, because an audit outlives the record it describes.
/// </para>
/// </remarks>
internal sealed class AdminAuditEntryRow
{
    /// <summary>A version-7 GUID made from <see cref="At"/>, so rows sort by time.</summary>
    public Guid Id { get; set; }

    /// <summary>The catalogue's action name, e.g. <c>recipes.recipe.published</c>.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>The service that recorded it.</summary>
    public string Service { get; set; } = string.Empty;

    /// <summary>The kind of thing acted on: <c>recipe</c>, <c>ingredient</c>, <c>tag</c>.</summary>
    public string Subject { get; set; } = string.Empty;

    /// <summary>The record's id, where it had one.</summary>
    public Guid? SubjectId { get; set; }

    /// <summary>What a person calls it — a slug, an ingredient key, a tag key — so the row still says what it was about.</summary>
    public string? SubjectKey { get; set; }

    /// <summary>
    /// The account that acted, or null once that account is deleted: the action stays, as an audit does, and loses
    /// whom it names (<c>AccountErasure.Anonymize</c>, PC-137).
    /// </summary>
    public Guid? ActorAccountId { get; set; }

    /// <summary>The platform role it was taken in, as the action declares it.</summary>
    public string ActorRole { get; set; } = string.Empty;

    /// <summary>Why, in the actor's words, where the action requires a reason.</summary>
    public string? Reason { get; set; }

    /// <summary>The state before the action, where it changed one.</summary>
    public string? FromState { get; set; }

    /// <summary>The state after it.</summary>
    public string? ToState { get; set; }

    /// <summary>The request it was part of, so one admin's sequence of actions can be read together and traced.</summary>
    public string CorrelationId { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }
}

internal sealed class AdminAuditEntryRowConfiguration : IEntityTypeConfiguration<AdminAuditEntryRow>
{
    public void Configure(EntityTypeBuilder<AdminAuditEntryRow> builder)
    {
        // The append-only trigger is declared to the model as well as created by the migration, so EF never writes
        // an INSERT with an OUTPUT clause against a table that has one.
        builder.ToTable("AdminAuditEntries", table => table.HasTrigger(AdminAuditAppendOnly.TriggerName));
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();

        builder.Property(row => row.Action).IsRequired().HasMaxLength(AdminAuditPolicy.ActionMaxLength);
        builder.Property(row => row.Service).IsRequired().HasMaxLength(AdminAuditPolicy.ServiceMaxLength);
        builder.Property(row => row.Subject).IsRequired().HasMaxLength(AdminAuditPolicy.SubjectTypeMaxLength);
        builder.Property(row => row.SubjectKey).HasMaxLength(AdminAuditPolicy.SubjectKeyMaxLength);
        builder.Property(row => row.ActorRole).IsRequired().HasMaxLength(AdminAuditPolicy.ActorRoleMaxLength);
        builder.Property(row => row.Reason).HasMaxLength(AdminAuditPolicy.ReasonMaxLength);
        builder.Property(row => row.FromState).HasMaxLength(AdminAuditPolicy.StateMaxLength);
        builder.Property(row => row.ToState).HasMaxLength(AdminAuditPolicy.StateMaxLength);
        builder.Property(row => row.CorrelationId).IsRequired().HasMaxLength(Outbox.OutboxPolicy.CorrelationIdMaxLength);
        builder.Property(row => row.At).IsRequired();

        // The reads the view is for: the log newest first, one action's history, one record's history, and one
        // account's actions — which is also what the erasure finds its rows by.
        builder.HasIndex(row => row.At).HasDatabaseName("IX_AdminAuditEntries_At");
        builder.HasIndex(row => new { row.Action, row.At }).HasDatabaseName("IX_AdminAuditEntries_Action_At");
        builder.HasIndex(row => new { row.SubjectId, row.At })
            .HasFilter("[SubjectId] IS NOT NULL")
            .HasDatabaseName("IX_AdminAuditEntries_Subject_At");
        builder.HasIndex(row => row.ActorAccountId)
            .HasFilter("[ActorAccountId] IS NOT NULL")
            .HasDatabaseName("IX_AdminAuditEntries_Actor");
    }
}
