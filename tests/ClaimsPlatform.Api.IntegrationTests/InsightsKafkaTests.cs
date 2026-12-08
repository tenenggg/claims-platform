using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Insights;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

// End to end: claim changes made through the API reach the dashboards through the outbox, Kafka and the
// Insights consumer. Uses its own topic and consumer group.
[Collection(ApiCollection.Name)]
public sealed class InsightsKafkaTests(PostgresFixture postgres, KafkaFixture kafka) : IClassFixture<KafkaFixture>
{
    [Fact]
    public async Task Claim_changes_made_through_the_api_show_up_on_the_dashboards()
    {
        // The publisher sends every unpublished outbox row in the shared database, including other tests' events,
        // which would move the dashboards while this test measures them. Only this test's own events should flow.
        await using (var db = postgres.NewDbContext())
        {
            await db.OutboxMessages.Where(m => m.PublishedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.PublishedAt, DateTimeOffset.UtcNow));
        }

        var suffix = Guid.NewGuid().ToString("N");
        await using var api = new ApiFactory(postgres.ConnectionString, new Dictionary<string, string?>
        {
            ["Kafka:Enabled"] = "true",
            ["Kafka:BootstrapServers"] = kafka.BootstrapServers,
            ["Kafka:Topic"] = $"claims.events.test-{suffix}",
            ["Kafka:ConsumerGroup"] = $"insights-test-{suffix}",
            ["Kafka:PollInterval"] = "00:00:00.200",
        });
        using var manager = await api.ClientForAsync(SeedData.Users.ManagerOne);
        using var claimant = await api.ClientForAsync(SeedData.Users.ClaimantTwo);
        using var officer = await api.ClientForAsync(SeedData.Users.OfficerD1);
        var before = await ApprovedAsync(manager);
        var exposureBefore = await ApprovedExposureAsync(manager);

        var id = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-D");
        await officer.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 75m });

        await EventuallyAsync(async () => await ApprovedAsync(manager) == before + 1);
        (await ApprovedExposureAsync(manager)).ShouldBe((exposureBefore.Count + 1, exposureBefore.Reserve + 75m));
    }

    private static async Task<int> ApprovedAsync(HttpClient manager)
    {
        var workload = await (await manager.GetAsync("/api/insights/workload?market=MKT-D")).ReadAsync<List<MarketWorkloadView>>();
        return workload.Single().Officers.Single(o => o.Officer.Id == SeedData.Users.OfficerD1).OpenByStatus.GetValueOrDefault(ClaimStatus.Approved);
    }

    private static async Task<(int Count, decimal Reserve)> ApprovedExposureAsync(HttpClient manager)
    {
        var exposure = await (await manager.GetAsync("/api/insights/exposure?market=MKT-D")).ReadAsync<ExposureView>();
        var rows = exposure.Items.Where(x => x.Status == ClaimStatus.Approved).ToList();
        return (rows.Sum(x => x.ClaimCount), rows.Sum(x => x.ReserveTotal));
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }
            await Task.Delay(250);
        }
        (await condition()).ShouldBeTrue("the dashboards did not catch up within 30 seconds");
    }
}
