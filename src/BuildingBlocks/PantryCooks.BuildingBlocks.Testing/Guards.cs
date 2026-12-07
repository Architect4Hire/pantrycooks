using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.BuildingBlocks.Testing;

/// <summary>
/// The service boundary read from compiled assemblies (<c>.claude/rules/services.md</c>, "Boundaries"): what each
/// of a service's assemblies actually references, which a project file can hide behind a transitive reference.
/// </summary>
public static class ServiceBoundary
{
    /// <summary>
    /// Every reference in <paramref name="serviceAssemblies"/> that breaks the boundary: another service's Api,
    /// Domain or Worker, any PantryCooks host, or the Service Bus SDK, which only the outbox may use.
    /// </summary>
    /// <param name="service">The service's name as its projects spell it, e.g. <c>Recipes</c>.</param>
    /// <param name="serviceAssemblies">The service's Api, Domain, Contracts (and Worker) assemblies.</param>
    public static IReadOnlyList<string> Violations(string service, params Assembly[] serviceAssemblies)
    {
        var own = $"PantryCooks.{service}.";
        var offenders = new List<string>();

        foreach (var assembly in serviceAssemblies)
        {
            var name = assembly.GetName().Name!;
            var isContracts = name.EndsWith(".Contracts", StringComparison.Ordinal);

            foreach (var reference in assembly.GetReferencedAssemblies().Select(reference => reference.Name!))
            {
                var allowed =
                    !reference.StartsWith("PantryCooks.", StringComparison.Ordinal)
                        ? !reference.StartsWith("Azure.Messaging.ServiceBus", StringComparison.Ordinal)
                        : reference.StartsWith(own, StringComparison.Ordinal)
                          || reference.EndsWith(".Contracts", StringComparison.Ordinal)
                          || reference == "PantryCooks.BuildingBlocks"
                          || (!isContracts && reference.StartsWith("PantryCooks.BuildingBlocks.", StringComparison.Ordinal))
                          || (!isContracts && reference == "PantryCooks.ServiceDefaults");

                // A Contracts assembly is what every other service references: it carries no persistence, no
                // messaging host and no ServiceDefaults, only BuildingBlocks' contract types.
                if (!allowed)
                {
                    offenders.Add($"{name} references {reference}");
                }
            }
        }

        return offenders;
    }
}

/// <summary>
/// The service's schema, read from its SQL Server model and its migrations (<c>.claude/rules/services.md</c>,
/// "Data ownership"): every table is in the service's schema, the migration history too, and no migration
/// statement names another.
/// </summary>
public static partial class SchemaOwnership
{
    /// <summary>Every entity, table or migration statement outside the context's own schema.</summary>
    public static IReadOnlyList<string> Violations<TContext>() where TContext : ServiceDbContext
    {
        var schema = ServicePersistence.SchemaOf<TContext>();
        var options = new DbContextOptionsBuilder<TContext>()
            .UseServiceSqlServer("Server=schema-ownership-check;Database=none", schema)
            .Options;

        using var context = (TContext)Activator.CreateInstance(typeof(TContext), options)!;
        var offenders = new List<string>();

        foreach (var entity in context.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            if (table is null)
            {
                offenders.Add($"{entity.DisplayName()} is not mapped to a table of {schema}");
                continue;
            }

            if (!string.Equals(entity.GetSchema(), schema, StringComparison.Ordinal))
            {
                offenders.Add($"{entity.DisplayName()} maps to {entity.GetSchema() ?? "the default schema"}.{table}");
            }

            if (entity.GetViewName() is { } view || entity.GetSqlQuery() is not null || entity.GetFunctionName() is not null)
            {
                offenders.Add($"{entity.DisplayName()} maps to a view, query or function");
            }
        }

        var script = context.GetService<IMigrator>().GenerateScript();
        if (!script.Contains($"[{schema}].[{ServicePersistence.MigrationsHistoryTable}]", StringComparison.Ordinal))
        {
            offenders.Add($"the migration history is not kept in {schema}");
        }

        foreach (Match match in QualifiedName().Matches(script))
        {
            var named = match.Groups["schema"].Value;
            if (!string.Equals(named, schema, StringComparison.Ordinal) && !IsEngineCatalogRead(named, match.Groups["object"].Value))
            {
                offenders.Add($"a migration names [{named}].[{match.Groups["object"].Value}]");
            }
        }

        foreach (Match match in SchemaLiteral().Matches(script))
        {
            var named = match.Groups["schema"].Value;
            if (!string.Equals(named, schema, StringComparison.Ordinal))
            {
                offenders.Add($"a migration creates or uses the schema {named}");
            }
        }

        return [.. offenders.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// The one name outside the service's schema a migration may carry: SQL Server's own catalog view that EF Core
    /// reads before every seed-data insert (<c>HasData</c>) to decide whether it needs <c>IDENTITY_INSERT</c>. It is
    /// the engine's metadata, which no service owns, and it is only read. Anything else in <c>sys</c>, like anything
    /// in another service's schema, is still refused.
    /// </summary>
    private static bool IsEngineCatalogRead(string schema, string objectName) =>
        string.Equals(schema, "sys", StringComparison.Ordinal) && string.Equals(objectName, "identity_columns", StringComparison.Ordinal);

    [GeneratedRegex(@"\[(?<schema>[^\]]+)\]\.\[(?<object>[^\]]+)\]")]
    private static partial Regex QualifiedName();

    [GeneratedRegex(@"SCHEMA_ID\(N'(?<schema>[^']+)'\)|CREATE SCHEMA \[(?<schema>[^\]]+)\]")]
    private static partial Regex SchemaLiteral();
}

/// <summary>
/// The reviewed list of messages a service owns, <c>events-v1.json</c> beside its OpenAPI snapshot
/// (<c>.claude/rules/messaging.md</c>, "Versioning"). Any change fails until the snapshot is regenerated with
/// <c>UPDATE_EVENT_SNAPSHOT=1</c> and the diff is read.
/// </summary>
public static class EventContract
{
    public const string UpdateVariable = "UPDATE_EVENT_SNAPSHOT";

    /// <summary>
    /// Field names no message carries: secrets, tokens, prompt bodies, and a member's diets and allergens, which
    /// only Identity, Household and (per call) AI may hold (<c>.claude/rules/tenancy.md</c>). A service that is
    /// allowed one says so with its own reviewed exception; none is today.
    /// </summary>
    public static readonly IReadOnlyList<string> ForbiddenFieldFragments =
        ["password", "secret", "token", "credential", "prompt", "allergen", "diet"];

    /// <summary>The snapshot as it is now: every event the service publishes and every command it receives.</summary>
    public static string Describe(Assembly contracts, string service) =>
        Describe(MessageType.DeclaredIn(contracts), service);

    /// <summary>The snapshot of the given message types.</summary>
    public static string Describe(IEnumerable<MessageType> declared, string service)
    {
        var messages = declared
            .Where(message => message.IsCommand || string.Equals(message.Service, service, StringComparison.OrdinalIgnoreCase))
            .Select(message => new JsonObject
            {
                ["eventType"] = message.EventType,
                ["kind"] = message.IsCommand ? "command" : "event",
                ["destination"] = message.Destination,
                ["type"] = message.ClrType.FullName,
                ["ordered"] = typeof(IOrderedMessage).IsAssignableFrom(message.ClrType),
                ["fields"] = new JsonArray([.. Fields(message.ClrType)]),
            });

        return new JsonArray([.. messages]).ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine;
    }

    /// <summary>
    /// The differences between the snapshot on disk and the contracts, and any forbidden field; empty when they
    /// agree. With <see cref="UpdateVariable"/> set, rewrites the snapshot instead and reports nothing.
    /// </summary>
    /// <param name="contracts">The service's Contracts assembly.</param>
    /// <param name="service">The service's name, as its events' first segment.</param>
    /// <param name="reviewedReferenceFields">
    /// Fields a forbidden word names that carry no one's data, each reviewed and named here in full —
    /// <c>Catalog.IngredientChanged.v1.Allergens</c>: what an ingredient is made from is platform reference data, not a
    /// member's allergens (RP.1.9). The forbidden words exist because a person's diets and allergens may never leave
    /// Identity and Household (<c>.claude/rules/tenancy.md</c>); a field about a food rather than a person is named here
    /// by the test of the service that publishes it, where a reviewer sees it, and nowhere else.
    /// </param>
    /// <param name="testFile">Supplied by the compiler: the snapshot lives in the calling test project.</param>
    public static IReadOnlyList<string> Differences(
        Assembly contracts,
        string service,
        IReadOnlyCollection<string>? reviewedReferenceFields = null,
        [CallerFilePath] string testFile = "")
    {
        var path = SnapshotPath(testFile, "events-v1.json");
        var current = Describe(contracts, service);
        var problems = new List<string>();

        foreach (var message in MessageType.DeclaredIn(contracts))
        {
            foreach (var property in message.ClrType.GetProperties())
            {
                if (ForbiddenFieldFragments.Any(fragment => property.Name.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                    && reviewedReferenceFields?.Contains($"{message.EventType}.{property.Name}") != true)
                {
                    problems.Add($"{message.EventType} carries {property.Name}, which no message may carry");
                }
            }
        }

        // A breaking change fails whether or not the snapshot is being regenerated: regenerating it is how an
        // additive change is accepted, never how a breaking one is (.claude/rules/messaging.md, "Versioning").
        if (File.Exists(path))
        {
            problems.AddRange(BreakingChanges(File.ReadAllText(path), current));
        }

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            if (problems.Count == 0)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, current);
            }

            return problems;
        }

        if (!File.Exists(path))
        {
            problems.Add($"There is no snapshot at {path}. Run the tests with {UpdateVariable}=1 and review it.");
        }
        else if (!string.Equals(Normalize(File.ReadAllText(path)), Normalize(current), StringComparison.Ordinal))
        {
            problems.Add($"The messages differ from {path}. If the change is intended and additive, regenerate it with "
                + $"{UpdateVariable}=1 and read the diff; a breaking change is a new version (.claude/rules/messaging.md).");
        }

        return problems;
    }

    /// <summary>
    /// What changed incompatibly from the reviewed snapshot to the current one: a message removed, its destination,
    /// kind or ordering changed, a field removed or retyped, a field made nullable, or a field added that is not
    /// optional. Each is a new version (<c>&lt;Name&gt;V2</c>) published beside the old one instead.
    /// </summary>
    public static IReadOnlyList<string> BreakingChanges(string reviewed, string current)
    {
        static Dictionary<string, JsonObject> ByType(string json) =>
            (JsonNode.Parse(json) as JsonArray ?? [])
                .OfType<JsonObject>()
                .ToDictionary(message => (string)message["eventType"]!, StringComparer.Ordinal);

        static Dictionary<string, JsonObject> FieldsOf(JsonObject message) =>
            (message["fields"] as JsonArray ?? [])
                .OfType<JsonObject>()
                .ToDictionary(field => (string)field["name"]!, StringComparer.Ordinal);

        var before = ByType(reviewed);
        var after = ByType(current);
        var problems = new List<string>();

        foreach (var (eventType, old) in before)
        {
            if (!after.TryGetValue(eventType, out var now))
            {
                problems.Add($"{eventType} was removed; retire a version by a decision record, not by deleting it");
                continue;
            }

            foreach (var property in new[] { "destination", "kind", "ordered" })
            {
                if (old[property]?.ToJsonString() != now[property]?.ToJsonString())
                {
                    problems.Add($"{eventType} changed its {property}");
                }
            }

            var oldFields = FieldsOf(old);
            var newFields = FieldsOf(now);

            foreach (var (name, field) in oldFields)
            {
                if (!newFields.TryGetValue(name, out var kept))
                {
                    problems.Add($"{eventType} lost its field {name}");
                }
                else if ((string?)kept["type"] != (string?)field["type"])
                {
                    problems.Add($"{eventType}.{name} changed type from {field["type"]} to {kept["type"]}");
                }
                else if (!(bool)field["nullable"]! && (bool)kept["nullable"]!)
                {
                    problems.Add($"{eventType}.{name} became nullable");
                }
            }

            foreach (var (name, field) in newFields)
            {
                if (!oldFields.ContainsKey(name) && !(bool)field["nullable"]!)
                {
                    problems.Add($"{eventType} gained the required field {name}; an added field is optional");
                }
            }
        }

        return problems;
    }

    /// <summary>A snapshot's path: <c>&lt;test project&gt;/Api/Snapshots/&lt;name&gt;</c>.</summary>
    public static string SnapshotPath(string testFile, string name)
    {
        for (var directory = new DirectoryInfo(Path.GetDirectoryName(testFile)!); directory is not null; directory = directory.Parent)
        {
            if (directory.EnumerateFiles("*.Tests.csproj").Any())
            {
                return Path.Combine(directory.FullName, "Api", "Snapshots", name);
            }
        }

        throw new InvalidOperationException($"No test project contains {testFile}.");
    }

    /// <summary>
    /// Every field of a message, and of every message type nested inside it.
    /// </summary>
    /// <remarks>
    /// A message may carry a record of its own — <c>MediaReadyV1</c> carries a list of <c>MediaRenditionV1</c>
    /// (RP.1.2) — and those fields are as much of the contract as the top-level ones. The snapshot therefore
    /// recurses into any type declared beside the message in a <c>PantryCooks.*.Contracts</c> assembly, so renaming
    /// or removing a nested field fails <c>EventContractTests</c> like any other break. A type already on the way
    /// down is not walked again, so a record that refers to itself cannot loop.
    /// </remarks>
    private static IEnumerable<JsonNode> Fields(Type type) => Fields(type, []);

    private static IEnumerable<JsonNode> Fields(Type type, IReadOnlyCollection<Type> enclosing)
    {
        var nullability = new NullabilityInfoContext();

        return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .OrderBy(property => property.MetadataToken)
            .Select(property =>
            {
                var field = new JsonObject
                {
                    ["name"] = MessageEnvelope.JsonOptions.PropertyNamingPolicy?.ConvertName(property.Name) ?? property.Name,
                    ["type"] = TypeName(property.PropertyType),
                    ["nullable"] = nullability.Create(property).ReadState == NullabilityState.Nullable,
                };

                if (NestedContractType(property.PropertyType, type) is { } nested && !enclosing.Contains(nested))
                {
                    field["fields"] = new JsonArray([.. Fields(nested, [.. enclosing, type])]);
                }

                return (JsonNode)field;
            });
    }

    /// <summary>
    /// The type a property carries that the snapshot should walk into, directly or as the element of a collection,
    /// or null when it carries something recorded by name alone (a string, a number, an instant, an id, an enum).
    /// </summary>
    /// <param name="type">The property's type.</param>
    /// <param name="declaring">
    /// The type the property is declared on. A type the producer declared <em>beside</em> the message — the same
    /// assembly — is part of the contract and is walked; anything from another assembly is a primitive as far as
    /// the snapshot is concerned.
    /// </param>
    private static Type? NestedContractType(Type type, Type declaring)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return NestedContractType(underlying, declaring);
        }

        if (type.IsGenericType && type.GetGenericArguments() is [var element])
        {
            return NestedContractType(element, declaring);
        }

        return !type.IsPrimitive && !type.IsEnum && type != typeof(string) && type.Assembly == declaring.Assembly
            ? type
            : null;
    }

    private static string TypeName(Type type) =>
        Nullable.GetUnderlyingType(type) is { } underlying ? TypeName(underlying)
        : type.IsGenericType ? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(",", type.GetGenericArguments().Select(TypeName))}>"
        : type.Name;

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
}

/// <summary>
/// Every <c>.conflict</c> code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes"): a
/// <see cref="RetryAdviceAttribute"/> on its constant, or a place on the service's reviewed list of state
/// conflicts, which no retry cures.
/// </summary>
public static class ProblemCatalog
{
    public static IReadOnlyList<string> UnclassifiedConflicts(Assembly domain, IEnumerable<string> reviewedStateConflicts)
    {
        var reviewed = reviewedStateConflicts.ToHashSet(StringComparer.Ordinal);
        var classified = ProblemResults.ClassifiedCodesIn(domain).Select(code => code.Code).ToHashSet(StringComparer.Ordinal);

        return
        [
            .. ProblemResults.ErrorCodeFieldsIn(domain)
                .Select(field => (string)field.GetRawConstantValue()!)
                .Where(code => code.EndsWith(".conflict", StringComparison.Ordinal))
                .Where(code => !classified.Contains(code) && !reviewed.Contains(code))
                .Order(StringComparer.Ordinal),
        ];
    }
}
