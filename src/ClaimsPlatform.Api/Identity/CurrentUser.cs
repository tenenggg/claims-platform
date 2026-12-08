using System.Security.Claims;

namespace ClaimsPlatform.Api.Identity;

// The caller, read from the JWT issued by dev-login (sub, role, marketId).
public sealed record CurrentUser(Guid Id, Role Role, Guid? MarketId)
{
    public const string MarketIdClaim = "marketId";

    public static CurrentUser From(ClaimsPrincipal principal)
    {
        var id = Guid.Parse(principal.FindFirstValue("sub")!);
        var role = Enum.Parse<Role>(principal.FindFirstValue("role")!);
        var market = principal.FindFirstValue(MarketIdClaim);
        return new CurrentUser(id, role, market is null ? null : Guid.Parse(market));
    }
}
