using ClaimsPlatform.Api.Reference;

namespace ClaimsPlatform.Api.Identity;

public enum Role
{
    Claimant,
    Officer,
    Manager,
}

public sealed class User
{
    private User()
    {
    }

    public User(Guid id, string displayName, string email, Role role, Guid? marketId)
    {
        Id = id;
        DisplayName = displayName;
        Email = email;
        Role = role;
        MarketId = marketId;
    }

    public Guid Id { get; private set; }
    public string DisplayName { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public Role Role { get; private set; }

    // Required for officers; null for claimants and managers (managers see all markets).
    public Guid? MarketId { get; private set; }
    public Market? Market { get; private set; }
}
