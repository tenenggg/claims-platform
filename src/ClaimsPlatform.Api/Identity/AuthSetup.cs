using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ClaimsPlatform.Api.Identity;

public sealed class AuthOptions
{
    public const string Section = "Auth";
    public const string Issuer = "claims-platform";
    public const string Audience = "claims-platform";

    public string SigningKey { get; init; } = "";
    public TimeSpan TokenLifetime { get; init; } = TimeSpan.FromHours(8);
}

public static class Policies
{
    public const string Claimant = nameof(Role.Claimant);
    public const string Officer = nameof(Role.Officer);
    public const string Manager = nameof(Role.Manager);
}

public static class AuthSetup
{
    public static IServiceCollection AddClaimsAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(AuthOptions.Section).Get<AuthOptions>() ?? new AuthOptions();
        if (Encoding.UTF8.GetByteCount(options.SigningKey) < 32)
        {
            throw new InvalidOperationException("Auth:SigningKey must be configured with at least 32 bytes.");
        }

        services.AddSingleton(options);
        services.AddSingleton<TokenIssuer>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = AuthOptions.Issuer,
                    ValidAudience = AuthOptions.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey)),
                    NameClaimType = "sub",
                    RoleClaimType = "role",
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.Claimant, p => p.RequireRole(nameof(Role.Claimant)))
            .AddPolicy(Policies.Officer, p => p.RequireRole(nameof(Role.Officer)))
            .AddPolicy(Policies.Manager, p => p.RequireRole(nameof(Role.Manager)));

        return services;
    }
}

public sealed class TokenIssuer(AuthOptions options, TimeProvider clock)
{
    public string Issue(User user)
    {
        var claims = new Dictionary<string, object>
        {
            ["sub"] = user.Id.ToString(),
            ["role"] = user.Role.ToString(),
        };
        if (user.MarketId is { } marketId)
        {
            claims[CurrentUser.MarketIdClaim] = marketId.ToString();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = AuthOptions.Issuer,
            Audience = AuthOptions.Audience,
            Claims = claims,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.Add(options.TokenLifetime),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey)), SecurityAlgorithms.HmacSha256),
        });
    }
}
