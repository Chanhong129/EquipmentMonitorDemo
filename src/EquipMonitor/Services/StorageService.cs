using System.IO;
using EquipMonitor.Data;
using Microsoft.EntityFrameworkCore;

namespace EquipMonitor.Services;

/// <summary>DB 저장/조회. 모든 작업은 백그라운드에서 직렬로 수행한다.</summary>
public class StorageService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _savedCount;

    public long SavedCount => Interlocked.Read(ref _savedCount);

    public void Initialize()
    {
        Directory.CreateDirectory(SettingsService.DataFolder);
        using var db = new AppDbContext();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
    }

    private async Task RunAsync(Func<AppDbContext, Task> work)
    {
        await _gate.WaitAsync();
        try
        {
            await using var db = new AppDbContext();
            await work(db);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task SaveMeasurementsAsync(IReadOnlyList<MeasurementEntity> rows) => Task.Run(() => RunAsync(async db =>
    {
        db.Measurements.AddRange(rows);
        await db.SaveChangesAsync();
        Interlocked.Add(ref _savedCount, rows.Count);
    }));

    public Task UpsertAlarmAsync(AlarmEntity alarm) => Task.Run(() => RunAsync(async db =>
    {
        var existing = await db.Alarms.FindAsync(alarm.Id);
        if (existing == null) db.Alarms.Add(alarm);
        else db.Entry(existing).CurrentValues.SetValues(alarm);
        await db.SaveChangesAsync();
    }));

    public async Task<List<MeasurementEntity>> QueryMeasurementsAsync(DateTime from, DateTime to, string? tag, int max = 20000)
    {
        List<MeasurementEntity> result = new();
        await Task.Run(() => RunAsync(async db =>
        {
            var q = db.Measurements.AsNoTracking().Where(m => m.Timestamp >= from && m.Timestamp <= to);
            if (!string.IsNullOrEmpty(tag)) q = q.Where(m => m.Tag == tag);
            result = await q.OrderByDescending(m => m.Timestamp).Take(max).ToListAsync();
        }));
        result.Reverse();
        return result;
    }

    public async Task<List<AlarmEntity>> QueryAlarmsAsync(DateTime from, DateTime to, string? tag)
    {
        List<AlarmEntity> result = new();
        await Task.Run(() => RunAsync(async db =>
        {
            var q = db.Alarms.AsNoTracking().Where(a => a.RaisedAt >= from && a.RaisedAt <= to);
            if (!string.IsNullOrEmpty(tag)) q = q.Where(a => a.Tag == tag);
            result = await q.OrderByDescending(a => a.RaisedAt).Take(5000).ToListAsync();
        }));
        return result;
    }

    public async Task<(long measurements, long alarms)> CountAsync()
    {
        (long, long) r = default;
        await Task.Run(() => RunAsync(async db => r = (await db.Measurements.LongCountAsync(), await db.Alarms.LongCountAsync())));
        return r;
    }
}
