using Kootam.MessageBroker.Abstractions.Contracts;
using Kootam.MessageBroker.Abstractions.Exceptions;
using Kootam.MessageBroker.Abstractions.Models;
using Kootam.MessageBroker.RabbitMQ.Connection;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Kootam.MessageBroker.RabbitMQ.Subscriber;

public sealed class RabbitMqSubscriber : IMessageSubscriber
{
    private readonly RabbitMqConnection _connection;
    private readonly IMessageSerializer _serializer;
    private readonly ILogger<RabbitMqSubscriber> _logger;

    public RabbitMqSubscriber(
        RabbitMqConnection connection,
        IMessageSerializer serializer,
        ILogger<RabbitMqSubscriber> logger)
    {
        _connection = connection;
        _serializer = serializer;
        _logger = logger;
    }

    public async Task SubscribeAsync<T>(
        string queueName,
        Func<MessageContext<T>, Task> handler,
        SubscribeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var opts = options ?? new SubscribeOptions();
        var dlx = queueName + ".dlx";
        var dlq = queueName + ".dlq";

        try
        {
            var channel = await _connection.CreateChannelAsync(cancellationToken);
            try
            {
                await channel.ExchangeDeclareAsync(dlx, ExchangeType.Direct, durable: true, cancellationToken: cancellationToken);
                await channel.QueueDeclareAsync(dlq, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
                await channel.QueueBindAsync(dlq, dlx, dlq, cancellationToken: cancellationToken);
                await DeclareRetryQueuesAsync(channel, queueName, opts.RetryDelaysSeconds, cancellationToken);

                await channel.BasicQosAsync(0, opts.PrefetchCount, false, cancellationToken);
                await channel.QueueDeclareAsync(
                    queue: queueName,
                    durable: opts.Durable,
                    exclusive: opts.Exclusive,
                    autoDelete: opts.AutoDelete,
                    arguments: new Dictionary<string, object?>
                    {
                        ["x-dead-letter-exchange"] = dlx,
                        ["x-dead-letter-routing-key"] = dlq
                    },
                    cancellationToken: cancellationToken);

                if (!string.IsNullOrWhiteSpace(opts.Exchange))
                {
                    await channel.ExchangeDeclareAsync(opts.Exchange, opts.ExchangeType, durable: true, cancellationToken: cancellationToken);
                    await channel.QueueBindAsync(queueName, opts.Exchange, opts.RoutingKey, cancellationToken: cancellationToken);
                }

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    var messageId = delivery.BasicProperties.MessageId ?? "unknown";
                    try
                    {
                        var envelope = _serializer.Deserialize<MessageEnvelope<T>>(delivery.Body.ToArray());
                        if (envelope is null)
                        {
                            _logger.LogWarning("Received null envelope on queue '{Queue}'. MessageId={Id}", queueName, messageId);
                            await DeadLetterAsync(channel, dlx, dlq, delivery, "null envelope", cancellationToken);
                            return;
                        }

                        var context = new MessageContext<T>
                        {
                            Message = envelope.Payload,
                            Metadata = envelope.Metadata,
                            CancellationToken = cancellationToken
                        };

                        using (_logger.BeginScope(new Dictionary<string, object>
                        {
                            ["CorrelationId"] = envelope.Metadata.CorrelationId ?? string.Empty
                        }))
                        {
                            await handler(context);
                        }

                        if (!opts.AutoAck)
                            await channel.BasicAckAsync(delivery.DeliveryTag, false, cancellationToken);

                        _logger.LogDebug("Processed message {Id} from queue '{Queue}'.", messageId, queueName);
                    }
                    catch (Exception exception)
                    {
                        _logger.LogError(exception, "Error processing message {Id} from queue '{Queue}'.", messageId, queueName);
                        if (opts.AutoAck)
                            return;

                        var attempt = DeliveryDisposition.ReadAttempt(delivery.BasicProperties.Headers);
                        if (DeliveryDisposition.ShouldDeadLetter(attempt, opts.MaxDeliveryAttempts))
                        {
                            await DeadLetterAsync(channel, dlx, dlq, delivery, exception.Message, cancellationToken);
                            return;
                        }

                        var nextAttempt = attempt + 1;
                        var delay = DeliveryDisposition.DelayForAttempt(nextAttempt, opts.RetryDelaysSeconds);
                        await RepublishAsync(
                            channel,
                            DeliveryDisposition.RetryQueueName(queueName, delay),
                            delivery,
                            nextAttempt,
                            cancellationToken);
                    }
                };

                var tags = new List<string>();
                var consumers = Math.Max(1, opts.ConsumerCount);
                for (var index = 0; index < consumers; index++)
                {
                    tags.Add(await channel.BasicConsumeAsync(queueName, opts.AutoAck, consumer, cancellationToken));
                }

                _logger.LogInformation("Subscribed to queue '{Queue}' with {Consumers} consumer(s).", queueName, consumers);
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    foreach (var tag in tags)
                        await channel.BasicCancelAsync(tag);
                }
            }
            finally
            {
                await channel.CloseAsync(CancellationToken.None);
                await channel.DisposeAsync();
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new MessageSubscribeException(queueName, exception);
        }
    }

    private static async Task DeclareRetryQueuesAsync(
        IChannel channel,
        string queueName,
        IReadOnlyList<int>? delaysSeconds,
        CancellationToken cancellationToken)
    {
        if (delaysSeconds is null)
            return;

        var declared = new HashSet<int>();
        foreach (var seconds in delaysSeconds)
        {
            if (seconds <= 0 || !declared.Add(seconds))
                continue;

            var retryQueue = DeliveryDisposition.RetryQueueName(queueName, TimeSpan.FromSeconds(seconds));
            await channel.QueueDeclareAsync(
                queue: retryQueue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: new Dictionary<string, object?>
                {
                    ["x-message-ttl"] = seconds * 1000,
                    ["x-dead-letter-exchange"] = "",
                    ["x-dead-letter-routing-key"] = queueName
                },
                cancellationToken: cancellationToken);
        }
    }

    private static async Task RepublishAsync(
        IChannel channel,
        string queueName,
        BasicDeliverEventArgs delivery,
        int nextAttempt,
        CancellationToken cancellationToken)
    {
        var properties = CopyProperties(delivery.BasicProperties);
        properties.Headers ??= new Dictionary<string, object?>();
        properties.Headers[DeliveryDisposition.RetryHeader] = nextAttempt;
        await channel.BasicPublishAsync(string.Empty, queueName, false, properties, delivery.Body, cancellationToken);
        await channel.BasicAckAsync(delivery.DeliveryTag, false, cancellationToken);
    }

    private static async Task DeadLetterAsync(
        IChannel channel,
        string deadLetterExchange,
        string deadLetterQueue,
        BasicDeliverEventArgs delivery,
        string error,
        CancellationToken cancellationToken)
    {
        var properties = CopyProperties(delivery.BasicProperties);
        properties.Headers ??= new Dictionary<string, object?>();
        properties.Headers[DeliveryDisposition.ErrorHeader] = error;
        await channel.BasicPublishAsync(deadLetterExchange, deadLetterQueue, false, properties, delivery.Body, cancellationToken);
        await channel.BasicAckAsync(delivery.DeliveryTag, false, cancellationToken);
    }

    private static BasicProperties CopyProperties(IReadOnlyBasicProperties source)
    {
        var headers = new Dictionary<string, object?>();
        if (source.Headers is not null)
        {
            foreach (var header in source.Headers)
                headers[header.Key] = header.Value;
        }

        return new BasicProperties
        {
            Persistent = source.Persistent,
            MessageId = source.MessageId,
            CorrelationId = source.CorrelationId,
            ContentType = source.ContentType,
            Headers = headers
        };
    }
}
