using Microsoft.EntityFrameworkCore;
using Sensor.Api.Entities;

namespace Sensor.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<SensorDevice> Sensors => Set<SensorDevice>();
    public DbSet<SensorReading> SensorReadings => Set<SensorReading>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SensorDevice>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Name).IsRequired().HasMaxLength(100);
            entity.Property(s => s.Type).IsRequired().HasMaxLength(50);
            entity.Property(s => s.Location).IsRequired().HasMaxLength(150);
        });

        modelBuilder.Entity<SensorReading>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.HasIndex(r => new { r.SensorId, r.Timestamp });
            entity.HasOne(r => r.Sensor)
                  .WithMany(s => s.Readings)
                  .HasForeignKey(r => r.SensorId)
                  .OnDelete(DeleteBehavior.Cascade);
        });
    }
}