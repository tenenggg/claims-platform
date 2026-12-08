using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Infrastructure;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Claims;

public sealed record MessageRequest(string? Message);

public sealed record ReserveRequest(decimal? Amount, string? Reason);

public sealed record ApproveRequest(decimal? ApprovedAmount, string? Note);

public sealed record RejectRequest(RejectionReason? ReasonCode, string? Note);

public sealed record AssignRequest(Guid? OfficerId);

// Lifecycle actions on one claim. Each one: check the request's shape (400), check the caller may see the
// claim (404) and act on it (403), then apply the action (409 for a wrong status or a lost race, 400 for a
// claim-specific rule).
public static class ClaimActionEndpoints
{
    public const int MaxTextLength = 2000;

    // The largest amount a numeric(18,2) column holds. Larger values would fail in the database (a 500).
    public const decimal MaxAmount = 9_999_999_999_999_999.99m;

    public static IEndpointRouteBuilder MapClaimActionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/claims/{id:guid}").WithTags("Claim actions").RequireAuthorization();

        group.MapPost("/pick-up", (Guid id, HttpContext ctx, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            ActAsync(id, ctx, db, ct, requireAssigned: false,
                (claim, actor) => claim.PickUp(actor, clock.GetUtcNow())))
            .RequireAuthorization(Policies.Officer);

        group.MapPost("/info-requests", async (Guid id, MessageRequest body, HttpContext ctx, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            Text("message", body.Message, required: true)
            ?? await ActAsync(id, ctx, db, ct, requireAssigned: true,
                (claim, actor) => claim.RequestInfo(actor, body.Message!.Trim(), clock.GetUtcNow())))
            .RequireAuthorization(Policies.Officer);

        group.MapPost("/info-responses", async (Guid id, MessageRequest body, HttpContext ctx, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            Text("message", body.Message, required: true)
            ?? await ActAsync(id, ctx, db, ct, requireAssigned: false,
                (claim, actor) => claim.ProvideInfo(actor, body.Message!.Trim(), clock.GetUtcNow())))
            .RequireAuthorization(Policies.Claimant);

        group.MapPost("/reserve", async (Guid id, ReserveRequest body, HttpContext ctx, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            Money("amount", body.Amount, allowZero: true)
            ?? Text("reason", body.Reason, required: true)
            ?? await ActAsync(id, ctx, db, ct, requireAssigned: true,
                (claim, actor) => claim.UpdateReserve(actor, body.Amount!.Value, body.Reason!.Trim(), clock.GetUtcNow())))
            .RequireAuthorization(Policies.Officer);

        group.MapPost("/approve", async (Guid id, ApproveRequest body, HttpContext ctx, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            Money("approvedAmount", body.ApprovedAmount, allowZero: false)
            ?? Text("note", body.Note, required: false)
            ?? await ActAsync(id, ctx, db, ct, requireAssigned: true,
                (claim, actor) => claim.Approve(actor, body.ApprovedAmount!.Value, body.Note?.Trim(), clock.GetUtcNow())))
            .RequireAuthorization(Policies.Officer);

        group.MapPost("/reject", async (Guid id, RejectRequest body, HttpContext ctx, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            (body.ReasonCode is null ? ApiResults.Validation("reasonCode", "A rejection reason is required.") : null)
            ?? Text("note", body.Note, required: true)
            ?? await ActAsync(id, ctx, db, ct, requireAssigned: true,
                (claim, actor) => claim.Reject(actor, body.ReasonCode!.Value, body.Note!.Trim(), clock.GetUtcNow())))
            .RequireAuthorization(Policies.Officer);

        group.MapPost("/settle", (Guid id, HttpContext ctx, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            ActAsync(id, ctx, db, ct, requireAssigned: true,
                (claim, actor) => claim.Settle(actor, clock.GetUtcNow())))
            .RequireAuthorization(Policies.Officer);

        group.MapPost("/assign", async (Guid id, AssignRequest body, HttpContext ctx, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (body.OfficerId is not { } officerId)
            {
                return ApiResults.Validation("officerId", "officerId is required.");
            }

            var officer = await db.Users.SingleOrDefaultAsync(u => u.Id == officerId, ct);
            if (officer is null)
            {
                return ApiResults.Validation("officerId", "Unknown officer.");
            }

            return await ActAsync(id, ctx, db, ct, requireAssigned: false,
                (claim, manager) => claim.Assign(manager, officer, clock.GetUtcNow()));
        })
        .RequireAuthorization(Policies.Manager);

        return app;
    }

    private static async Task<IResult> ActAsync(
        Guid id, HttpContext context, AppDbContext db, CancellationToken ct, bool requireAssigned, Action<Claim, User> action)
    {
        var caller = CurrentUser.From(context.User);
        var claim = await db.Claims.Include(c => c.Market).Include(c => c.AssignedOfficer).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (claim is null || !ClaimEndpoints.CanSee(caller, claim))
        {
            return ApiResults.NotFound("Claim not found.");
        }
        if (requireAssigned && claim.AssignedOfficerId != caller.Id)
        {
            return ApiResults.Forbidden("Only the officer assigned to this claim can do this.");
        }

        var actor = await db.Users.SingleAsync(u => u.Id == caller.Id, ct);
        try
        {
            action(claim, actor);
            await db.SaveChangesAsync(ct);
        }
        catch (InvalidTransitionException ex)
        {
            return ApiResults.InvalidTransitionResult(ex.Message);
        }
        catch (ClaimRuleException ex)
        {
            return ApiResults.Validation(ex.Field, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ApiResults.ConcurrencyConflictResult();
        }

        db.ChangeTracker.Clear();
        return ClaimEndpoints.ViewFor(caller, (await ClaimEndpoints.LoadAsync(db, id, ct))!);
    }

    private static IResult? Text(string field, string? value, bool required)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return required ? ApiResults.Validation(field, $"{field} is required.") : null;
        }

        return value.Length > MaxTextLength
            ? ApiResults.Validation(field, $"{field} can be at most {MaxTextLength} characters.")
            : null;
    }

    private static IResult? Money(string field, decimal? value, bool allowZero)
    {
        if (value is not { } amount)
        {
            return ApiResults.Validation(field, $"{field} is required.");
        }
        if (amount < 0 || (!allowZero && amount == 0))
        {
            return ApiResults.Validation(field, allowZero ? $"{field} can't be negative." : $"{field} must be greater than 0.");
        }
        if (amount > MaxAmount)
        {
            return ApiResults.Validation(field, $"{field} is too large.");
        }

        return decimal.Round(amount, 2) != amount
            ? ApiResults.Validation(field, $"{field} can have at most 2 decimal places.")
            : null;
    }
}
