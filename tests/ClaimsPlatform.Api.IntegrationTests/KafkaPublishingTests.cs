using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Infrastructure;
using ClaimsPlatform.Api.Outbox;
using ClaimsPlatform.Api.Reference;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Testcontainers.Kafka;

namespace ClaimsPlatform.Api.IntegrationTests;

public sealed class KafkaFixture : IAsyncLifetime
{
    private readonly KafkaContainer _container = new KafkaBuilder("apache/kafka:4.2.0").Build();

    public string BootstrapServers => _container.GetBootstrapAddress();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

// Publishing from the outbox to a real Kafka broker. Each test uses its own topic.
[Collection(ApiCollection.Name)]
public sealed class KafkaPublishingTests(PostgresFixture postgres, KafkaFixture kafka) : IClassFixture<KafkaFixture>
{
    [Fact]
    public async Task Pending_events_are_published_keyed_by_claim_in_order_and_marked_published()
    {
        var topic = $"claims.events.test-{Guid.NewGuid():N}";
        await using var api = Api(topic, publisherLoop: false);
        using var claimant = await api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await api.ClientForAsync(SeedData.Users.OfficerB1);
        var id = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-B");
        await officer.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 50m });

        var publisher = api.Services.GetRequiredService<OutboxPublisher>();
        while (await publisher.PublishPendingAsync(CancellationToken.None) > 0)
        {
        }

        var messages = Consume(topic, until: m => m.Count(x => x.Message.Key == id.ToString()) == 3);
        var mine = messages.Where(m => m.Message.Key == id.ToString()).ToList();
        mine.Select(m => EventType(m)).ShouldBe([ClaimEventTypes.ClaimSubmitted, ClaimEventTypes.ClaimAssigned, ClaimEventTypes.ClaimApproved]);
        mine.Select(m => m.Partition.Value).Distinct().Count().ShouldBe(1);
        var approved = JsonSerializer.Deserialize<ClaimEvent>(mine[2].Message.Value, AppDbContext.EventJson)!;
        approved.ClaimId.ShouldBe(id);
        approved.Claim.Status.ShouldBe(ClaimStatus.Approved);

        await using var db = postgres.NewDbContext();
        (await db.OutboxMessages.Where(m => m.Key == id.ToString()).AllAsync(m => m.PublishedAt != null)).ShouldBeTrue();
    }

    [Fact]
    public async Task When_kafka_is_unreachable_events_wait_without_using_up_attempts()
    {
        await using var api = Api("claims.events.unreachable", publisherLoop: false, bootstrap: $"127.0.0.1:{UnusedPort()}");
        using var claimant = await api.ClientForAsync(SeedData.Users.ClaimantOne);
        var claim = await (await claimant.SubmitAsync(TestApi.MotorClaim("MKT-B"))).ReadAsync<ClaimantClaimView>();
        claim.Status.ShouldBe(ClaimStatus.Submitted); // the API keeps working without Kafka

        var publisher = api.Services.GetRequiredService<OutboxPublisher>();
        (await publisher.PublishPendingAsync(CancellationToken.None)).ShouldBe(0);
        (await publisher.PublishPendingAsync(CancellationToken.None)).ShouldBe(0);

        await using var db = postgres.NewDbContext();
        var row = await db.OutboxMessages.SingleAsync(m => m.Key == claim.Id.ToString());
        row.PublishedAt.ShouldBeNull();
        row.Attempts.ShouldBe(0);
    }

    [Fact]
    public async Task Background_publisher_delivers_a_new_claims_event()
    {
        var topic = $"claims.events.test-{Guid.NewGuid():N}";
        await using var api = Api(topic, publisherLoop: true);
        using var claimant = await api.ClientForAsync(SeedData.Users.ClaimantTwo);

        var claim = await (await claimant.SubmitAsync(TestApi.MotorClaim("MKT-F"))).ReadAsync<ClaimantClaimView>();

        var messages = Consume(topic, until: m => m.Any(x => x.Message.Key == claim.Id.ToString()));
        EventType(messages.First(m => m.Message.Key == claim.Id.ToString())).ShouldBe(ClaimEventTypes.ClaimSubmitted);
    }

    private ApiFactory Api(string topic, bool publisherLoop, string? bootstrap = null) =>
        new(postgres.ConnectionString, new Dictionary<string, string?>
        {
            ["Kafka:Enabled"] = "true",
            ["Kafka:PublisherEnabled"] = publisherLoop.ToString(),
            ["Kafka:BootstrapServers"] = bootstrap ?? kafka.BootstrapServers,
            ["Kafka:Topic"] = topic,
            ["Kafka:PollInterval"] = "00:00:00.200",
            ["Kafka:MessageTimeoutMs"] = "2000",
        });

    private List<ConsumeResult<string, string>> Consume(string topic, Func<List<ConsumeResult<string, string>>, bool> until)
    {
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = kafka.BootstrapServers,
            GroupId = $"test-{Guid.NewGuid():N}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build();
        consumer.Subscribe(topic);

        var received = new List<ConsumeResult<string, string>>();
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!until(received) && DateTime.UtcNow < deadline)
        {
            try
            {
                if (consumer.Consume(TimeSpan.FromMilliseconds(500)) is { } result)
                {
                    received.Add(result);
                }
            }
            catch (ConsumeException ex) when (ex.Error.Code == ErrorCode.UnknownTopicOrPart)
            {
                // The publisher creates the topic on first use; keep polling until it exists.
            }
        }
        consumer.Close();
        until(received).ShouldBeTrue($"expected messages did not arrive on {topic} within 30 seconds");
        return received;
    }

    private static string EventType(ConsumeResult<string, string> m) =>
        System.Text.Encoding.UTF8.GetString(m.Message.Headers.GetLastBytes("eventType"));

    private static int UnusedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
