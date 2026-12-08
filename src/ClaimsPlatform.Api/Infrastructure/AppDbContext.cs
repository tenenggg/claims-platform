using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Infrastructure;

// Write model for the Claims and Identity modules. Insights gets its own context (slice 5).
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public const string IdempotencyIndexName = "ux_claims_claimant_idempotency_key";

    public DbSet<User> Users => Set<User>();
    public DbSet<Market> Markets => Set<Market>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<ClaimStatusHistory> ClaimStatusHistory => Set<ClaimStatusHistory>();
    public DbSet<ReserveChange> ReserveChanges => Set<ReserveChange>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Enums are stored as readable strings.
        builder.Properties<Role>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<ClaimLine>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<IncidentType>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<ClaimStatus>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<HistoryAction>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<RejectionReason>().HaveConversion<string>().HaveMaxLength(30);
        builder.Properties<decimal>().HavePrecision(18, 2);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasSequence<long>("claim_number_seq", "claims");

        model.Entity<Market>(e =>
        {
            e.ToTable("markets", "claims");
            e.HasIndex(m => m.Code).IsUnique();
            e.Property(m => m.Code).HasMaxLength(10);
            e.Property(m => m.Currency).HasMaxLength(3);
            e.HasData(SeedData.AllMarkets());
        });

        model.Entity<User>(e =>
        {
            e.ToTable("users", "identity");
            e.HasOne(u => u.Market).WithMany().HasForeignKey(u => u.MarketId);
            e.HasData(SeedData.AllUsers());
        });

        model.Entity<Claim>(e =>
        {
            e.ToTable("claims", "claims");
            // Ids are set in code (UUID v7), so EF must insert new rows instead of assuming they exist.
            e.Property(c => c.Id).ValueGeneratedNever();
            e.Property(c => c.Version).IsRowVersion();
            e.Property(c => c.Number).HasDefaultValueSql("nextval('claims.claim_number_seq')");
            e.HasIndex(c => c.Number).IsUnique();
            e.Ignore(c => c.Reference);
            e.HasOne(c => c.Claimant).WithMany().HasForeignKey(c => c.ClaimantId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.AssignedOfficer).WithMany().HasForeignKey(c => c.AssignedOfficerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Market).WithMany().HasForeignKey(c => c.MarketId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(c => new { c.ClaimantId, c.IdempotencyKey }).IsUnique().HasDatabaseName(IdempotencyIndexName);
            e.Property(c => c.Currency).HasMaxLength(3);
            e.Property(c => c.RequestHash).HasMaxLength(64);
            e.HasMany(c => c.History).WithOne().HasForeignKey(h => h.ClaimId);
            e.Navigation(c => c.History).UsePropertyAccessMode(PropertyAccessMode.Field);
            e.HasMany(c => c.ReserveChanges).WithOne().HasForeignKey(r => r.ClaimId);
            e.Navigation(c => c.ReserveChanges).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        model.Entity<ClaimStatusHistory>(e =>
        {
            e.ToTable("claim_status_history", "claims");
            e.Property(h => h.Id).ValueGeneratedNever();
            e.HasOne(h => h.Actor).WithMany().HasForeignKey(h => h.ActorUserId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(h => h.IsVisibleToClaimant);
            e.HasIndex(h => new { h.ClaimId, h.OccurredAt });
        });

        model.Entity<ReserveChange>(e =>
        {
            e.ToTable("reserve_changes", "claims");
            e.Property(r => r.Id).ValueGeneratedNever();
            e.HasOne(r => r.Actor).WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Reason).HasMaxLength(2000);
            e.HasIndex(r => new { r.ClaimId, r.OccurredAt });
        });
    }
}
