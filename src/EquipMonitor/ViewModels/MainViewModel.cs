using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipMonitor.Comm;
using EquipMonitor.Data;
using EquipMonitor.Models;
using EquipMonitor.Services;
using EquipMonitor.Simulation;
using MaterialDesignThemes.Wpf;

namespace EquipMonitor.ViewModels;

public class NavItem
{
    public required string Title { get; init; }
    public required string SubTitle { get; init; }
    public required PackIconKind Icon { get; init; }
    public required string Package { get; init; }
    public required object Page { get; init; }
}

/// <summary>메인 화면: 내비게이션, 수집 시작/정지, 0.5초 UI 갱신 루프</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly SettingsService _settingsService = new();
    private readonly StorageService _storage;
    private readonly DispatcherTimer _timer;
    private DateTime _startedAt;
    private DateTime _lastDbSave = DateTime.MinValue;
    private long _lastTx, _lastRx;
    private DateTime _lastRateAt = DateTime.Now;

    public AppSettings Settings { get; }
    public CommLogger CommLogger { get; } = new();
    public ProcessSimulator Simulator { get; } = ProcessSimulator.Shared;
    public AcquisitionService Acquisition { get; }

    public DashboardViewModel Dashboard { get; } = new();
    public ConnectionViewModel Connection { get; }
    public AlarmsViewModel Alarms { get; }
    public CommLogViewModel CommLog { get; } = new();
    public HistoryViewModel History { get; }
    public ApiViewModel Api { get; }

    public ObservableCollection<NavItem> NavItems { get; }

    [ObservableProperty] private NavItem _selectedNav;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private string _clock = "";
    [ObservableProperty] private string _statusMessage = "준비";

    public string SettingsPath => _settingsService.SettingsPath;
    public bool SimulatorMode => Settings.SimulatorMode;

    public MainViewModel(StorageService storage)
    {
        _storage = storage;
        Settings = _settingsService.Load();
        Acquisition = new AcquisitionService(CommLogger, Simulator, new SimulatorHost(Simulator, CommLogger));
        Alarms = new AlarmsViewModel(storage);
        Connection = new ConnectionViewModel(this);
        History = new HistoryViewModel(this, storage, new ExportService());
        Api = new ApiViewModel(this, new RestApiService());

        NavItems =
        [
            new() { Title = "대시보드", SubTitle = "Dashboard", Icon = PackIconKind.MonitorDashboard, Package = "표준", Page = Dashboard },
            new() { Title = "연결 설정", SubTitle = "Connection", Icon = PackIconKind.LanConnect, Package = "기본", Page = Connection },
            new() { Title = "알람", SubTitle = "Alarms", Icon = PackIconKind.BellAlert, Package = "표준", Page = Alarms },
            new() { Title = "통신 로그", SubTitle = "TX/RX Monitor", Icon = PackIconKind.SwapHorizontalBold, Package = "기본", Page = CommLog },
            new() { Title = "데이터 조회", SubTitle = "History · Export", Icon = PackIconKind.DatabaseSearch, Package = "표준", Page = History },
            new() { Title = "MES / REST API", SubTitle = "Integration", Icon = PackIconKind.CloudUpload, Package = "프리미엄", Page = Api },
        ];
        _selectedNav = NavItems[0];
        Dashboard.ResetCharts();
        BuildDashboardTags();

        _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
    }

    public void NotifySimulatorChanged() => OnPropertyChanged(nameof(SimulatorMode));

    public void SaveSettings() => _settingsService.Save(Settings);

    private void BuildDashboardTags()
    {
        Dashboard.Tags.Clear();
        foreach (var d in Settings.Devices.Where(d => d.Enabled))
            foreach (var t in d.Tags.Where(t => !t.IsStatusWord))
                Dashboard.Tags.Add(new TagValueViewModel(t, d));
    }

    [RelayCommand]
    public async Task ToggleRun()
    {
        if (IsRunning) await StopAsync();
        else Start();
    }

    public void Start()
    {
        if (IsRunning) return;
        BuildDashboardTags();
        History.RebuildTagOptions();
        Alarms.ResetRuntime();
        Dashboard.ResetCharts();
        Acquisition.Start(Settings);
        Dashboard.Devices.Clear();
        foreach (var rt in Acquisition.Devices) Dashboard.Devices.Add(new DeviceStatusViewModel(rt));
        Dashboard.DeviceCount = Dashboard.Devices.Count;
        foreach (var dev in Dashboard.Devices) dev.HasStatusWord = dev.Config.Tags.Any(t => t.IsStatusWord);
        _startedAt = DateTime.Now;
        IsRunning = true;
        StatusMessage = Settings.SimulatorMode ? "시뮬레이터 모드로 수집 중 (가상 장비 4대)" : "실장비 모드로 수집 중";
    }

    public async Task StopAsync()
    {
        await Acquisition.StopAsync();
        IsRunning = false;
        StatusMessage = "수집 정지";
        Tick();
    }

    partial void OnIsRunningChanged(bool value) => Connection.NotifyRunningChanged();

    private void Tick()
    {
        var now = DateTime.Now;
        Clock = now.ToString("yyyy-MM-dd  HH:mm:ss");

        CommLog.Append(CommLogger.Drain());
        CommLog.TxBytes = CommLogger.TxBytes;
        CommLog.RxBytes = CommLogger.RxBytes;
        var dt = (now - _lastRateAt).TotalSeconds;
        if (dt >= 1)
        {
            long tx = CommLogger.TxBytes, rx = CommLogger.RxBytes;
            Dashboard.CommRateText = $"{(tx - _lastTx + rx - _lastRx) / dt:0} B/s";
            _lastTx = tx; _lastRx = rx; _lastRateAt = now;
        }

        if (!IsRunning) return;

        foreach (var dev in Dashboard.Devices)
        {
            dev.Refresh();
            Alarms.EvaluateComm(dev);
            if (dev.HasStatusWord)
            {
                var st = dev.Config.Tags.First(t => t.IsStatusWord);
                if (Acquisition.Latest.TryGetValue(st.Name, out var s))
                {
                    int w = (int)s.Value;
                    dev.Run = (w & 1) != 0 && dev.Connected;
                    dev.Fault = (w & 2) != 0;
                    dev.Door = (w & 4) != 0;
                }
            }
        }
        Dashboard.ConnectedCount = Dashboard.Devices.Count(d => d.Connected);

        var rows = new List<MeasurementEntity>();
        bool saveDb = (now - _lastDbSave).TotalSeconds >= Settings.DbSaveIntervalSec;
        foreach (var tag in Dashboard.Tags)
        {
            if (!Acquisition.Latest.TryGetValue(tag.Def.Name, out var sample)) continue;
            if (sample.Timestamp != tag.Timestamp)
            {
                tag.Update(sample.Value, sample.Timestamp);
                Dashboard.SampleCount++;
            }
            Alarms.Evaluate(tag);
            if (saveDb)
                rows.Add(new MeasurementEntity
                {
                    Timestamp = sample.Timestamp, Device = tag.Device.Name, Tag = tag.Def.Name,
                    TagName = tag.Def.DisplayName, Value = Math.Round(sample.Value, 4), Unit = tag.Def.Unit
                });
        }
        if (saveDb && rows.Count > 0)
        {
            _lastDbSave = now;
            _ = _storage.SaveMeasurementsAsync(rows);
        }

        foreach (var s in Dashboard.TempChart.Concat(Dashboard.ProcessChart))
            if (Acquisition.Latest.TryGetValue(s.TagName, out var v)) s.Add(now, v.Value);
        Dashboard.RaiseChartsUpdated();

        Dashboard.ActiveAlarmCount = Alarms.Active.Count(a => !a.IsCleared);
        Dashboard.DbSavedCount = _storage.SavedCount;
        Dashboard.UptimeText = (now - _startedAt).ToString(@"hh\:mm\:ss");
        Api.Tick();
        if (SelectedNav.Page == Api && !Api.IsSending) Api.RefreshPreview();
    }
}
