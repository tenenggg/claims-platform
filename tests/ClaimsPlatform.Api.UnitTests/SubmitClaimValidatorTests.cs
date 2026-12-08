using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Reference;
using Shouldly;

namespace ClaimsPlatform.Api.UnitTests;

public sealed class SubmitClaimValidatorTests
{
    // 2026-12-08 01:00 UTC: already 2026-12-08 in Market D (UTC+8), still 2026-12-07 in Market A (UTC-5).
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 8, 1, 0, 0, TimeSpan.Zero));
    private static readonly SubmitClaimValidator Validator = new(SeedData.AllMarkets().ToList(), Clock);

    private static SubmitClaimRequest Valid() =>
        new("MKT-A", ClaimLine.Motor, IncidentType.Collision, new DateOnly(2026, 12, 1),
            "Rear-ended at a junction.", "Main Street", 1250.50m, "POL-1001", "AB12 CDE", null);

    private static IEnumerable<string> ErrorsFor(SubmitClaimRequest request) =>
        Validator.Validate(request).Errors.Select(e => e.PropertyName).Distinct();

    [Fact]
    public void Valid_motor_claim_passes() => ErrorsFor(Valid()).ShouldBeEmpty();

    [Fact]
    public void Valid_property_claim_passes() =>
        ErrorsFor(Valid() with { Line = ClaimLine.Property, IncidentType = IncidentType.Storm, VehicleRegistration = null, PropertyAddress = "1 High Road" })
            .ShouldBeEmpty();

    [Fact]
    public void Unknown_market_fails() => ErrorsFor(Valid() with { MarketCode = "MKT-Z" }).ShouldBe(["MarketCode"]);

    [Fact]
    public void Missing_market_fails() => ErrorsFor(Valid() with { MarketCode = null }).ShouldBe(["MarketCode"]);

    [Fact]
    public void Missing_line_fails() => ErrorsFor(Valid() with { Line = null }).ShouldContain("Line");

    [Theory]
    [InlineData(ClaimLine.Motor, IncidentType.Fire)]
    [InlineData(ClaimLine.Property, IncidentType.Glass)]
    public void Incident_type_from_another_line_fails(ClaimLine line, IncidentType type) =>
        ErrorsFor(Valid() with { Line = line, IncidentType = type, VehicleRegistration = "X", PropertyAddress = "Y" })
            .ShouldBe(["IncidentType"]);

    [Fact]
    public void Theft_is_valid_for_both_lines()
    {
        ErrorsFor(Valid() with { IncidentType = IncidentType.Theft }).ShouldBeEmpty();
        ErrorsFor(Valid() with { Line = ClaimLine.Property, IncidentType = IncidentType.Theft, PropertyAddress = "1 High Road" }).ShouldBeEmpty();
    }

    [Fact]
    public void Future_incident_date_fails() =>
        ErrorsFor(Valid() with { IncidentDate = new DateOnly(2026, 12, 9) }).ShouldBe(["IncidentDate"]);

    [Fact]
    public void Today_is_judged_in_the_markets_time_zone()
    {
        // 2026-12-08 is today in Market D but still tomorrow in Market A.
        ErrorsFor(Valid() with { MarketCode = "MKT-D", IncidentDate = new DateOnly(2026, 12, 8) }).ShouldBeEmpty();
        ErrorsFor(Valid() with { MarketCode = "MKT-A", IncidentDate = new DateOnly(2026, 12, 8) }).ShouldBe(["IncidentDate"]);
    }

    [Fact]
    public void Missing_or_too_long_description_fails()
    {
        ErrorsFor(Valid() with { Description = " " }).ShouldBe(["Description"]);
        ErrorsFor(Valid() with { Description = new string('x', 2001) }).ShouldBe(["Description"]);
    }

    [Fact]
    public void Missing_location_fails() => ErrorsFor(Valid() with { Location = "" }).ShouldBe(["Location"]);

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10.123)]
    public void Amount_must_be_positive_with_at_most_two_decimals(decimal amount) =>
        ErrorsFor(Valid() with { AmountClaimed = amount }).ShouldBe(["AmountClaimed"]);

    [Fact]
    public void Missing_policy_number_fails() => ErrorsFor(Valid() with { PolicyNumber = "  " }).ShouldBe(["PolicyNumber"]);

    [Fact]
    public void Motor_claim_needs_a_vehicle_registration() =>
        ErrorsFor(Valid() with { VehicleRegistration = null }).ShouldBe(["VehicleRegistration"]);

    [Fact]
    public void Property_claim_needs_a_property_address() =>
        ErrorsFor(Valid() with { Line = ClaimLine.Property, IncidentType = IncidentType.Fire, VehicleRegistration = null })
            .ShouldBe(["PropertyAddress"]);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
