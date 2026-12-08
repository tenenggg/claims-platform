using System.Diagnostics;
using System.Net;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Insights;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

// Tests written to break the weakest spots found in a review: races, missing validation, authorization gaps,
// event loss and N+1 queries. Each test names the spot it attacks.
[Collection(ApiCollection.Name)]
public sealed class WeakSpotTests(PostgresFixture postgres)
{
    private ApiFactory Api => postgres.Api;
    private static readonly DateTimeOffset Day = new(2025, 6, 2, 9, 0, 0, TimeSpan.Zero);

    // 1. Race: two events that change the same insights row at the same time must both be counted.
    [Fact]
    public async Task Projector_counts_concurrent_events_on_an_existing_row()
    {
        for (var round = 0; round < 10; round++)
        {
            var market = FakeMarket();
            await ApplyAsync(SubmittedEvent(market, 100m));

            await Task.WhenAll(ApplyAsync(SubmittedEvent(market, 100m)), ApplyAsync(SubmittedEvent(market, 100m)));

            (await ExposureAsync(market, ClaimStatus.Submitted)).ShouldBe((3, 300m), $"round {round}");
        }
    }

    // 2. Event loss: two events that both create a new insights row at the same time must both be counted,
    // not have one treated as a duplicate and dropped.
    [Fact]
    public async Task Projector_counts_concurrent_events_that_create_the_same_new_row()
    {
        for (var round = 0; round < 10; round++)
        {
            var market = FakeMarket();
            var (first, second) = (SubmittedEvent(market, 100m), SubmittedEvent(market, 50m));

            var results = await Task.WhenAll(ApplyAsync(first), ApplyAsync(second));

            results.ShouldAllBe(applied => applied, $"round {round}: an event was reported as a duplicate");
            (await ExposureAsync(market, ClaimStatus.Submitted)).ShouldBe((2, 150m), $"round {round}");
        }
    }

    // 3. Validation: a reserve too large for the database column must be a 400, not a 500.
    [Fact]
    public async Task Reserve_beyond_the_column_range_is_a_400()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerC1);
        var id = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-C");

        var response = await officer.PostJsonAsync($"/api/claims/{id}/reserve", new { amount = 99_999_999_999_999_999m, reason = "Huge" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ErrorFieldsAsync()).ShouldContain("amount");
    }

    // 4. Validation: free-text fields on a claim must have length limits.
    [Theory]
    [InlineData("Location")]
    [InlineData("PolicyNumber")]
    [InlineData("VehicleRegistration")]
    [InlineData("PropertyAddress")]
    public async Task Overlong_claim_fields_are_a_400(string field)
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        var tooLong = new string('x', 5000);
        var motor = TestApi.MotorClaim("MKT-A");
        var request = field switch
        {
            "Location" => motor with { Location = tooLong },
            "PolicyNumber" => motor with { PolicyNumber = tooLong },
            "VehicleRegistration" => motor with { VehicleRegistration = tooLong },
            _ => motor with { Line = ClaimLine.Property, IncidentType = IncidentType.Fire, VehicleRegistration = null, PropertyAddress = tooLong },
        };

        var response = await claimant.SubmitAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ErrorFieldsAsync()).ShouldContain(field);
    }

    // 5. Validation: a huge page number must not overflow the offset and fail with a 500.
    [Theory]
    [InlineData(2147483647, 100)]
    [InlineData(50000000, 100)]
    public async Task Huge_page_numbers_return_an_empty_page(int page, int pageSize)
    {
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);

        var response = await manager.GetAsync($"/api/claims?page={page}&pageSize={pageSize}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadAsync<PagedResult<StaffClaimSummary>>()).Items.ShouldBeEmpty();
    }

    // 6. Race: many concurrent submits with one idempotency key create exactly one claim and one event.
    [Fact]
    public async Task Concurrent_submits_with_one_key_create_one_claim()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantTwo);
        var key = Guid.NewGuid();
        var request = TestApi.MotorClaim("MKT-E", 777m);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => claimant.SubmitAsync(request, key)));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created || r.StatusCode == HttpStatusCode.OK);
        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        var ids = new HashSet<Guid>();
        foreach (var r in responses) ids.Add((await r.ReadAsync<ClaimantClaimView>()).Id);
        var id = ids.ShouldHaveSingleItem();
        await using var db = postgres.NewDbContext();
        (await db.Claims.CountAsync(c => c.IdempotencyKey == key)).ShouldBe(1);
        (await db.OutboxMessages.CountAsync(m => m.Key == id.ToString())).ShouldBe(1);
    }

    // 7. Race: approve and reject at the same moment. One wins, the other gets 409, and the claim, its reserve
    // changes and its events all agree with the winner.
    [Fact]
    public async Task Concurrent_approve_and_reject_have_one_consistent_winner()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officerA = await Api.ClientForAsync(SeedData.Users.OfficerD1);
        using var officerB = await Api.ClientForAsync(SeedData.Users.OfficerD1);
        for (var round = 0; round < 5; round++)
        {
            var id = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officerA, "MKT-D", 1000m);

            var responses = await Task.WhenAll(
                officerA.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 900m }),
                officerB.PostJsonAsync($"/api/claims/{id}/reject", new { reasonCode = "NotCovered", note = "Race" }));

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1, $"round {round}");
            responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(1, $"round {round}");
            var approved = responses[0].StatusCode == HttpStatusCode.OK;
            await using var db = postgres.NewDbContext();
            var claim = await db.Claims.Include(c => c.ReserveChanges).SingleAsync(c => c.Id == id);
            claim.Status.ShouldBe(approved ? ClaimStatus.Approved : ClaimStatus.Rejected);
            claim.CurrentReserve.ShouldBe(approved ? 900m : 0m);
            claim.ReserveChanges.Count.ShouldBe(1);
            var types = await db.OutboxMessages.Where(m => m.Key == id.ToString()).OrderBy(m => m.OccurredAt).Select(m => m.Type).ToListAsync();
            types.ShouldBe([ClaimEventTypes.ClaimSubmitted, ClaimEventTypes.ClaimAssigned,
                approved ? ClaimEventTypes.ClaimApproved : ClaimEventTypes.ClaimRejected]);
        }
    }

    // 8. Authorization: every action, tried by everyone who must not do it, is refused and changes nothing.
    [Fact]
    public async Task Every_action_refuses_callers_who_may_not_do_it()
    {
        using var owner = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var assigned = await Api.ClientForAsync(SeedData.Users.OfficerA1);
        var id = await ClaimActionTests.SubmitAndPickUpAsync(owner, assigned, "MKT-A", 1000m);
        var submitted = (await (await owner.SubmitAsync(TestApi.MotorClaim("MKT-A"))).ReadAsync<ClaimantClaimView>()).Id;

        var otherClaimant = await Api.ClientForAsync(SeedData.Users.ClaimantTwo);
        var sameMarketOfficer = await Api.ClientForAsync(SeedData.Users.OfficerA2);
        var otherMarketOfficer = await Api.ClientForAsync(SeedData.Users.OfficerB1);
        var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);

        var officerActions = new (string Path, object? Body)[]
        {
            ("info-requests", new { message = "x" }),
            ("reserve", new { amount = 10m, reason = "x" }),
            ("approve", new { approvedAmount = 10m }),
            ("reject", new { reasonCode = "Other", note = "x" }),
            ("settle", null),
        };
        var attempts = new List<(string Who, string Path, HttpStatusCode Expected, Task<HttpResponseMessage> Call)>();
        foreach (var (path, body) in officerActions)
        {
            attempts.Add(("officer in the market, not assigned", path, HttpStatusCode.Forbidden, Post(sameMarketOfficer, id, path, body)));
            attempts.Add(("officer in another market", path, HttpStatusCode.NotFound, Post(otherMarketOfficer, id, path, body)));
            attempts.Add(("owning claimant", path, HttpStatusCode.Forbidden, Post(owner, id, path, body)));
            attempts.Add(("manager", path, HttpStatusCode.Forbidden, Post(manager, id, path, body)));
        }
        attempts.Add(("other claimant", "info-responses", HttpStatusCode.NotFound, Post(otherClaimant, id, "info-responses", new { message = "x" })));
        attempts.Add(("officer", "info-responses", HttpStatusCode.Forbidden, Post(assigned, id, "info-responses", new { message = "x" })));
        attempts.Add(("officer", "assign", HttpStatusCode.Forbidden, Post(assigned, id, "assign", new { officerId = SeedData.Users.OfficerA2 })));
        attempts.Add(("claimant", "assign", HttpStatusCode.Forbidden, Post(owner, id, "assign", new { officerId = SeedData.Users.OfficerA2 })));
        attempts.Add(("officer in another market", "pick-up", HttpStatusCode.NotFound, Post(otherMarketOfficer, submitted, "pick-up", null)));
        attempts.Add(("claimant", "pick-up", HttpStatusCode.Forbidden, Post(owner, submitted, "pick-up", null)));
        attempts.Add(("manager", "pick-up", HttpStatusCode.Forbidden, Post(manager, submitted, "pick-up", null)));

        foreach (var (who, path, expected, call) in attempts)
        {
            (await call).StatusCode.ShouldBe(expected, $"{who} → {path}");
        }

        await using var db = postgres.NewDbContext();
        var claim = await db.Claims.Include(c => c.History).SingleAsync(c => c.Id == id);
        (claim.Status, claim.AssignedOfficerId, claim.CurrentReserve, claim.History.Count).ShouldBe((ClaimStatus.UnderReview, SeedData.Users.OfficerA1, 1000m, 2));
        (await db.Claims.SingleAsync(c => c.Id == submitted)).Status.ShouldBe(ClaimStatus.Submitted);
        (await db.OutboxMessages.CountAsync(m => m.Key == id.ToString())).ShouldBe(2);

        static Task<HttpResponseMessage> Post(HttpClient client, Guid id, string path, object? body) =>
            body is null ? client.PostAsync($"/api/claims/{id}/{path}", null) : client.PostJsonAsync($"/api/claims/{id}/{path}", body);
    }

    // 9. Event loss: under concurrent changes, every committed change has exactly one event and every
    // refused attempt has none.
    [Fact]
    public async Task Concurrent_changes_produce_exactly_one_event_per_committed_change()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantTwo);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerF1);
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++) ids.Add(await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-F", 5000m));

        // Eight different reserve amounts per claim, all at once: some commit, the rest lose the race (409).
        var calls = ids.SelectMany(id => Enumerable.Range(1, 8).Select(n =>
            (Id: id, Call: officer.PostJsonAsync($"/api/claims/{id}/reserve", new { amount = 1000m + n, reason = $"r{n}" })))).ToList();
        await Task.WhenAll(calls.Select(c => c.Call));

        await using var db = postgres.NewDbContext();
        foreach (var id in ids)
        {
            var committed = calls.Count(c => c.Id == id && c.Call.Result.StatusCode == HttpStatusCode.OK);
            calls.Where(c => c.Id == id).ShouldAllBe(c => c.Call.Result.StatusCode == HttpStatusCode.OK || c.Call.Result.StatusCode == HttpStatusCode.Conflict);
            committed.ShouldBeGreaterThan(0);
            var reserveEvents = await db.OutboxMessages.CountAsync(m => m.Key == id.ToString() && m.Type == ClaimEventTypes.ReserveChanged);
            var reserveRows = await db.ReserveChanges.CountAsync(r => r.ClaimId == id);
            (reserveEvents, reserveRows).ShouldBe((committed, committed));
        }
    }

    // 10. N+1: the number of SQL queries for list and detail endpoints doesn't grow with the data.
    [Fact]
    public async Task List_and_detail_queries_do_not_grow_with_the_data()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerE1);
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);
        var shortHistory = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-E");
        var longHistory = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-E", 3000m);
        for (var n = 1; n <= 6; n++)
        {
            (await officer.PostJsonAsync($"/api/claims/{longHistory}/reserve", new { amount = 100m * n, reason = $"r{n}" })).EnsureSuccessStatusCode();
        }

        var before = await CountQueriesAsync(claimant, manager, officer, shortHistory);
        for (var i = 0; i < 12; i++)
        {
            await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-E");
            await claimant.SubmitAsync(TestApi.MotorClaim("MKT-E"));
        }
        var after = await CountQueriesAsync(claimant, manager, officer, longHistory);

        after.ShouldBe(before);
    }

    private async Task<Dictionary<string, int>> CountQueriesAsync(HttpClient claimant, HttpClient manager, HttpClient officer, Guid claimId)
    {
        var counts = new Dictionary<string, int>();
        async Task Measure(string name, Func<Task<HttpResponseMessage>> call)
        {
            using var counter = new SqlCommandCounter();
            (await call()).EnsureSuccessStatusCode();
            counts[name] = counter.Count;
        }
        await Measure("mine", () => claimant.GetAsync("/api/claims/mine"));
        await Measure("queue", () => officer.GetAsync("/api/claims/queue"));
        await Measure("assigned", () => officer.GetAsync("/api/claims/assigned"));
        await Measure("search", () => manager.GetAsync("/api/claims?market=MKT-E&pageSize=100"));
        await Measure("detail (staff)", () => manager.GetAsync($"/api/claims/{claimId}"));
        await Measure("detail (claimant)", () => claimant.GetAsync($"/api/claims/{claimId}"));
        await Measure("workload", () => manager.GetAsync("/api/insights/workload"));
        return counts;
    }

    private static Market FakeMarket() => new(Guid.NewGuid(), $"W{Guid.NewGuid().ToString("N")[..6]}", "Test", "XTS", "UTC");

    private static ClaimEvent SubmittedEvent(Market market, decimal amount)
    {
        var claimant = new User(Guid.NewGuid(), "c", "c@example.test", Role.Claimant, null);
        var claim = Claim.Submit(1, claimant, market, ClaimLine.Motor, IncidentType.Collision, new DateOnly(2025, 6, 1),
            "d", "l", amount, "P", "R", null, Guid.NewGuid(), "h", Day);
        return claim.PendingEvents.Single();
    }

    private async Task<bool> ApplyAsync(ClaimEvent e)
    {
        await Task.Yield();
        using var scope = Api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<InsightsProjector>().ApplyAsync(e, CancellationToken.None);
    }

    private async Task<(int, decimal)> ExposureAsync(Market market, ClaimStatus status)
    {
        await using var db = postgres.NewDbContext();
        var row = await db.MarketExposures.SingleOrDefaultAsync(x => x.MarketCode == market.Code && x.Status == status);
        return row is null ? (0, 0m) : (row.ClaimCount, row.ReserveTotal);
    }
}

// Counts SQL commands EF Core runs while it is alive (tests in the collection run one at a time).
public sealed class SqlCommandCounter : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];
    private int _count;

    public SqlCommandCounter() => _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));

    public int Count => _count;

    public void OnNext(DiagnosticListener listener)
    {
        if (listener.Name == DbLoggerCategory.Name)
        {
            lock (_subscriptions) _subscriptions.Add(listener.Subscribe(this));
        }
    }

    public void OnNext(KeyValuePair<string, object?> e)
    {
        if (e.Key == RelationalEventId.CommandExecuted.Name)
        {
            Interlocked.Increment(ref _count);
        }
    }

    public void OnCompleted()
    {
    }

    public void OnError(Exception error)
    {
    }

    public void Dispose()
    {
        lock (_subscriptions) _subscriptions.ForEach(s => s.Dispose());
    }
}
