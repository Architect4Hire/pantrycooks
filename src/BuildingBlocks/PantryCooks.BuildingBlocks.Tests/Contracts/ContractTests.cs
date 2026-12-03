using Microsoft.AspNetCore.Http;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Tests.Fixtures;

namespace PantryCooks.BuildingBlocks.Tests.Contracts;

/// <summary>Message declarations, problem codes and the guard checks every service's tests rely on.</summary>
public class ContractTests
{
    [IntegrationEvent("Widgets.Unversioned", 1)]
    private sealed record UnversionedEvent(Guid Id) : IIntegrationEvent;

    private sealed record UndeclaredV1(Guid Id) : IIntegrationEvent;

    [IntegrationEvent("widgets.lowercase", 1)]
    private sealed record LowercaseV1(Guid Id) : IIntegrationEvent;

    [IntegrationCommand("Widgets.Polish", 1, "widgets-requests")]
    private sealed record PolishV1(Guid Id) : IIntegrationCommand;

    [Fact]
    public void A_message_type_is_named_service_dot_name_dot_version_and_goes_to_its_owners_topic()
    {
        var made = MessageType.Of<WidgetMadeV1>();

        Assert.Equal("Widgets.WidgetMade.v1", made.EventType);
        Assert.Equal("Widgets", made.Service);
        Assert.Equal("widgets-events", made.Destination);
        Assert.False(made.IsCommand);

        var polish = MessageType.Of<PolishV1>();
        Assert.True(polish.IsCommand);
        Assert.Equal("widgets-requests", polish.Destination);
    }

    [Theory]
    [InlineData(typeof(UnversionedEvent))]
    [InlineData(typeof(UndeclaredV1))]
    [InlineData(typeof(LowercaseV1))]
    public void A_badly_declared_message_is_refused(Type type) =>
        Assert.Throws<InvalidOperationException>(() => MessageType.Of(type));

    [Theory]
    [InlineData("recipes.version.not_found", StatusCodes.Status404NotFound)]
    [InlineData("recipes.version.stale.conflict", StatusCodes.Status409Conflict)]
    [InlineData("limits.ai.exhausted", StatusCodes.Status429TooManyRequests)]
    [InlineData("grocery.partner.unavailable", StatusCodes.Status503ServiceUnavailable)]
    [InlineData("idempotency.key_reused", StatusCodes.Status422UnprocessableEntity)]
    [InlineData("recipes.title_invalid", StatusCodes.Status400BadRequest)]
    public void A_codes_suffix_decides_its_status(string code, int status) =>
        Assert.Equal(status, ProblemResults.StatusFor(code));

    public static class WidgetErrorCodes
    {
        [RetryAdvice(ProblemRetry.Reread)]
        public const string Stale = "widgets.widget.stale.conflict";

        [RetryAdvice(ProblemRetry.Same)]
        public const string NotSaved = "widgets.widget.not_saved.conflict";

        public const string Unclassified = "widgets.widget.locked.conflict";
    }

    [Fact]
    public void A_classified_conflict_carries_its_own_retry_advice_and_an_unclassified_one_is_found()
    {
        ProblemResults.RegisterCodes(typeof(ContractTests).Assembly);

        Assert.Equal(ProblemRetry.Reread, ProblemResults.RetryFor(WidgetErrorCodes.Stale, 409));
        Assert.Equal(ProblemRetry.Same, ProblemResults.RetryFor(WidgetErrorCodes.NotSaved, 409));
        Assert.Equal(ProblemRetry.None, ProblemResults.RetryFor(WidgetErrorCodes.Unclassified, 409));
        Assert.Equal(ProblemRetry.Later, ProblemResults.RetryFor("anything.unavailable", 503));

        Assert.Equal([WidgetErrorCodes.Unclassified], ProblemCatalog.UnclassifiedConflicts(typeof(ContractTests).Assembly, []));
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(ContractTests).Assembly, [WidgetErrorCodes.Unclassified]));
    }

    [Fact]
    public void A_framework_problem_gets_a_code_and_retry_advice_and_loses_its_detail()
    {
        var context = new ProblemDetailsContext
        {
            HttpContext = new DefaultHttpContext(),
            ProblemDetails = { Status = 503, Detail = "Connection string Server=prod;Password=hunter2" },
        };
        context.ProblemDetails.Extensions["exception"] = "System.Exception: boom";

        ProblemResults.Customize(context);

        Assert.Equal("service_unavailable", context.ProblemDetails.Extensions[ProblemCodes.Extension]);
        Assert.Equal(ProblemRetry.Later, context.ProblemDetails.Extensions[ProblemRetry.Extension]);
        Assert.Null(context.ProblemDetails.Detail);
        Assert.False(context.ProblemDetails.Extensions.ContainsKey("exception"));
    }

    [Fact]
    public void A_breaking_change_to_a_published_contract_is_refused_and_an_optional_field_is_not()
    {
        const string Reviewed = """
            [{"eventType":"Widgets.WidgetMade.v1","kind":"event","destination":"widgets-events","ordered":false,
              "fields":[{"name":"widgetId","type":"Guid","nullable":false},{"name":"name","type":"String","nullable":false}]}]
            """;

        Assert.Empty(EventContract.BreakingChanges(Reviewed, """
            [{"eventType":"Widgets.WidgetMade.v1","kind":"event","destination":"widgets-events","ordered":false,
              "fields":[{"name":"widgetId","type":"Guid","nullable":false},{"name":"name","type":"String","nullable":false},
                        {"name":"colour","type":"String","nullable":true}]}]
            """));

        var broken = EventContract.BreakingChanges(Reviewed, """
            [{"eventType":"Widgets.WidgetMade.v1","kind":"event","destination":"widgets-events","ordered":true,
              "fields":[{"name":"widgetId","type":"String","nullable":false},{"name":"size","type":"Int32","nullable":false}]}]
            """);

        Assert.Contains(broken, problem => problem.Contains("ordered", StringComparison.Ordinal));
        Assert.Contains(broken, problem => problem.Contains("lost its field name", StringComparison.Ordinal));
        Assert.Contains(broken, problem => problem.Contains("widgetId changed type", StringComparison.Ordinal));
        Assert.Contains(broken, problem => problem.Contains("required field size", StringComparison.Ordinal));
        Assert.Contains("was removed", Assert.Single(EventContract.BreakingChanges(Reviewed, "[]")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_service_cannot_name_the_transport_tables()
    {
        // The outbox, inbox and idempotency rows are the building blocks' own: a service that could add an outbox
        // row directly could publish another service's event past IOutbox's check.
        var persistence = typeof(PantryCooks.BuildingBlocks.Persistence.ServiceDbContext);

        foreach (var name in new[] { "Outbox.OutboxMessage", "Inbox.InboxMessage", "Idempotency.IdempotencyRecord" })
        {
            var type = persistence.Assembly.GetType($"PantryCooks.BuildingBlocks.Persistence.{name}", throwOnError: true)!;
            Assert.False(type.IsPublic, $"{name} is public.");
        }

        Assert.DoesNotContain(persistence.GetProperties(), property =>
            property.PropertyType.IsGenericType
            && property.PropertyType.GetGenericTypeDefinition() == typeof(Microsoft.EntityFrameworkCore.DbSet<>));
    }

    [Fact]
    public void The_widgets_schema_holds_every_table_and_its_migration_history()
    {
        Assert.Empty(SchemaOwnership.Violations<WidgetsDbContext>());
    }

    [Fact]
    public void Seed_data_may_read_the_catalog_view_ef_core_checks_but_nothing_else_outside_the_schema()
    {
        // EF Core's own seed insert reads [sys].[identity_columns]; that read is allowed and nothing else in sys is.
        Assert.Empty(SchemaOwnership.Violations<SeededDbContext>());
        Assert.Equal(["a migration names [sys].[tables]"], SchemaOwnership.Violations<CatalogReadingDbContext>());
    }

    [Fact]
    public void The_event_contract_lists_what_a_service_owns_and_refuses_a_bad_declaration()
    {
        var description = EventContract.Describe(
            [MessageType.Of<WidgetMadeV1>(), MessageType.Of<GadgetRenamedV1>(), MessageType.Of<PolishV1>()], "Widgets");

        Assert.Contains("\"Widgets.WidgetMade.v1\"", description, StringComparison.Ordinal);
        Assert.Contains("\"widgetId\"", description, StringComparison.Ordinal);
        Assert.Contains("\"Widgets.Polish.v1\"", description, StringComparison.Ordinal);
        Assert.DoesNotContain("Gadgets.GadgetRenamed", description, StringComparison.Ordinal);

        // This assembly also declares messages that are wrong on purpose: a contracts assembly holding one cannot
        // produce a snapshot at all.
        Assert.Throws<InvalidOperationException>(() => EventContract.Describe(typeof(ContractTests).Assembly, "Widgets"));
    }

    /// <summary>A message may carry a record of the producer's own, and those fields are contract too (RP.1.2).</summary>
    [IntegrationEvent("Widgets.WidgetPacked", 1)]
    public sealed record WidgetPackedV1(Guid WidgetId, IReadOnlyList<PackedPart> Parts, PackedPart? Spare)
        : IIntegrationEvent;

    public sealed record PackedPart(string Code, int Count, PartSize Size);

    public enum PartSize
    {
        Small,
        Large,
    }

    [Fact]
    public void The_event_contract_walks_into_a_record_the_message_carries()
    {
        var description = EventContract.Describe([MessageType.Of<WidgetPackedV1>()], "Widgets");

        // Without this a field of PackedPart could be renamed or removed and every service's EventContractTests
        // would still pass, on an event other services deserialise.
        Assert.Contains("\"code\"", description, StringComparison.Ordinal);
        Assert.Contains("\"count\"", description, StringComparison.Ordinal);

        // Through a collection and through a nullable alike.
        Assert.Equal(2, Occurrences(description, "\"code\""));

        // An enum is recorded by name: it has no fields to walk, and its values are not property names.
        Assert.Contains("\"type\": \"PartSize\"", description, StringComparison.Ordinal);
        Assert.DoesNotContain("\"small\"", description, StringComparison.Ordinal);
    }

    private static int Occurrences(string text, string value) =>
        (text.Length - text.Replace(value, string.Empty, StringComparison.Ordinal).Length) / value.Length;
}
