using CommuteGuardian.Api.Commutes;
using CommuteGuardian.Api.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CommuteGuardian.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AlertRecord> Alerts => Set<AlertRecord>();

    public DbSet<AlertChange> AlertChanges => Set<AlertChange>();

    public DbSet<Commute> Commutes => Set<Commute>();

    public DbSet<PushDevice> PushDevices => Set<PushDevice>();

    public DbSet<SentNotification> SentNotifications => Set<SentNotification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AlertRecord>(alerts =>
        {
            // An alert can return after clearing, but only one record per source ID can be open.
            alerts.HasIndex(alert => new { alert.Agency, alert.SourceId })
                .IsUnique()
                .HasFilter("\"ClearedAt\" IS NULL");
            alerts.Property(alert => alert.Agency).HasDefaultValue(Agencies.Ttc);
            alerts.PrimitiveCollection(alert => alert.Trips).HasDefaultValueSql("'[]'");
        });
        modelBuilder.Entity<Commute>().HasIndex(commute => commute.DeviceHash);
        modelBuilder.Entity<Commute>().OwnsMany(commute => commute.Lines, lines =>
        {
            lines.ToJson();
            lines.OwnsOne(line => line.Ride);
        });
        modelBuilder.Entity<Commute>().OwnsOne(commute => commute.Arrival, arrival => arrival.ToJson());
        modelBuilder.Entity<Commute>().OwnsOne(commute => commute.Departure, departure => departure.ToJson());
        modelBuilder.Entity<PushDevice>(devices =>
        {
            devices.HasKey(device => device.DeviceHash);
            devices.HasIndex(device => device.PushToken).IsUnique();
        });
        modelBuilder.Entity<SentNotification>(notifications =>
        {
            notifications.HasOne<Commute>().WithMany().HasForeignKey(notification => notification.CommuteId);
            notifications.HasIndex(notification => new { notification.CommuteId, notification.TravelDate });
            notifications.OwnsMany(notification => notification.Problems, problems => problems.ToJson());
        });
        modelBuilder.Entity<AlertChange>().Property(change => change.Kind).HasConversion<string>();
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();

    // SQLite drops the time zone. Every stored time is UTC, so restore that on read.
    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        value => value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
