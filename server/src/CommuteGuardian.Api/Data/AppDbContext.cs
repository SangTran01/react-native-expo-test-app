using CommuteGuardian.Api.Commutes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CommuteGuardian.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AlertRecord> Alerts => Set<AlertRecord>();

    public DbSet<AlertChange> AlertChanges => Set<AlertChange>();

    public DbSet<Commute> Commutes => Set<Commute>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // An alert can return after clearing, but only one record per source ID can be open.
        modelBuilder.Entity<AlertRecord>()
            .HasIndex(alert => alert.SourceId)
            .IsUnique()
            .HasFilter("\"ClearedAt\" IS NULL");
        modelBuilder.Entity<Commute>().HasIndex(commute => commute.DeviceHash);
        modelBuilder.Entity<Commute>().OwnsMany(commute => commute.Lines, lines => lines.ToJson());
        modelBuilder.Entity<AlertChange>().Property(change => change.Kind).HasConversion<string>();
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();

    // SQLite drops the time zone. Every stored time is UTC, so restore that on read.
    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        value => value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
