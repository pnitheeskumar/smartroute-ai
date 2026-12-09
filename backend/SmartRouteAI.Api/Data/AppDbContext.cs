using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SmartRouteAI.Api.Models;

namespace SmartRouteAI.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Operator> Operators => Set<Operator>();
    public DbSet<Transport> Transports => Set<Transport>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ShipmentLeg> ShipmentLegs => Set<ShipmentLeg>();
    public DbSet<DelayPrediction> DelayPredictions => Set<DelayPrediction>();
    public DbSet<ChaosZone> ChaosZones => Set<ChaosZone>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<RouteCorridor> RouteCorridors => Set<RouteCorridor>();
    public DbSet<CachedRoute> CachedRoutes => Set<CachedRoute>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Email).IsUnique();
            entity.HasOne(u => u.OperatorProfile)
                  .WithOne(o => o.User)
                  .HasForeignKey<Operator>(o => o.UserId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Operator>(entity =>
        {
            entity.HasIndex(o => o.LicenseNumber).IsUnique();
        });

        modelBuilder.Entity<Transport>(entity =>
        {
            entity.HasIndex(t => t.Callsign).IsUnique();
            entity.HasOne(t => t.Operator)
                  .WithMany(o => o.Transports)
                  .HasForeignKey(t => t.OperatorId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Shipment>(entity =>
        {
            entity.HasIndex(s => s.TrackingId).IsUnique();
            entity.HasOne(s => s.Customer)
                  .WithMany(u => u.Shipments)
                  .HasForeignKey(s => s.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShipmentLeg>(entity =>
        {
            entity.HasOne(l => l.Shipment)
                  .WithMany(s => s.Legs)
                  .HasForeignKey(l => l.ShipmentId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(l => l.Transport)
                  .WithMany(t => t.ShipmentLegs)
                  .HasForeignKey(l => l.TransportId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DelayPrediction>(entity =>
        {
            entity.HasOne(d => d.Shipment)
                  .WithMany(s => s.DelayPredictions)
                  .HasForeignKey(d => d.ShipmentId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(d => d.Transport)
                  .WithMany(t => t.DelayPredictions)
                  .HasForeignKey(d => d.TransportId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<NotificationLog>(entity =>
        {
            entity.HasOne(n => n.User)
                  .WithMany(u => u.Notifications)
                  .HasForeignKey(n => n.UserId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(n => n.Shipment)
                  .WithMany(s => s.Notifications)
                  .HasForeignKey(n => n.ShipmentId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<CachedRoute>(entity =>
        {
            entity.HasIndex(r => r.RouteKey).IsUnique();
        });
    }
}

public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        optionsBuilder.UseSqlServer(
            "Server=localhost,1433;Database=SmartRouteAI;User Id=sa;Password=SmartRoute!2026Strong;TrustServerCertificate=True;");
        return new AppDbContext(optionsBuilder.Options);
    }
}
