using Microsoft.EntityFrameworkCore;

namespace PantryCooks.MigrationService;

/// <summary>
/// The services whose migrations this host applies, in registration order.
/// </summary>
/// <remarks>
/// <para>
/// Every service owns exactly one schema and keeps its migration history in
/// <c>&lt;schema&gt;.__EFMigrationsHistory</c> (<c>.claude/rules/services.md</c>, "Data ownership"). This host is
/// the only one that references a service's Domain assembly, and it does so only to run that service's
/// migrations into that service's schema.
/// </para>
/// <para>
/// A service is added in its own prompt with two lines in <c>Program.cs</c>:
/// </para>
/// <code>
/// builder.AddMigrationTarget&lt;IdentityDbContext, HostApplicationBuilder&gt;();
/// migrations.Add&lt;IdentityDbContext&gt;(IdentityDbContext.SchemaName);
/// </code>
/// </remarks>
public sealed class SchemaMigrations
{
    private readonly List<Registration> registrations = [];

    public IReadOnlyList<Registration> Registrations => registrations;

    /// <summary>Registers one service's <see cref="DbContext"/> and the schema it owns.</summary>
    public SchemaMigrations Add<TContext>(string schema) where TContext : DbContext
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        if (registrations.Any(registration => registration.Schema == schema))
        {
            throw new InvalidOperationException(
                $"The schema '{schema}' is already registered. Exactly one service owns each schema.");
        }

        registrations.Add(new Registration(typeof(TContext), schema));
        return this;
    }

    public sealed record Registration(Type ContextType, string Schema);
}
