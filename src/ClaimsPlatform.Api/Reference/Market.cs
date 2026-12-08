namespace ClaimsPlatform.Api.Reference;

public sealed class Market
{
    private Market()
    {
    }

    public Market(Guid id, string code, string name, string currency, string timeZone)
    {
        Id = id;
        Code = code;
        Name = name;
        Currency = currency;
        TimeZone = timeZone;
    }

    public Guid Id { get; private set; }
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string Currency { get; private set; } = null!;

    // IANA time zone id, used to decide what "today" means for claims in this market.
    public string TimeZone { get; private set; } = null!;

    public DateOnly Today(TimeProvider clock)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }
}
