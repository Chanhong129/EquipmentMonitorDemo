using System.IO;
using EquipMonitor.Services;
using Microsoft.EntityFrameworkCore;

namespace EquipMonitor.Data;

public class MeasurementEntity
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; }
    public string Device { get; set; } = "";
    public string Tag { get; set; } = "";
    public string TagName { get; set; } = "";
    public double Value { get; set; }
    public string Unit { get; set; } = "";
}

public class AlarmEntity
{
    public Guid Id { get; set; }
    public DateTime RaisedAt { get; set; }
    public string Device { get; set; } = "";
    public string Tag { get; set; } = "";
    public string Type { get; set; } = "";
    public string Message { get; set; } = "";
    public double Value { get; set; }
    public double? Limit { get; set; }
    public DateTime? AckAt { get; set; }
    public DateTime? ClearedAt { get; set; }
}

/// <summary>EF Core + SQLite. 파일: %LocalAppData%\EquipMonitorDemo\equipmonitor.db</summary>
public class AppDbContext : DbContext
{
    public static string DbPath => Path.Combine(SettingsService.DataFolder, "equipmonitor.db");

    public DbSet<MeasurementEntity> Measurements => Set<MeasurementEntity>();
    public DbSet<AlarmEntity> Alarms => Set<AlarmEntity>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
        => options.UseSqlite($"Data Source={DbPath}");

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<MeasurementEntity>().HasIndex(m => m.Timestamp);
        b.Entity<MeasurementEntity>().HasIndex(m => new { m.Tag, m.Timestamp });
        b.Entity<AlarmEntity>().HasIndex(a => a.RaisedAt);
    }
}
