using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipMonitor.Data;
using EquipMonitor.Services;
using Microsoft.Win32;

namespace EquipMonitor.ViewModels;

public record TagOption(string Name, string Label)
{
    public override string ToString() => Label;
}

/// <summary>DB 조회(기간/태그 필터) + CSV/Excel 내보내기</summary>
public partial class HistoryViewModel : ObservableObject
{
    private readonly StorageService _storage;
    private readonly ExportService _export;
    private readonly MainViewModel _main;

    public HistoryViewModel(MainViewModel main, StorageService storage, ExportService export)
    {
        _main = main;
        _storage = storage;
        _export = export;
        var now = DateTime.Now;
        FromDate = now.Date;
        FromTime = now.AddHours(-1);
        ToDate = now.Date;
        ToTime = now.AddHours(1);
        RebuildTagOptions();
    }

    public ObservableCollection<TagOption> TagOptions { get; } = new();
    public ObservableCollection<MeasurementEntity> Measurements { get; } = new();
    public ObservableCollection<AlarmEntity> Alarms { get; } = new();

    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _fromTime;
    [ObservableProperty] private DateTime? _toDate;
    [ObservableProperty] private DateTime? _toTime;
    [ObservableProperty] private TagOption? _selectedTag;
    [ObservableProperty] private int _selectedTab; // 0 = 측정값, 1 = 알람
    [ObservableProperty] private string _statusText = "기간과 태그를 선택한 뒤 [조회] 를 누르세요.";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _dbInfo = "";

    public string DbPath => AppDbContext.DbPath;

    public event EventHandler? ResultsChanged;

    public void RebuildTagOptions()
    {
        var keep = SelectedTag?.Name;
        TagOptions.Clear();
        TagOptions.Add(new TagOption("", "전체 태그"));
        foreach (var d in _main.Settings.Devices)
            foreach (var t in d.Tags.Where(t => !t.IsStatusWord))
                TagOptions.Add(new TagOption(t.Name, $"{d.Name} · {t.DisplayName}"));
        SelectedTag = TagOptions.FirstOrDefault(t => t.Name == keep) ?? TagOptions.FirstOrDefault(t => t.Name == "PLC01.Temp") ?? TagOptions[0];
    }

    private (DateTime from, DateTime to) Range()
    {
        var f = (FromDate ?? DateTime.Today).Date + (FromTime?.TimeOfDay ?? TimeSpan.Zero);
        var t = (ToDate ?? DateTime.Today).Date + (ToTime?.TimeOfDay ?? new TimeSpan(23, 59, 59));
        return (f, t);
    }

    [RelayCommand]
    public void QuickRange(string minutes)
    {
        var now = DateTime.Now;
        var from = now.AddMinutes(-int.Parse(minutes));
        FromDate = from.Date; FromTime = from;
        ToDate = now.Date; ToTime = now.AddMinutes(1);
    }

    [RelayCommand]
    public async Task Query()
    {
        IsBusy = true;
        try
        {
            var (from, to) = Range();
            var tag = string.IsNullOrEmpty(SelectedTag?.Name) ? null : SelectedTag!.Name;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var m = await _storage.QueryMeasurementsAsync(from, to, tag);
            var a = await _storage.QueryAlarmsAsync(from, to, null);
            sw.Stop();
            Measurements.Clear();
            foreach (var r in m) Measurements.Add(r);
            Alarms.Clear();
            foreach (var r in a) Alarms.Add(r);
            StatusText = $"{from:MM-dd HH:mm} ~ {to:MM-dd HH:mm} · 측정값 {m.Count:N0}건 · 알람 {a.Count:N0}건 · {sw.ElapsedMilliseconds} ms";
            var (mc, ac) = await _storage.CountAsync();
            DbInfo = $"DB 전체: 측정값 {mc:N0}건 / 알람 {ac:N0}건";
            ResultsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            StatusText = "조회 실패: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static readonly ExportService.Column[] MeasurementCols =
    [
        new("시간", r => ((MeasurementEntity)r).Timestamp),
        new("장비", r => ((MeasurementEntity)r).Device),
        new("태그", r => ((MeasurementEntity)r).Tag),
        new("항목", r => ((MeasurementEntity)r).TagName),
        new("값", r => ((MeasurementEntity)r).Value),
        new("단위", r => ((MeasurementEntity)r).Unit),
    ];

    private static readonly ExportService.Column[] AlarmCols =
    [
        new("발생 시간", r => ((AlarmEntity)r).RaisedAt),
        new("장비", r => ((AlarmEntity)r).Device),
        new("항목", r => ((AlarmEntity)r).Tag),
        new("종류", r => ((AlarmEntity)r).Type),
        new("내용", r => ((AlarmEntity)r).Message),
        new("값", r => ((AlarmEntity)r).Value),
        new("한계", r => ((AlarmEntity)r).Limit),
        new("확인 시간", r => ((AlarmEntity)r).AckAt),
        new("복귀 시간", r => ((AlarmEntity)r).ClearedAt),
    ];

    [RelayCommand]
    private void ExportCsv() => ExportWithDialog("csv");

    [RelayCommand]
    private void ExportExcel() => ExportWithDialog("xlsx");

    private void ExportWithDialog(string ext)
    {
        bool alarms = SelectedTab == 1;
        var dlg = new SaveFileDialog
        {
            FileName = $"{(alarms ? "alarms" : "measurements")}_{DateTime.Now:yyyyMMdd_HHmmss}.{ext}",
            Filter = ext == "csv" ? "CSV 파일 (*.csv)|*.csv" : "Excel 통합 문서 (*.xlsx)|*.xlsx",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dlg.ShowDialog() != true) return;
        ExportTo(dlg.FileName, alarms);
    }

    public void ExportTo(string path, bool alarms)
    {
        try
        {
            bool xlsx = Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase);
            if (alarms)
            {
                if (xlsx) _export.ExportExcel(path, "Alarms", Alarms, AlarmCols);
                else _export.ExportCsv(path, Alarms, AlarmCols);
            }
            else
            {
                if (xlsx) _export.ExportExcel(path, "Measurements", Measurements, MeasurementCols);
                else _export.ExportCsv(path, Measurements, MeasurementCols);
            }
            StatusText = $"내보내기 완료: {path}";
        }
        catch (Exception ex)
        {
            StatusText = "내보내기 실패: " + ex.Message;
        }
    }
}
