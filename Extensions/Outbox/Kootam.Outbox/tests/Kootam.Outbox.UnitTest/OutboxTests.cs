using Kootam.Framework.Domain.Entities;
using Kootam.Framework.Domain.Events;
using Kootam.Framework.Infrastructure.Events;
using Kootam.Framework.Infrastructure.Persistence.DbContexts;
using Kootam.MessageBroker.Abstractions.Contracts;
using Kootam.MessageBroker.Abstractions.Models;
using Kootam.Outbox.DependencyInjection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Kootam.Outbox.UnitTest;

public class OutboxTests
{
    [Fact]
    public async Task Aggregate_and_outbox_row_commit_and_roll_back_together()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var scope = fixture.Provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
            var order = new Order();
            order.Place(Guid.NewGuid());
            db.Orders.Add(order);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.SaveChangesAsync();
            Assert.Equal(1, await db.Set<OutboxMessage>().CountAsync());
            await transaction.RollbackAsync();
        }

        await using var check = fixture.Provider.CreateAsyncScope();
        var saved = check.ServiceProvider.GetRequiredService<OutboxTestDb>();
        saved.ChangeTracker.Clear();
        Assert.Equal(0, await saved.Orders.CountAsync());
        Assert.Equal(0, await saved.Set<OutboxMessage>().CountAsync());
    }

    [Fact]
    public async Task Committed_row_is_published_by_a_later_publisher()
    {
        await using var fixture = await Fixture.CreateAsync();
        Guid eventId;
        await using (var scope = fixture.Provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
            var order = new Order();
            eventId = Guid.NewGuid();
            order.Place(eventId);
            db.Orders.Add(order);
            await db.SaveChangesAsync();
        }

        Assert.Empty(fixture.Publisher.Payloads);
        var publisher = fixture.Provider.GetRequiredService<OutboxPublisherService<OutboxTestDb>>();
        await publisher.PublishPendingAsync();

        Assert.Single(fixture.Publisher.Payloads);
        Assert.Equal("ordering.order-placed", fixture.Publisher.RoutingKeys[0]);
        Assert.Equal("events", fixture.Publisher.Exchanges[0]);

        await using var check = fixture.Provider.CreateAsyncScope();
        var saved = check.ServiceProvider.GetRequiredService<OutboxTestDb>();
        var row = await saved.Set<OutboxMessage>().SingleAsync(message => message.Id == eventId);
        Assert.NotNull(row.ProcessedAtUtc);
    }

    [Fact]
    public async Task Duplicate_delivery_is_processed_once()
    {
        await using var fixture = await Fixture.CreateAsync();
        var messageId = Guid.NewGuid();
        var runs = 0;

        await using (var scope = fixture.Provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
            var first = await IdempotentConsumer.Wrap(db, "ordering", messageId, _ =>
            {
                runs++;
                db.Work.Add(new HandledWork { Id = Guid.NewGuid() });
                return Task.CompletedTask;
            });
            var second = await IdempotentConsumer.Wrap(db, "ordering", messageId, _ =>
            {
                runs++;
                db.Work.Add(new HandledWork { Id = Guid.NewGuid() });
                return Task.CompletedTask;
            });

            Assert.True(first);
            Assert.False(second);
        }

        Assert.Equal(1, runs);
        await using var check = fixture.Provider.CreateAsyncScope();
        var saved = check.ServiceProvider.GetRequiredService<OutboxTestDb>();
        Assert.Equal(1, await saved.Work.CountAsync());
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection connection;
        public ServiceProvider Provider { get; }
        public RecordingPublisher Publisher { get; }

        private Fixture(SqliteConnection connection, ServiceProvider provider, RecordingPublisher publisher)
        {
            this.connection = connection;
            Provider = provider;
            Publisher = publisher;
        }

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection($"Data Source=file:outbox-{Guid.NewGuid():N}?mode=memory&cache=shared");
            await connection.OpenAsync();
            var publisher = new RecordingPublisher();
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DomainEvents:DispatchMode"] = "BeforeCommit",
                    ["Outbox:MaxAttempts"] = "3"
                })
                .Build();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<OutboxTestDb>(options => options.UseSqlite(connection));
            services.AddDomainEvents(configuration);
            services.AddOutbox<OutboxTestDb>(configuration);
            services.AddScoped<IDomainEventHandler<OrderPlaced>, OrderPlacedHandler>();
            services.AddSingleton<IMessagePublisher>(publisher);
            var provider = services.BuildServiceProvider();

            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
            await db.Database.EnsureCreatedAsync();
            return new Fixture(connection, provider, publisher);
        }

        public async ValueTask DisposeAsync()
        {
            await Provider.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class RecordingPublisher : IMessagePublisher
    {
        public List<string> Payloads { get; } = [];
        public List<string> RoutingKeys { get; } = [];
        public List<string?> Exchanges { get; } = [];

        public Task PublishAsync<T>(T message, string queueName, PublishOptions? options = null, CancellationToken cancellationToken = default)
        {
            Payloads.Add(message?.ToString() ?? string.Empty);
            RoutingKeys.Add(options?.RoutingKey ?? queueName);
            Exchanges.Add(options?.Exchange);
            return Task.CompletedTask;
        }

        public Task PublishAsync<T>(MessageEnvelope<T> envelope, string queueName, PublishOptions? options = null, CancellationToken cancellationToken = default)
            => PublishAsync(envelope.Payload, queueName, options, cancellationToken);
    }
}

public sealed class OrderPlaced(Guid orderId) : IDomainEvent
{
    public Guid OrderId { get; } = orderId;
}

public sealed class OrderPlacedIntegration(Guid orderId) : IIntegrationEvent
{
    public Guid EventId { get; } = orderId;
    public DateTime OccurredAtUtc { get; } = DateTime.UtcNow;
    public Guid OrderId { get; } = orderId;
}

public sealed class Order : AggregateRoot<long>
{
    public Guid OrderId { get; private set; }

    public void Place(Guid orderId) => Apply(new OrderPlaced(orderId));

    private void On(OrderPlaced domainEvent) => OrderId = domainEvent.OrderId;
}

public sealed class HandledWork
{
    public Guid Id { get; set; }
}

public sealed class OrderPlacedHandler(IOutbox outbox) : IDomainEventHandler<OrderPlaced>
{
    public Task Handle(OrderPlaced domainEvent, CancellationToken cancellationToken)
    {
        outbox.Add(new OrderPlacedIntegration(domainEvent.OrderId), "ordering.order-placed", domainEvent.OrderId.ToString());
        return Task.CompletedTask;
    }
}

public sealed class OutboxTestDb : BaseCommandDbContext<OutboxTestDb>
{
    public OutboxTestDb(DbContextOptions<OutboxTestDb> options, IDomainEventDispatcher? domainEventDispatcher = null)
        : base(options, domainEventDispatcher)
    {
    }

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<HandledWork> Work => Set<HandledWork>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Order>();
        modelBuilder.Entity<HandledWork>().HasKey(work => work.Id);
        modelBuilder.ApplyOutbox();
    }
}
