using ClaimsPlatform.Api.Identity;

namespace ClaimsPlatform.Api.Reference;

// Generic reference data and dev users, seeded through the initial migration with fixed ids.
public static class SeedData
{
    public static class Markets
    {
        public static readonly Guid A = Guid.Parse("10000000-0000-0000-0000-000000000001");
        public static readonly Guid B = Guid.Parse("10000000-0000-0000-0000-000000000002");
        public static readonly Guid C = Guid.Parse("10000000-0000-0000-0000-000000000003");
        public static readonly Guid D = Guid.Parse("10000000-0000-0000-0000-000000000004");
        public static readonly Guid E = Guid.Parse("10000000-0000-0000-0000-000000000005");
        public static readonly Guid F = Guid.Parse("10000000-0000-0000-0000-000000000006");
    }

    public static class Users
    {
        public static readonly Guid ClaimantOne = Guid.Parse("20000000-0000-0000-0000-000000000001");
        public static readonly Guid ClaimantTwo = Guid.Parse("20000000-0000-0000-0000-000000000002");
        public static readonly Guid OfficerA1 = Guid.Parse("20000000-0000-0000-0000-000000000011");
        public static readonly Guid OfficerA2 = Guid.Parse("20000000-0000-0000-0000-000000000012");
        public static readonly Guid OfficerB1 = Guid.Parse("20000000-0000-0000-0000-000000000021");
        public static readonly Guid OfficerC1 = Guid.Parse("20000000-0000-0000-0000-000000000031");
        public static readonly Guid OfficerD1 = Guid.Parse("20000000-0000-0000-0000-000000000041");
        public static readonly Guid OfficerE1 = Guid.Parse("20000000-0000-0000-0000-000000000051");
        public static readonly Guid OfficerF1 = Guid.Parse("20000000-0000-0000-0000-000000000061");
        public static readonly Guid ManagerOne = Guid.Parse("20000000-0000-0000-0000-000000000091");
    }

    public static IEnumerable<Market> AllMarkets() =>
    [
        new(Markets.A, "MKT-A", "Market A", "USD", "America/New_York"),
        new(Markets.B, "MKT-B", "Market B", "EUR", "Europe/Berlin"),
        new(Markets.C, "MKT-C", "Market C", "GBP", "Europe/London"),
        new(Markets.D, "MKT-D", "Market D", "SGD", "Asia/Singapore"),
        new(Markets.E, "MKT-E", "Market E", "AUD", "Australia/Sydney"),
        new(Markets.F, "MKT-F", "Market F", "CAD", "America/Toronto"),
    ];

    public static IEnumerable<User> AllUsers() =>
    [
        new(Users.ClaimantOne, "Claimant One", "claimant.one@example.test", Role.Claimant, null),
        new(Users.ClaimantTwo, "Claimant Two", "claimant.two@example.test", Role.Claimant, null),
        new(Users.OfficerA1, "Officer A1", "officer.a1@example.test", Role.Officer, Markets.A),
        new(Users.OfficerA2, "Officer A2", "officer.a2@example.test", Role.Officer, Markets.A),
        new(Users.OfficerB1, "Officer B1", "officer.b1@example.test", Role.Officer, Markets.B),
        new(Users.OfficerC1, "Officer C1", "officer.c1@example.test", Role.Officer, Markets.C),
        new(Users.OfficerD1, "Officer D1", "officer.d1@example.test", Role.Officer, Markets.D),
        new(Users.OfficerE1, "Officer E1", "officer.e1@example.test", Role.Officer, Markets.E),
        new(Users.OfficerF1, "Officer F1", "officer.f1@example.test", Role.Officer, Markets.F),
        new(Users.ManagerOne, "Manager One", "manager.one@example.test", Role.Manager, null),
    ];
}
