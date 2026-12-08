using ClaimsPlatform.Api.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Insights;
using ClaimsPlatform.Api.Outbox;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Infrastructure;

// One context for all modules, each in its own schema (claims, identity, insights). Insights tables are only
// written by the Insights projector from claim events; a separate context per module was more ceremony than this build needs.
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public const string IdempotencyIndexName = "ux_claims_claimant_idempotency_key";

    public DbSet<User> Users => Set<User>();
    public DbSet<Market> Markets => Set<Market>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<ClaimStatusHistory> ClaimStatusHistory => Set<ClaimStatusHistory>();
    public DbSet<ReserveChange> ReserveChanges => Set<ReserveChange>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<OfficerWorkload> OfficerWorkloads => Set<OfficerWorkload>();
    public DbSet<MarketExposure> MarketExposures => Set<MarketExposure>();
    public DbSet<OfficerDailyPerformance> OfficerDailyPerformance => Set<OfficerDailyPerformance>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

    public static readonly JsonSerializerOptions EventJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    // Writes the claims' pending events to the outbox in the same transaction as the claims themselves.
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var claims = StageOutbox();
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        claims.ForEach(c => c.ClearPendingEvents());
        return result;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var claims = StageOutbox();
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        claims.ForEach(c => c.ClearPendingEvents());
        return result;
    }

    private List<Claim> StageOutbox()
    {
        var claims = ChangeTracker.Entries<Claim>().Select(e => e.Entity).Where(c => c.PendingEvents.Count > 0).ToList();
        foreach (var e in claims.SelectMany(c => c.PendingEvents))
        {
            if (OutboxMessages.Local.Any(m => m.Id == e.EventId))
            {
                continue;
            }
            OutboxMessages.Add(new OutboxMessage(e.EventId, e.EventType, e.ClaimId.ToString(), JsonSerializer.Serialize(e, EventJson), e.OccurredAt));
        }
        return claims;
    }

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
            e.Ignore(c => c.PendingEvents);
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

        model.Entity<OutboxMessage>(e =>
        {
            e.ToTable("outbox_messages", "claims");
            e.Property(m => m.Id).ValueGeneratedNever();
            e.Property(m => m.Type).HasMaxLength(50);
            e.Property(m => m.Key).HasMaxLength(50);
            e.Property(m => m.Payload).HasColumnType("jsonb");
            e.Property(m => m.LastError).HasMaxLength(2000);
            // The publisher only ever reads unpublished rows.
            e.HasIndex(m => new { m.OccurredAt, m.Id }).HasFilter("\"PublishedAt\" IS NULL").HasDatabaseName("ix_outbox_unpublished");
        });

        model.Entity<ReserveChange>(e =>
        {
            e.ToTable("reserve_changes", "claims");
            e.Property(r => r.Id).ValueGeneratedNever();
            e.HasOne(r => r.Actor).WithMany().HasForeignKey(r => r.ActorUserId).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Reason).HasMaxLength(2000);
            e.HasIndex(r => new { r.ClaimId, r.OccurredAt });
        });

        model.Entity<OfficerWorkload>(e =>
        {
            e.ToTable("officer_workload", "insights");
            e.HasKey(w => new { w.MarketCode, w.OfficerId, w.Status });
            e.Property(w => w.MarketCode).HasMaxLength(10);
        });

        model.Entity<MarketExposure>(e =>
        {
            e.ToTable("market_exposure", "insights");
            e.HasKey(x => new { x.MarketCode, x.Line, x.Status });
            e.Property(x => x.MarketCode).HasMaxLength(10);
            e.Property(x => x.Currency).HasMaxLength(3);
        });

        model.Entity<OfficerDailyPerformance>(e =>
        {
            e.ToTable("officer_daily_performance", "insights");
            e.HasKey(p => new { p.OfficerId, p.Date });
            e.Property(p => p.MarketCode).HasMaxLength(10);
        });

        model.Entity<ProcessedEvent>(e =>
        {
            e.ToTable("processed_events", "insights");
            e.HasKey(p => p.EventId);
            e.Property(p => p.EventId).ValueGeneratedNever();
        });
    }
}
