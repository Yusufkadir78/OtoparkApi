using Microsoft.EntityFrameworkCore;
using OtoparkApi.Models;

namespace OtoparkApi.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<ParkingZone> ParkingZones => Set<ParkingZone>();
    public DbSet<ParkingSpot> ParkingSpots => Set<ParkingSpot>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<ParkingSession> ParkingSessions => Set<ParkingSession>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>().HasQueryFilter(u => u.IsActive);
        modelBuilder.Entity<ParkingZone>().HasQueryFilter(z => z.IsActive);
        modelBuilder.Entity<ParkingSpot>().HasQueryFilter(s => s.IsActive);
        modelBuilder.Entity<Vehicle>().HasQueryFilter(v => v.IsActive);
        modelBuilder.Entity<ParkingSession>().HasQueryFilter(s => s.IsActive);
        modelBuilder.Entity<Subscription>().HasQueryFilter(s => s.IsActive);

        modelBuilder.Entity<ParkingSpot>()
            .HasOne(s => s.ParkingZone)
            .WithMany(z => z.ParkingSpots)
            .HasForeignKey(s => s.ParkingZoneId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Vehicle>()
            .HasIndex(v => v.PlateNumber)
            .IsUnique();

        modelBuilder.Entity<ParkingSession>()
            .HasOne(s => s.Vehicle)
            .WithMany(v => v.Sessions)
            .HasForeignKey(s => s.VehicleId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ParkingSession>()
            .HasOne(s => s.ParkingZone)
            .WithMany()
            .HasForeignKey(s => s.ParkingZoneId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ParkingSession>()
            .HasOne(s => s.ParkingSpot)
            .WithMany()
            .HasForeignKey(s => s.ParkingSpotId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ParkingSession>()
            .HasIndex(s => s.ParkingSpotId)
            .IsUnique()
            .HasFilter("[ExitTime] IS NULL");

        modelBuilder.Entity<Subscription>()
            .Property(s => s.MonthlyFee)
            .HasPrecision(18, 2);

        modelBuilder.Entity<Subscription>()
            .HasOne(s => s.User)
            .WithMany(u => u.Subscriptions)
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Subscription>()
            .HasOne(s => s.Vehicle)
            .WithMany(v => v.Subscriptions)
            .HasForeignKey(s => s.VehicleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}