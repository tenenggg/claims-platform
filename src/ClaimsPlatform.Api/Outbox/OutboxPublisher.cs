using ClaimsPlatform.Api.Infrastructure;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Outbox;

public sealed class KafkaOptions
{
    public const string Section = "Kafka";

    // Switches on everything that talks to Kafka: the outbox publisher and the Insights consumer.
    public bool Enabled { get; init; }

    // Runs the background loop that publishes the outbox. Tests switch it off to publish on demand.
    public bool PublisherEnabled { get; init; } = true;

    // Runs the Insights consumer that keeps the dashboard read tables up to date.
    public bool ConsumerEnabled { get; init; } = true;
    public string ConsumerGroup { get; init; } = "insights";

    public string BootstrapServers { get; init; } = "localhost:9092";
    public string Topic { get; init; } = "claims.events";
    public int Partitions { get; init; } = 3;
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);
    public int BatchSize { get; init; } = 100;
    public int MaxAttempts { get; init; } = 5;
    public int MessageTimeoutMs { get; init; } = 10_000;
}

// Publishes unpublished outbox rows in the order they were written, keyed by claim id so each claim's events
// stay in order on one partition. Delivery is at least once: a crash after publishing but before saving
// publishes the row again, so consumers must ignore event ids they've already processed.
public sealed class OutboxPublisher(
    IServiceScopeFactory scopes,
    IProducer<string, string> producer,
    KafkaOptions options,
    TimeProvider clock,
    ILogger<OutboxPublisher> logger)
{
    private bool _topicReady;

    public async Task<int> PublishPendingAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var pending = await db.OutboxMessages
            .Where(m => m.PublishedAt == null && m.Attempts < options.MaxAttempts)
            .OrderBy(m => m.OccurredAt).ThenBy(m => m.Id)
            .Take(options.BatchSize)
            .ToListAsync(ct);
        if (pending.Count == 0 || !await EnsureTopicAsync())
        {
            return 0;
        }

        var published = 0;
        foreach (var message in pending)
        {
            try
            {
                await producer.ProduceAsync(options.Topic, new Message<string, string>
                {
                    Key = message.Key,
                    Value = message.Payload,
                    Headers = new Headers { { "eventType", System.Text.Encoding.UTF8.GetBytes(message.Type) } },
                }, ct);
                message.MarkPublished(clock.GetUtcNow());
                published++;
            }
            catch (KafkaException ex) when (IsTransient(ex.Error.Code))
            {
                // Kafka is unreachable or busy: not the message's fault, so it doesn't use up an attempt.
                message.RecordTransientFailure(ex.Message);
                logger.LogWarning("Kafka unavailable ({Error}); {Count} outbox messages waiting", ex.Error.Code, pending.Count - published);
                break;
            }
            catch (KafkaException ex)
            {
                message.RecordFailure(ex.Message);
                if (message.Attempts >= options.MaxAttempts)
                {
                    logger.LogError(ex, "Giving up on outbox message {EventId} ({EventType}) after {Attempts} attempts",
                        message.Id, message.Type, message.Attempts);
                }
                else
                {
                    logger.LogWarning(ex, "Publishing outbox message {EventId} failed; will retry", message.Id);
                }

                // Stop here: publishing later rows now could put a claim's events out of order.
                break;
            }
        }

        await db.SaveChangesAsync(ct);
        return published;
    }

    // Errors caused by the broker or network rather than by the message. These are retried without limit;
    // only other errors count toward MaxAttempts, after which the message is logged and skipped.
    public static bool IsTransient(ErrorCode code) => code is
        ErrorCode.Local_Transport or ErrorCode.Local_AllBrokersDown or ErrorCode.Local_MsgTimedOut or
        ErrorCode.Local_TimedOut or ErrorCode.RequestTimedOut or ErrorCode.NetworkException or
        ErrorCode.LeaderNotAvailable or ErrorCode.NotLeaderForPartition or ErrorCode.NotEnoughReplicas or
        ErrorCode.NotEnoughReplicasAfterAppend or ErrorCode.Local_UnknownTopic or ErrorCode.UnknownTopicOrPart;

    private async Task<bool> EnsureTopicAsync()
    {
        if (_topicReady)
        {
            return true;
        }

        try
        {
            await OutboxSetup.EnsureTopicAsync(options, logger);
            _topicReady = true;
        }
        catch (KafkaException ex)
        {
            logger.LogWarning("Can't reach Kafka to create topic {Topic} ({Error}); will retry", options.Topic, ex.Error.Code);
        }
        return _topicReady;
    }
}

public sealed class OutboxPublisherService(OutboxPublisher publisher, KafkaOptions options, ILogger<OutboxPublisherService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await publisher.PublishPendingAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Outbox publishing loop failed; retrying");
            }

            try
            {
                await Task.Delay(options.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}

public static class OutboxSetup
{
    public static IServiceCollection AddOutboxPublishing(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(KafkaOptions.Section).Get<KafkaOptions>() ?? new KafkaOptions();
        services.AddSingleton(options);
        if (!options.Enabled)
        {
            return services;
        }

        services.AddSingleton<IProducer<string, string>>(_ => new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = options.BootstrapServers,
            EnableIdempotence = true,
            Acks = Acks.All,
            MessageTimeoutMs = options.MessageTimeoutMs,
        }).Build());
        services.AddSingleton<OutboxPublisher>();
        if (options.PublisherEnabled)
        {
            services.AddHostedService<OutboxPublisherService>();
        }

        return services;
    }

    // Creates the topic if it doesn't exist (automatic topic creation is off in docker-compose.yml).
    public static async Task EnsureTopicAsync(KafkaOptions options, ILogger logger)
    {
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = options.BootstrapServers }).Build();
        try
        {
            await admin.CreateTopicsAsync(
                [new TopicSpecification { Name = options.Topic, NumPartitions = options.Partitions, ReplicationFactor = 1 }],
                new CreateTopicsOptions { RequestTimeout = TimeSpan.FromMilliseconds(options.MessageTimeoutMs) });
            logger.LogInformation("Created Kafka topic {Topic}", options.Topic);
        }
        catch (CreateTopicsException ex) when (ex.Results.All(r => r.Error.Code == ErrorCode.TopicAlreadyExists))
        {
        }
    }
}
