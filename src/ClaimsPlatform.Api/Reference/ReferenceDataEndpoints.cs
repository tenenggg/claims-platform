using ClaimsPlatform.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Reference;

public sealed record MarketView(string Code, string Name, string Currency);

public sealed record RejectionReasonView(RejectionReason Code, string Label);

public sealed record ReferenceDataResponse(
    IReadOnlyList<MarketView> Markets,
    IReadOnlyList<ClaimLine> Lines,
    IReadOnlyDictionary<ClaimLine, IncidentType[]> IncidentTypes,
    IReadOnlyList<RejectionReasonView> RejectionReasons);

public static class ReferenceDataEndpoints
{
    public static IEndpointRouteBuilder MapReferenceDataEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/reference-data", async (AppDbContext db, CancellationToken ct) =>
        {
            var markets = await db.Markets.AsNoTracking().OrderBy(m => m.Code)
                .Select(m => new MarketView(m.Code, m.Name, m.Currency))
                .ToListAsync(ct);

            return Results.Ok(new ReferenceDataResponse(
                markets,
                Enum.GetValues<ClaimLine>(),
                ClaimTaxonomy.IncidentTypesByLine,
                ClaimTaxonomy.RejectionReasonLabels.Select(r => new RejectionReasonView(r.Key, r.Value)).ToList()));
        })
        .WithTags("Reference data")
        .RequireAuthorization();

        return app;
    }
}
