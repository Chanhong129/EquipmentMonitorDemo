using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipMonitor.Services;
using EquipMonitor.Simulation;

namespace EquipMonitor.ViewModels;

/// <summary>REST API / MES 전송 예시 화면</summary>
public partial class ApiViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly RestApiService _rest;
    private DateTime _lastAutoSend = DateTime.MinValue;

    public ApiViewModel(MainViewModel main, RestApiService rest)
    {
        _main = main;
        _rest = rest;
        _url = main.Settings.RestUrl;
        _token = main.Settings.RestAuthToken;
        _autoSend = main.Settings.RestAutoSend;
        _intervalSec = main.Settings.RestIntervalSec;
    }

    public string[] Presets { get; } = ["https://httpbin.org/post", SimulatorHost.MesUrl];

    [ObservableProperty] private string _url;
    [ObservableProperty] private string _token;
    [ObservableProperty] private bool _autoSend;
    [ObservableProperty] private int _intervalSec;
    [ObservableProperty] private string _payloadPreview = "";
    [ObservableProperty] private string _responseText = "아직 전송하지 않았습니다.";
    [ObservableProperty] private string _resultSummary = "";
    [ObservableProperty] private bool _lastSuccess;
    [ObservableProperty] private bool _isSending;
    [ObservableProperty] private int _sentCount;
    [ObservableProperty] private int _failCount;

    public ObservableCollection<RestResult> SendHistory { get; } = new();

    partial void OnUrlChanged(string value) => _main.Settings.RestUrl = value;
    partial void OnTokenChanged(string value) => _main.Settings.RestAuthToken = value;
    partial void OnAutoSendChanged(bool value) => _main.Settings.RestAutoSend = value;
    partial void OnIntervalSecChanged(int value) => _main.Settings.RestIntervalSec = Math.Max(1, value);

    [RelayCommand]
    private void UsePreset(string url) => Url = url;

    /// <summary>현재 값을 MES 전송용 JSON 으로 만든다.</summary>
    public string BuildPayload()
    {
        var payload = new
        {
            line = _main.Settings.LineName,
            timestamp = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz"),
            source = "EquipMonitorPro",
            simulator = _main.Settings.SimulatorMode,
            activeAlarms = _main.Alarms.Active.Count(a => !a.IsCleared),
            devices = _main.Dashboard.Devices.Select(d => new
            {
                id = d.Config.Id,
                name = d.Config.Name,
                protocol = d.Config.ProtocolLabel,
                online = d.Connected,
                tags = _main.Dashboard.Tags.Where(t => t.Device == d.Config && t.HasValue).Select(t => new
                {
                    tag = t.Def.Name,
                    name = t.Def.DisplayName,
                    value = Math.Round(t.Value, 3),
                    unit = t.Def.Unit,
                    state = t.State.ToString().ToUpperInvariant()
                })
            })
        };
        return JsonSerializer.Serialize(payload, RestApiService.JsonOptions);
    }

    public void RefreshPreview() => PayloadPreview = BuildPayload();

    public void Tick()
    {
        if (AutoSend && _main.IsRunning && !IsSending && (DateTime.Now - _lastAutoSend).TotalSeconds >= Math.Max(1, IntervalSec))
        {
            _lastAutoSend = DateTime.Now;
            _ = Send();
        }
    }

    [RelayCommand]
    public async Task<RestResult?> Send()
    {
        if (IsSending) return null;
        IsSending = true;
        try
        {
            var json = BuildPayload();
            PayloadPreview = json;
            ResultSummary = "전송 중...";
            var r = await _rest.PostJsonAsync(Url, json, Token);
            LastSuccess = r.Success;
            ResultSummary = $"HTTP {r.Summary}";
            ResponseText = r.Body;
            if (r.Success) SentCount++; else FailCount++;
            SendHistory.Insert(0, r);
            while (SendHistory.Count > 50) SendHistory.RemoveAt(SendHistory.Count - 1);
            return r;
        }
        finally
        {
            IsSending = false;
        }
    }
}
