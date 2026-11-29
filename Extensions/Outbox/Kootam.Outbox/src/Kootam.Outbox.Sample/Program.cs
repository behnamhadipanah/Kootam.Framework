using Kootam.Framework.Domain.Entities;
using Kootam.Framework.Domain.Events;
using Kootam.Framework.Infrastructure.Events;
using Kootam.Framework.Infrastructure.Persistence.DbContexts;
using Kootam.MessageBroker.Abstractions.Contracts;
using Kootam.MessageBroker.Abstractions.Models;
using Kootam.Outbox;
using Kootam.Outbox.DependencyInjection;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDbContext<SampleDb>(options => options.UseSqlite("Data Source=outbox-sample.db"));
builder.Services.AddDomainEvents(builder.Configuration);
builder.Services.AddOutbox<SampleDb>(builder.Configuration);
builder.Services.AddScoped<IDomainEventHandler<ListingPublished>, ListingPublishedHandler>();
builder.Services.AddSingleton<IMessagePublisher, LoggingPublisher>();
builder.Services.AddHostedService<SampleSeed>();

var host = builder.Build();
await using (var scope = host.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SampleDb>();
    await db.Database.EnsureCreatedAsync();
}

await host.RunAsync();

public sealed record ListingPublished(Guid ListingId) : IDomainEvent;

public sealed record ListingPublishedIntegration(Guid EventId, DateTime OccurredAtUtc, Guid ListingId) : IIntegrationEvent;

public sealed class Listing : AggregateRoot<long>
{
    public Guid ListingId { get; private set; }

    public void Publish(Guid listingId) => Apply(new ListingPublished(listingId));

    private void On(ListingPublished domainEvent) => ListingId = domainEvent.ListingId;
}

public sealed class ListingPublishedHandler(IOutbox outbox) : IDomainEventHandler<ListingPublished>
{
    public Task Handle(ListingPublished domainEvent, CancellationToken cancellationToken)
    {
        outbox.Add(
            new ListingPublishedIntegration(domainEvent.ListingId, DateTime.UtcNow, domainEvent.ListingId),
            "listing.published");
        return Task.CompletedTask;
    }
}

public sealed class SampleDb(DbContextOptions<SampleDb> options, IDomainEventDispatcher? dispatcher = null)
    : BaseCommandDbContext<SampleDb>(options, dispatcher)
{
    public DbSet<Listing> Listings => Set<Listing>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Listing>();
        modelBuilder.ApplyOutbox();
    }
}

public sealed class SampleSeed(IServiceScopeFactory scopeFactory, ILogger<SampleSeed> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SampleDb>();
        if (await db.Listings.AnyAsync(stoppingToken))
            return;

        var listing = new Listing();
        listing.Publish(Guid.NewGuid());
        db.Listings.Add(listing);
        await db.SaveChangesAsync(stoppingToken);
        logger.LogInformation("Seeded a listing. The outbox publisher will log listing.published.");
    }
}

public sealed class LoggingPublisher(ILogger<LoggingPublisher> logger) : IMessagePublisher
{
    public Task PublishAsync<T>(T message, string queueName, PublishOptions? options = null, CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "Published {RoutingKey} to exchange {Exchange}. Payload: {Payload}",
            options?.RoutingKey ?? queueName,
            options?.Exchange,
            message);
        return Task.CompletedTask;
    }

    public Task PublishAsync<T>(MessageEnvelope<T> envelope, string queueName, PublishOptions? options = null, CancellationToken cancellationToken = default)
        => PublishAsync(envelope.Payload, queueName, options, cancellationToken);
}
