using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClaimsPlatform.Api.Claims;

// Submitting and reading claims. Lifecycle actions are in ClaimActionEndpoints, manager endpoints in ManagerEndpoints.
public static class ClaimEndpoints
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static IEndpointRouteBuilder MapClaimEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/claims").WithTags("Claims").RequireAuthorization();

        group.MapPost("/", SubmitAsync).RequireAuthorization(Policies.Claimant);
        group.MapGet("/mine", MineAsync).RequireAuthorization(Policies.Claimant);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapGet("/queue", QueueAsync).RequireAuthorization(Policies.Officer);
        group.MapGet("/assigned", AssignedAsync).RequireAuthorization(Policies.Officer);

        return app;
    }

    // Who may see a claim. Anything else is answered with 404, so ids can't be probed.
    public static bool CanSee(CurrentUser caller, Claim claim) => caller.Role switch
    {
        Role.Claimant => claim.ClaimantId == caller.Id,
        Role.Officer => claim.MarketId == caller.MarketId,
        Role.Manager => true,
        _ => false,
    };

    public static IResult ViewFor(CurrentUser caller, Claim claim) =>
        caller.Role == Role.Claimant ? Results.Ok(ClaimViews.ForClaimant(claim)) : Results.Ok(ClaimViews.ForStaff(claim));

    public static Task<Claim?> LoadAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        Loaded(db).SingleOrDefaultAsync(c => c.Id == id, ct);

    private static async Task<IResult> SubmitAsync(
        SubmitClaimRequest request,
        HttpRequest http,
        HttpContext context,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        var caller = CurrentUser.From(context.User);

        if (!Guid.TryParse(http.Headers[IdempotencyKeyHeader], out var idempotencyKey))
        {
            return ApiResults.Validation(IdempotencyKeyHeader, "An Idempotency-Key header with a UUID is required.");
        }

        // Tracked: the new claim references its market, which must not be inserted again.
        var markets = await db.Markets.ToListAsync(ct);
        var validation = await new SubmitClaimValidator(markets, clock).ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        var requestHash = RequestHash.Of(request);
        var existing = await FindByIdempotencyKeyAsync(db, caller.Id, idempotencyKey, ct);
        if (existing is not null)
        {
            return RepeatResult(existing, requestHash);
        }

        var claimant = await db.Users.SingleAsync(u => u.Id == caller.Id, ct);
        var market = markets.Single(m => m.Code == request.MarketCode);
        var number = await db.Database.SqlQuery<long>($"SELECT nextval('claims.claim_number_seq') AS \"Value\"").SingleAsync(ct);
        var claim = Claim.Submit(
            number, claimant, market, request.Line!.Value, request.IncidentType!.Value, request.IncidentDate!.Value,
            request.Description!, request.Location!, request.AmountClaimed!.Value, request.PolicyNumber!,
            request.VehicleRegistration, request.PropertyAddress, idempotencyKey, requestHash, clock.GetUtcNow());

        db.Claims.Add(claim);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: AppDbContext.IdempotencyIndexName,
            })
        {
            // A concurrent request with the same key won the race: answer as for any repeat.
            db.ChangeTracker.Clear();
            existing = await FindByIdempotencyKeyAsync(db, caller.Id, idempotencyKey, ct);
            return RepeatResult(existing!, requestHash);
        }

        var created = await LoadAsync(db, claim.Id, ct);
        return Results.Created($"/api/claims/{claim.Id}", ClaimViews.ForClaimant(created!));
    }

    private static async Task<IResult> MineAsync(HttpContext context, AppDbContext db, CancellationToken ct)
    {
        var caller = CurrentUser.From(context.User);
        var claims = await db.Claims.AsNoTracking().Include(c => c.Market)
            .Where(c => c.ClaimantId == caller.Id)
            .OrderByDescending(c => c.SubmittedAt).ThenByDescending(c => c.Number)
            .ToListAsync(ct);
        return Results.Ok(claims.Select(ClaimViews.Summary));
    }

    private static async Task<IResult> GetAsync(Guid id, HttpContext context, AppDbContext db, CancellationToken ct)
    {
        var caller = CurrentUser.From(context.User);
        var claim = await LoadAsync(db, id, ct);
        return claim is not null && CanSee(caller, claim) ? ViewFor(caller, claim) : ApiResults.NotFound("Claim not found.");
    }

    private static async Task<IResult> QueueAsync(HttpContext context, AppDbContext db, CancellationToken ct)
    {
        var caller = CurrentUser.From(context.User);
        var claims = await db.Claims.AsNoTracking().Include(c => c.Market)
            .Where(c => c.MarketId == caller.MarketId && c.Status == ClaimStatus.Submitted && c.AssignedOfficerId == null)
            .OrderBy(c => c.SubmittedAt).ThenBy(c => c.Number)
            .ToListAsync(ct);
        return Results.Ok(claims.Select(ClaimViews.StaffSummary));
    }

    private static async Task<IResult> AssignedAsync(HttpContext context, AppDbContext db, CancellationToken ct)
    {
        var caller = CurrentUser.From(context.User);
        var claims = await db.Claims.AsNoTracking().Include(c => c.Market).Include(c => c.AssignedOfficer).ThenInclude(u => u!.Market)
            .Where(c => c.AssignedOfficerId == caller.Id && ClaimLifecycle.OpenStatuses.Contains(c.Status))
            .OrderBy(c => c.SubmittedAt).ThenBy(c => c.Number)
            .ToListAsync(ct);
        return Results.Ok(claims.Select(ClaimViews.StaffSummary));
    }

    private static IResult RepeatResult(Claim existing, string requestHash) =>
        existing.RequestHash == requestHash
            ? Results.Ok(ClaimViews.ForClaimant(existing))
            : ApiResults.Conflict(ApiResults.IdempotencyKeyReused,
                "A claim was already submitted with this Idempotency-Key and a different body.");

    private static Task<Claim?> FindByIdempotencyKeyAsync(AppDbContext db, Guid claimantId, Guid key, CancellationToken ct) =>
        Loaded(db).SingleOrDefaultAsync(c => c.ClaimantId == claimantId && c.IdempotencyKey == key, ct);

    private static IQueryable<Claim> Loaded(AppDbContext db) =>
        db.Claims.AsNoTracking().AsSplitQuery()
            .Include(c => c.Market)
            .Include(c => c.Claimant).ThenInclude(u => u.Market)
            .Include(c => c.AssignedOfficer).ThenInclude(u => u!.Market)
            .Include(c => c.History).ThenInclude(h => h.Actor)
            .Include(c => c.ReserveChanges).ThenInclude(r => r.Actor);
}
