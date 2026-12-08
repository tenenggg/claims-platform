using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Reference;
using Shouldly;

namespace ClaimsPlatform.Api.UnitTests;

public sealed class RequestHashTests
{
    private static SubmitClaimRequest Request(decimal amount = 100m) =>
        new("MKT-A", ClaimLine.Motor, IncidentType.Collision, new DateOnly(2026, 12, 1),
            "Description", "Location", amount, "POL-1", "AB12 CDE", null);

    [Fact]
    public void Same_request_gives_the_same_hash() => RequestHash.Of(Request()).ShouldBe(RequestHash.Of(Request()));

    [Fact]
    public void Different_request_gives_a_different_hash() => RequestHash.Of(Request(100m)).ShouldNotBe(RequestHash.Of(Request(101m)));
}
