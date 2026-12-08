using System.Text.Json;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Infrastructure;
using ClaimsPlatform.Api.Outbox;
using Confluent.Kafka;

namespace ClaimsPlatform.Api.Insights;

// Reads claims.events and applies each event to the read tables. The offset is committed only after the
// read-table transaction, so a crash in between redelivers the event, and ProcessedEvent skips it.
public sealed class InsightsConsumerService(IServiceScopeFactory scopes, KafkaOptions options, ILogger<InsightsConsumerService> logger)
    : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    // Consume() blocks, so the loop runs on its own thread instead of holding up startup.
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Factory.StartNew(() => RunAsync(stoppingToken), stoppingToken, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();

    private async Task RunAsync(CancellationToken ct)
    {
        // The topic may not exist yet (the publisher creates it on first use), so make sure it does before subscribing.
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await OutboxSetup.EnsureTopicAsync(options, logger);
                break;
            }
            catch (KafkaException ex)
            {
                logger.LogWarning("Insights consumer can't reach Kafka ({Error}); will retry", ex.Error.Code);
                await DelayAsync(ct);
            }
        }

        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = options.BootstrapServers,
            GroupId = options.ConsumerGroup,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        }).Build();
        consumer.Subscribe(options.Topic);

        try
        {
            while (!ct.IsCancellationRequested)
            {
                ConsumeResult<string, string>? result;
                try
                {
                    result = consumer.Consume(ct);
                }
                catch (ConsumeException ex)
                {
                    logger.LogWarning("Insights consumer error ({Error}); will retry", ex.Error.Code);
                    await DelayAsync(ct);
                    continue;
                }

                if (result?.Message is null)
                {
                    continue;
                }

                if (!await HandleAsync(result, ct))
                {
                    // Not applied (database unavailable): go back to this message and try again.
                    consumer.Seek(result.TopicPartitionOffset);
                    await DelayAsync(ct);
                    continue;
                }

                consumer.Commit(result);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            consumer.Close();
        }
    }

    // Returns true when the message is done with (applied, a duplicate, or unreadable and skipped).
    private async Task<bool> HandleAsync(ConsumeResult<string, string> result, CancellationToken ct)
    {
        ClaimEvent? e;
        try
        {
            e = JsonSerializer.Deserialize<ClaimEvent>(result.Message.Value, AppDbContext.EventJson);
        }
        catch (JsonException ex)
        {
            e = null;
            logger.LogError(ex, "Skipping unreadable message at {Offset}", result.TopicPartitionOffset);
        }
        if (e?.Claim is null)
        {
            return true;
        }
        if (e.Version != ClaimEvent.CurrentVersion)
        {
            logger.LogError("Skipping event {EventId} with unsupported version {Version}", e.EventId, e.Version);
            return true;
        }

        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<InsightsProjector>().ApplyAsync(e, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Applying event {EventId} ({EventType}) failed; will retry", e.EventId, e.EventType);
            return false;
        }
    }

    private static async Task DelayAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(RetryDelay, ct);
        }
        catch (OperationCanceledException)
        {
        }
    }
}

public static class InsightsSetup
{
    public static IServiceCollection AddInsights(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<InsightsProjector>();
        var options = configuration.GetSection(KafkaOptions.Section).Get<KafkaOptions>() ?? new KafkaOptions();
        if (options.Enabled && options.ConsumerEnabled)
        {
            services.AddHostedService<InsightsConsumerService>();
        }
        return services;
    }
}
