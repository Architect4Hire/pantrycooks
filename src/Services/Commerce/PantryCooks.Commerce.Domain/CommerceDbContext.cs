using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Commerce.Domain.Managers.Affiliates;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

namespace PantryCooks.Commerce.Domain;

/// <summary>
/// The Commerce service's context, in the <c>commerce</c> schema (GR-09, RP.4.6): the affiliate links, the projection
/// of Catalog's equipment and ingredients they are for, and the outbox, inbox, idempotency, admin-audit and funnel
/// tables every service has.
/// </summary>
/// <remarks>
/// A link is the site's, not anyone's: it names no account, so it has no owner key and no query filter. What Commerce
/// holds about a person is who took each recorded action. Every table is listed in
/// <see cref="Managers.DataRights.CommerceAccountData.Tables"/> with what an account's deletion does to it (RP.0.8).
/// </remarks>
public sealed class CommerceDbContext(DbContextOptions<CommerceDbContext> options) : ServiceDbContext(options)
{
    public const string SchemaName = "commerce";

    public override string Schema => SchemaName;

    /// <summary>The links the editors keep (GR-09).</summary>
    internal DbSet<AffiliateLink> AffiliateLinks => Set<AffiliateLink>();

    /// <summary>Catalog's equipment and ingredients, as its events and its internal read describe them.</summary>
    internal DbSet<CatalogSubject> CatalogSubjects => Set<CatalogSubject>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new AffiliateLinkConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogSubjectConfiguration());
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class CommerceDesignTimeFactory : ServiceDesignTimeDbContextFactory<CommerceDbContext>;
