using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.BuildingBlocks.Testing;

namespace PantryCooks.BuildingBlocks.Tests.Fixtures;

/// <summary>A service of the tests' own, "Widgets", with one table, one event it publishes and one it consumes.</summary>
public sealed class WidgetsDbContext(DbContextOptions<WidgetsDbContext> options) : ServiceDbContext(options)
{
    public override string Schema => "widgets";

    public DbSet<Widget> Widgets => Set<Widget>();

    public DbSet<GadgetView> GadgetViews => Set<GadgetView>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Widget>(widget =>
        {
            widget.ToTable("Widgets");
            widget.HasKey(row => row.Id);
            widget.HasIndex(row => row.Name).IsUnique();
        });
        modelBuilder.Entity<GadgetView>(view =>
        {
            view.ToTable("GadgetViews");
            view.HasKey(row => row.GadgetId);
        });
    }
}

public class Widget
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;
}

/// <summary>A projection of another service's gadgets.</summary>
public class GadgetView
{
    public Guid GadgetId { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTimeOffset SourceOccurredAt { get; set; }
}

[IntegrationEvent("Widgets.WidgetMade", 1)]
public sealed record WidgetMadeV1(Guid WidgetId, string Name) : IIntegrationEvent;

[IntegrationEvent("Widgets.WidgetMoved", 1)]
public sealed record WidgetMovedV1(Guid WidgetId, string To, Guid HouseholdId) : IIntegrationEvent, IHouseholdMessage, IOrderedMessage
{
    public string OrderingKey => WidgetId.ToString();
}

[IntegrationEvent("Widgets.WidgetShared", 1)]
public sealed record WidgetSharedV1(Guid WidgetId, string AccountId) : IIntegrationEvent, IAccountMessage;

/// <summary>Another service's event, which Widgets consumes and may never publish.</summary>
[IntegrationEvent("Gadgets.GadgetRenamed", 1)]
public sealed record GadgetRenamedV1(Guid GadgetId, string Name) : IIntegrationEvent;

/// <summary>What the gadget handler does on its next call, set by a test.</summary>
public sealed class GadgetHandlerBehaviour
{
    public int Calls { get; set; }

    public Exception? Throw { get; set; }

    /// <summary>When set, the handler also publishes a widget event, which must commit or roll back with it.</summary>
    public bool PublishFollowUp { get; set; }

    /// <summary>When set, the handler throws after writing, to show its writes roll back.</summary>
    public bool FailAfterWriting { get; set; }

    public MessageContext? LastContext { get; set; }
}

public sealed class GadgetRenamedHandler(WidgetsDbContext context, IOutbox outbox, GadgetHandlerBehaviour behaviour)
    : IIntegrationMessageHandler<GadgetRenamedV1>
{
    public async Task HandleAsync(GadgetRenamedV1 message, MessageContext messageContext, CancellationToken cancellationToken)
    {
        behaviour.Calls++;
        behaviour.LastContext = messageContext;

        if (behaviour.Throw is { } exception)
        {
            throw exception;
        }

        var view = await context.GadgetViews.SingleOrDefaultAsync(row => row.GadgetId == message.GadgetId, cancellationToken);
        if (ProjectionGuard.IsNewer(view?.SourceOccurredAt, messageContext.OccurredAt))
        {
            if (view is null)
            {
                view = new GadgetView { GadgetId = message.GadgetId };
                context.GadgetViews.Add(view);
            }

            view.Name = message.Name;
            view.SourceOccurredAt = messageContext.OccurredAt;
        }

        if (behaviour.PublishFollowUp)
        {
            outbox.Enqueue(new WidgetMadeV1(Guid.NewGuid(), "follow-up"));
        }

        await context.SaveChangesAsync(cancellationToken);

        if (behaviour.FailAfterWriting)
        {
            throw new InvalidOperationException("Failed after writing.");
        }
    }
}

public static class WidgetsHost
{
    public const string ServiceName = "Widgets";

    public static Task<ServiceTestHost<WidgetsDbContext>> CreateAsync(GadgetHandlerBehaviour? behaviour = null) =>
        ServiceTestHost<WidgetsDbContext>.CreateAsync(
            ServiceName,
            services => services.AddSingleton(behaviour ?? new GadgetHandlerBehaviour()),
            messaging => messaging.Subscribe<GadgetRenamedV1, GadgetRenamedHandler>());

    /// <summary>Adds a widget and enqueues its event, saving both in one SaveChanges.</summary>
    public static Task<Guid> MakeWidgetAsync(this ServiceTestHost<WidgetsDbContext> host, string name) =>
        host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<WidgetsDbContext>();
            var widget = new Widget { Id = Guid.NewGuid(), Name = name };
            context.Widgets.Add(widget);
            provider.GetRequiredService<IOutbox>().Enqueue(new WidgetMadeV1(widget.Id, name));
            await context.SaveChangesAsync();
            return widget.Id;
        });

}
