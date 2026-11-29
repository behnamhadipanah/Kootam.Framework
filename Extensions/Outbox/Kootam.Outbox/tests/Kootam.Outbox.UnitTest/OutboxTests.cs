using System.Data.Common;
using Kootam.Framework.Domain.Entities;
using Kootam.Framework.Domain.Events;
using Kootam.Framework.Infrastructure.Events;
using Kootam.Framework.Infrastructure.Persistence;
using Kootam.Framework.Infrastructure.Persistence.DbContexts;
using Kootam.MessageBroker.Abstractions.Contracts;
using Kootam.MessageBroker.Abstractions.Models;
using Kootam.Outbox.DependencyInjection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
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

    [Fact]
    public async Task Wrap_retries_inside_the_execution_strategy_and_skips_a_duplicate()
    {
        await using var fixture = await Fixture.CreateAsync(retryTimeouts: true);
        var messageId = Guid.NewGuid();
        var attempts = 0;

        await using (var scope = fixture.Provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
            var ran = await IdempotentConsumer.Wrap(db, "ordering", messageId, _ =>
            {
                attempts++;
                if (attempts == 1)
                    throw new TimeoutException("transient");

                db.Work.Add(new HandledWork { Id = Guid.NewGuid() });
                return Task.CompletedTask;
            });

            Assert.True(ran);
            Assert.Equal(2, attempts);
        }

        await using var second = fixture.Provider.CreateAsyncScope();
        var again = second.ServiceProvider.GetRequiredService<OutboxTestDb>();
        var duplicate = await IdempotentConsumer.Wrap(again, "ordering", messageId, _ =>
        {
            attempts++;
            return Task.CompletedTask;
        });

        Assert.False(duplicate);
        Assert.Equal(2, attempts);
        Assert.Equal(1, await again.Set<InboxMessage>().CountAsync());
        Assert.Equal(1, await again.Work.CountAsync());
    }

    [Fact]
    public async Task ExecuteInTransactionAsync_runs_under_a_retrying_strategy()
    {
        await using var fixture = await Fixture.CreateAsync(retryTimeouts: true);
        await using var scope = fixture.Provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
        var unitOfWork = new UnitOfWork<OutboxTestDb>(db);
        var attempts = 0;

        await unitOfWork.ExecuteInTransactionAsync(() =>
        {
            attempts++;
            if (attempts == 1)
                throw new TimeoutException("transient");

            db.Work.Add(new HandledWork { Id = Guid.NewGuid() });
            return Task.CompletedTask;
        });

        Assert.Equal(2, attempts);
        Assert.Equal(1, await db.Work.CountAsync());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.BeginTransactionAsync());
        Assert.Contains("ExecuteInTransactionAsync", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Claim_uses_one_statement_for_the_batch()
    {
        var counter = new ClaimCounter();
        await using var fixture = await Fixture.CreateAsync(interceptor: counter);
        await using (var scope = fixture.Provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
            for (var index = 0; index < 3; index++)
            {
                var order = new Order();
                order.Place(Guid.NewGuid());
                db.Orders.Add(order);
            }

            await db.SaveChangesAsync();
        }

        var publisher = fixture.Provider.GetRequiredService<OutboxPublisherService<OutboxTestDb>>();
        await publisher.PublishPendingAsync();

        Assert.Equal(1, counter.Claims);
        Assert.Equal(3, fixture.Publisher.Payloads.Count);
    }

    [Fact]
    public async Task Retention_cleanup_does_not_run_on_every_poll()
    {
        await using var fixture = await Fixture.CreateAsync(retentionIntervalMinutes: 60);
        var publisher = fixture.Provider.GetRequiredService<OutboxPublisherService<OutboxTestDb>>();
        var firstId = await SaveProcessedAsync(fixture, Guid.NewGuid());
        await publisher.PublishPendingAsync();

        await using (var scope = fixture.Provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
            Assert.False(await db.Set<OutboxMessage>().AnyAsync(message => message.Id == firstId));
        }

        var secondId = await SaveProcessedAsync(fixture, Guid.NewGuid());
        await publisher.PublishPendingAsync();

        await using var check = fixture.Provider.CreateAsyncScope();
        var saved = check.ServiceProvider.GetRequiredService<OutboxTestDb>();
        Assert.True(await saved.Set<OutboxMessage>().AnyAsync(message => message.Id == secondId));
    }

    [Fact]
    public async Task Claim_lease_follows_LeaseSeconds()
    {
        await using var fixture = await Fixture.CreateAsync(leaseSeconds: 45);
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

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Publisher.BeforeReturn = _ =>
        {
            started.TrySetResult();
            return release.Task;
        };

        var publisher = fixture.Provider.GetRequiredService<OutboxPublisherService<OutboxTestDb>>();
        var publishing = publisher.PublishPendingAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await using (var scope = fixture.Provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
            var row = await db.Set<OutboxMessage>().SingleAsync(message => message.Id == eventId);
            Assert.NotNull(row.LockedUntilUtc);
            var remaining = row.LockedUntilUtc.Value - DateTime.UtcNow;
            Assert.InRange(remaining.TotalSeconds, 30, 50);
        }

        release.TrySetResult();
        await publishing;
    }

    [Fact]
    public async Task Ordering_key_is_stored_and_order_is_not_claimed()
    {
        await using var fixture = await Fixture.CreateAsync();
        Guid eventId;
        await using (var scope = fixture.Provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            var integration = new OrderedEvent("listing-7");
            eventId = integration.EventId;
            outbox.Add(integration, "listing.published");
            await db.SaveChangesAsync();
        }

        await using var check = fixture.Provider.CreateAsyncScope();
        var saved = check.ServiceProvider.GetRequiredService<OutboxTestDb>();
        var row = await saved.Set<OutboxMessage>().SingleAsync(message => message.Id == eventId);
        Assert.Equal("listing-7", row.OrderingKey);
    }

    [Fact]
    public void Unique_violation_uses_provider_error_codes()
    {
        var detector = new ProviderUniqueViolationDetector();
        Assert.True(detector.IsUniqueViolation(new DbUpdateException("update", new PostgresException { SqlState = "23505" })));
        Assert.False(detector.IsUniqueViolation(new PostgresException { SqlState = "23503" }));
        Assert.True(detector.IsUniqueViolation(new SqlException { Number = 2627 }));
        Assert.True(detector.IsUniqueViolation(new SqlException { Number = 2601 }));
        Assert.False(detector.IsUniqueViolation(new SqlException { Number = 547 }));
        Assert.False(detector.IsUniqueViolation(new Exception("Violation of PRIMARY KEY constraint")));
    }

    private static async Task<Guid> SaveProcessedAsync(Fixture fixture, Guid id)
    {
        await using var scope = fixture.Provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OutboxTestDb>();
        var when = DateTime.UtcNow.AddDays(-30);
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = id,
            EventType = "old",
            RoutingKey = "old",
            Payload = "{}",
            OccurredAtUtc = when,
            ProcessedAtUtc = when,
            NextAttemptAtUtc = when
        });
        await db.SaveChangesAsync();
        return id;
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

        public static Task<Fixture> CreateAsync() => CreateAsync(false, null, null, null);

        public static async Task<Fixture> CreateAsync(
            bool retryTimeouts = false,
            DbCommandInterceptor? interceptor = null,
            int? leaseSeconds = null,
            int? retentionIntervalMinutes = null)
        {
            var connection = new SqliteConnection($"Data Source=file:outbox-{Guid.NewGuid():N}?mode=memory&cache=shared");
            await connection.OpenAsync();
            var publisher = new RecordingPublisher();
            var settings = new Dictionary<string, string?>
            {
                ["DomainEvents:DispatchMode"] = "BeforeCommit",
                ["Outbox:MaxAttempts"] = "3"
            };
            if (leaseSeconds is int lease)
                settings["Outbox:LeaseSeconds"] = lease.ToString();
            if (retentionIntervalMinutes is int retention)
                settings["Outbox:RetentionIntervalMinutes"] = retention.ToString();

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(settings)
                .Build();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<OutboxTestDb>(options =>
            {
                if (retryTimeouts)
                {
                    options.UseSqlite(connection, sqlite =>
                        sqlite.ExecutionStrategy(dependencies => new TimeoutRetryStrategy(dependencies)));
                }
                else
                {
                    options.UseSqlite(connection);
                }

                if (interceptor is not null)
                    options.AddInterceptors(interceptor);
            });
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
        public Func<CancellationToken, Task>? BeforeReturn { get; set; }

        public async Task PublishAsync<T>(T message, string queueName, PublishOptions? options = null, CancellationToken cancellationToken = default)
        {
            Payloads.Add(message?.ToString() ?? string.Empty);
            RoutingKeys.Add(options?.RoutingKey ?? queueName);
            Exchanges.Add(options?.Exchange);
            if (BeforeReturn is not null)
                await BeforeReturn(cancellationToken);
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

internal sealed class TimeoutRetryStrategy(ExecutionStrategyDependencies dependencies)
    : ExecutionStrategy(dependencies, 1, TimeSpan.Zero)
{
    protected override bool ShouldRetryOn(Exception exception) => exception is TimeoutException;
}

internal sealed class ClaimCounter : DbCommandInterceptor
{
    public int Claims { get; private set; }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Note(command);
        return base.ReaderExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Note(command);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result)
    {
        Note(command);
        return base.NonQueryExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Note(command);
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    private void Note(DbCommand command)
    {
        if (command.CommandText.Contains("kootam-outbox-claim", StringComparison.Ordinal))
            Claims++;
    }
}

internal sealed class PostgresException : Exception
{
    public string? SqlState { get; init; }
}

internal sealed class SqlException : Exception
{
    public int Number { get; init; }
}

internal sealed class OrderedEvent(string key) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; } = DateTime.UtcNow;
    public string? OrderingKey => key;
}
