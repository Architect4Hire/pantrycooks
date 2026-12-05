using Microsoft.EntityFrameworkCore;
using PantryCooks.Recipes.Domain;

namespace PantryCooks.Recipes.Tests.Architecture;

/// <summary>
/// The migrations and the model say the same thing, read as SQL Server would run them and without a database.
/// </summary>
/// <remarks>
/// The rest of this suite runs on in-memory SQLite through <c>EnsureCreatedAsync</c>, which builds the schema from
/// the model and never looks at a migration — so a model change nobody generated a migration for passes every
/// other test here and fails on a real deployment. Identity has the same check for its own context
/// (<c>ExternalAccountIdMigrationTests</c>); RP.1.3 recorded the gap as missing for every service, and this closes
/// it for Recipes.
/// </remarks>
public class MigrationTests
{
    [Fact]
    public void The_migrations_match_the_model()
    {
        using var context = new RecipesDesignTimeFactoryProbe().Create();

        Assert.False(context.Database.HasPendingModelChanges());
    }

    /// <summary>
    /// The design-time context, which is SQL Server with no connection — the shape a migration is generated
    /// against (<see cref="RecipesDbContext"/>'s design-time factory is internal to the domain assembly).
    /// </summary>
    private sealed class RecipesDesignTimeFactoryProbe
    {
        public RecipesDbContext Create() => new(
            new DbContextOptionsBuilder<RecipesDbContext>()
                .UseSqlServer("Server=none;Database=none;Trusted_Connection=False")
                .Options);
    }
}
