using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Persistence;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Configuration;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Persistence;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Persistence.Extensions;
using EnterprisePlatform.SharedKernel.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure.IntegrationTests;

// The guarantees modules rely on, on the real engine: the integration event commits with the change that raised it, the
// processor publishes each message, and a consumer handles an event once even when it is delivered twice.
public sealed class OutboxAndInboxTests(WidgetsDatabase database) : IClassFixture<WidgetsDatabase>, IAsyncLifetime
{
    private readonly ServiceProvider _services = database.Services;

    // One container for the class; every test starts from empty tables.
    public ValueTask InitializeAsync() => new(database.ResetAsync());

    [Fact]
    public async Task SaveChanges_AggregateRaisedAnEvent_StoresTheIntegrationEventInTheSameTransaction()
    {
        await CreateWidgetAsync("first");

        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        WidgetsDbContext db = scope.ServiceProvider.GetRequiredService<WidgetsDbContext>();
        OutboxMessage message = await db.Set<OutboxMessage>().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Null(message.ProcessedAt);
        Assert.IsType<WidgetCreatedIntegrationEvent>(message.ToEvent());
    }

    [Fact]
    public async Task ProcessBatch_PendingMessage_IsHandledOnceAndMarkedProcessed()
    {
        await CreateWidgetAsync("first");
        IOutboxProcessor processor = _services.GetRequiredService<IOutboxProcessor>();

        int published = await processor.ProcessBatchAsync(TestContext.Current.CancellationToken);
        int again = await processor.ProcessBatchAsync(TestContext.Current.CancellationToken);

        Assert.Equal((1, 0), (published, again));
        Assert.Equal(1, await CountAsync<WidgetCount>());
        Assert.Equal(1, await CountAsync<InboxMessage>());
    }

    [Fact]
    public async Task Inbox_SameEventDeliveredTwice_RunsTheHandlerOnce()
    {
        WidgetCreatedIntegrationEvent delivered = new(Guid.NewGuid(), Widget.CreatedAt, "twice");
        IEventBus bus = _services.GetRequiredService<IEventBus>();

        await bus.PublishAsync(delivered, TestContext.Current.CancellationToken);
        await bus.PublishAsync(delivered, TestContext.Current.CancellationToken);

        Assert.Equal(1, await CountAsync<WidgetCount>());
    }

    [Fact]
    public async Task ProcessBatch_HandlerFails_KeepsTheMessagePendingWithTheErrorAndAnAttempt()
    {
        await CreateWidgetAsync(CountWidgets.FailingName);

        await _services.GetRequiredService<IOutboxProcessor>().ProcessBatchAsync(TestContext.Current.CancellationToken);

        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        OutboxMessage message = await scope.ServiceProvider.GetRequiredService<WidgetsDbContext>().Set<OutboxMessage>()
            .SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal((1, (DateTimeOffset?)null), (message.Attempts, message.ProcessedAt));
        Assert.StartsWith(nameof(InvalidOperationException), message.Error, StringComparison.Ordinal);
        Assert.Equal(0, await CountAsync<InboxMessage>());
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task CreateWidgetAsync(string name)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<WidgetsDbContext>().Set<Widget>().Add(Widget.Create(name));
        Result saved = await scope.ServiceProvider.GetRequiredService<IWidgetsUnitOfWork>().SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.True(saved.IsSuccess);
    }

    private async Task<int> CountAsync<TEntity>()
        where TEntity : class
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WidgetsDbContext>().Set<TEntity>().CountAsync(TestContext.Current.CancellationToken);
    }
}

/// <summary>
/// PostgreSQL in a container with the tables of a minimal module, shared by the tests of a class.
/// </summary>
public sealed class WidgetsDatabase : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine").Build();

    public ServiceProvider Services { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync(TestContext.Current.CancellationToken);
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Database"] = _postgres.GetConnectionString() })
            .Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddInfrastructureBuildingBlocks();
        services.AddModuleDbContext<WidgetsDbContext>(configuration, "Database", WidgetsDbContext.Schema);
        services.AddModuleOutbox<WidgetsDbContext>(configuration.GetSection("Outbox"));
        services.AddScoped<IWidgetsUnitOfWork, WidgetsUnitOfWork>();
        services.AddScoped<IDomainEventHandler<WidgetCreated>, PublishWidgetCreated>();
        services.AddInboxHandlers<WidgetsDbContext>(typeof(CountWidgets).Assembly);
        Services = services.BuildServiceProvider(validateScopes: true);

        await using AsyncServiceScope scope = Services.CreateAsyncScope();
        WidgetsDbContext db = scope.ServiceProvider.GetRequiredService<WidgetsDbContext>();
        await db.Database.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(TestContext.Current.CancellationToken);
    }

    public async Task ResetAsync()
    {
        await using AsyncServiceScope scope = Services.CreateAsyncScope();
        WidgetsDbContext db = scope.ServiceProvider.GetRequiredService<WidgetsDbContext>();
        await db.Set<Widget>().ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        await db.Set<WidgetCount>().ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        await db.Set<OutboxMessage>().ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        await db.Set<InboxMessage>().ExecuteDeleteAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

// A minimal module: one aggregate, its domain event, the integration event and a consumer in the same module.
public sealed class WidgetsDbContext(DbContextOptions<WidgetsDbContext> options) : DbContext(options)
{
    public const string Schema = "widgets";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<Widget>(widget =>
        {
            widget.HasKey(item => item.Id);
            widget.Property(item => item.Name).HasMaxLength(100);
        });
        modelBuilder.Entity<WidgetCount>().HasKey(count => count.EventId);
        modelBuilder.ApplyDomainConventions();
        modelBuilder.AddOutboxAndInbox();
    }
}

public sealed class Widget : AggregateRoot<Guid>
{
    // A fixed instant: the tests do not depend on the clock.
    public static readonly DateTimeOffset CreatedAt = new(2030, 1, 7, 9, 0, 0, TimeSpan.Zero);

    private Widget(Guid id, string name)
        : base(id) => Name = name;

    private Widget() => Name = null!;

    public string Name { get; private set; }

    public static Widget Create(string name)
    {
        Widget widget = new(Guid.CreateVersion7(), name);
        widget.Raise(new WidgetCreated(CreatedAt, name));
        return widget;
    }
}

public sealed record WidgetCreated(DateTimeOffset OccurredAt, string Name) : DomainEvent(OccurredAt);

public sealed record WidgetCreatedIntegrationEvent(Guid Id, DateTimeOffset OccurredAt, string Name) : IIntegrationEvent;

public sealed record WidgetCount(Guid EventId);

public interface IWidgetsUnitOfWork : IUnitOfWork;

internal sealed class WidgetsUnitOfWork(WidgetsDbContext db, IServiceProvider services) : UnitOfWork<WidgetsDbContext>(db, services), IWidgetsUnitOfWork;

internal sealed class PublishWidgetCreated(IWidgetsUnitOfWork unitOfWork) : IDomainEventHandler<WidgetCreated>
{
    public Task HandleAsync(WidgetCreated domainEvent, CancellationToken cancellationToken = default)
    {
        unitOfWork.AddIntegrationEvent(new WidgetCreatedIntegrationEvent(domainEvent.Id, domainEvent.OccurredAt, domainEvent.Name));
        return Task.CompletedTask;
    }
}

internal sealed class CountWidgets(WidgetsDbContext db, IWidgetsUnitOfWork unitOfWork) : IEventHandler<WidgetCreatedIntegrationEvent>
{
    public const string FailingName = "fail";

    public async Task HandleAsync(WidgetCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        if (integrationEvent.Name == FailingName)
        {
            throw new InvalidOperationException("Simulated consumer failure.");
        }

        db.Set<WidgetCount>().Add(new WidgetCount(integrationEvent.Id));
        Result saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
        {
            throw new InvalidOperationException(saved.Error.Code);
        }
    }
}
