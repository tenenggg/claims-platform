using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClaimsPlatform.Api.Claims;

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
        group.MapPost("/{id:guid}/pick-up", PickUpAsync).RequireAuthorization(Policies.Officer);

        return app;
    }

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

        var markets = await db.Markets.AsNoTracking().ToListAsync(ct);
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
        var claim = Claim.Submit(
            claimant, market, request.Line!.Value, request.IncidentType!.Value, request.IncidentDate!.Value,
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

        // A claim the caller may not see is reported as missing, so ids can't be probed.
        var visible = claim is not null && caller.Role switch
        {
            Role.Claimant => claim.ClaimantId == caller.Id,
            Role.Officer => claim.MarketId == caller.MarketId,
            Role.Manager => true,
            _ => false,
        };
        if (!visible)
        {
            return ApiResults.NotFound("Claim not found.");
        }

        return caller.Role == Role.Claimant
            ? Results.Ok(ClaimViews.ForClaimant(claim!))
            : Results.Ok(ClaimViews.ForStaff(claim!));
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

    private static async Task<IResult> PickUpAsync(Guid id, HttpContext context, AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var caller = CurrentUser.From(context.User);
        var claim = await db.Claims.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (claim is null || claim.MarketId != caller.MarketId)
        {
            return ApiResults.NotFound("Claim not found.");
        }

        var officer = await db.Users.SingleAsync(u => u.Id == caller.Id, ct);
        return await ActAsync(db, claim, () => claim.PickUp(officer, clock.GetUtcNow()), ct);
    }

    // Applies a lifecycle action and saves it, turning lifecycle and concurrency failures into 409s.
    private static async Task<IResult> ActAsync(AppDbContext db, Claim claim, Action action, CancellationToken ct)
    {
        try
        {
            action();
            await db.SaveChangesAsync(ct);
        }
        catch (InvalidTransitionException ex)
        {
            return ApiResults.InvalidTransitionResult(ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ApiResults.ConcurrencyConflictResult();
        }

        db.ChangeTracker.Clear();
        return Results.Ok(ClaimViews.ForStaff((await LoadAsync(db, claim.Id, ct))!));
    }

    private static IResult RepeatResult(Claim existing, string requestHash) =>
        existing.RequestHash == requestHash
            ? Results.Ok(ClaimViews.ForClaimant(existing))
            : ApiResults.Conflict(ApiResults.IdempotencyKeyReused,
                "A claim was already submitted with this Idempotency-Key and a different body.");

    private static Task<Claim?> FindByIdempotencyKeyAsync(AppDbContext db, Guid claimantId, Guid key, CancellationToken ct) =>
        Loaded(db).SingleOrDefaultAsync(c => c.ClaimantId == claimantId && c.IdempotencyKey == key, ct);

    private static Task<Claim?> LoadAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        Loaded(db).SingleOrDefaultAsync(c => c.Id == id, ct);

    private static IQueryable<Claim> Loaded(AppDbContext db) =>
        db.Claims.AsNoTracking().AsSplitQuery()
            .Include(c => c.Market)
            .Include(c => c.Claimant).ThenInclude(u => u.Market)
            .Include(c => c.AssignedOfficer).ThenInclude(u => u!.Market)
            .Include(c => c.History).ThenInclude(h => h.Actor);
}
