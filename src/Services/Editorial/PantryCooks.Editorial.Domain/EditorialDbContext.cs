using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Editorial.Domain.Managers.TestKitchen;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain;

/// <summary>
/// The Editorial service's context, in the <c>editorial</c> schema (AD-01, RP.4.1): the CMS workflow — one row per
/// piece of editorial content, whatever kind it is, with its state, its schedule and the editor's last words about
/// it — the test kitchen's verdict on a recipe (ED-01, RP.4.2), and the outbox, inbox, idempotency, admin-audit and
/// funnel tables every service has. Articles' blocks (RP.4.4), curated menus, hub copy and newsletter issues arrive
/// with their own prompts.
/// </summary>
/// <remarks>
/// What Editorial holds about a person is who wrote each piece and who took each recorded action on it. Neither
/// makes <see cref="EditorialItem"/> an <c>IAccountOwned</c> entity: an editor reviews every writer's work, which a
/// query filter on the caller's own account would hide (the reason published content is not either, PC-88). The
/// route's role policy decides who may open the desk, and the Business decides what each of them may do to a given
/// piece. Every table is listed in <see cref="Managers.DataRights.EditorialAccountData.Tables"/> with what the
/// deletion does to it (RP.0.8).
/// </remarks>
public sealed class EditorialDbContext(DbContextOptions<EditorialDbContext> options) : ServiceDbContext(options)
{
    public const string SchemaName = "editorial";

    public override string Schema => SchemaName;

    /// <summary>One piece of editorial content in the workflow (AD-01).</summary>
    internal DbSet<EditorialItem> EditorialItems => Set<EditorialItem>();

    /// <summary>
    /// The test kitchen's verdict on one recipe (ED-01, RP.4.2). Not an item of the workflow: a verdict is a fact
    /// about somebody else's page rather than content the desk publishes, so it has a role instead of a state
    /// machine.
    /// </summary>
    internal DbSet<RecipeTest> RecipeTests => Set<RecipeTest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new EditorialItemConfiguration());
        modelBuilder.ApplyConfiguration(new RecipeTestConfiguration());
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class EditorialDesignTimeFactory : ServiceDesignTimeDbContextFactory<EditorialDbContext>;
