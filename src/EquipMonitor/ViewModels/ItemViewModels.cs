using CommunityToolkit.Mvvm.ComponentModel;
using EquipMonitor.Data;
using EquipMonitor.Models;
using EquipMonitor.Services;

namespace EquipMonitor.ViewModels;

public enum TagState { NoData, Normal, High, Low }

/// <summary>대시보드 카드 1개 = 태그 1개</summary>
public partial class TagValueViewModel : ObservableObject
{
    public TagDefinition Def { get; }
    public DeviceConfig Device { get; }

    public TagValueViewModel(TagDefinition def, DeviceConfig device)
    {
        Def = def;
        Device = device;
    }

    [ObservableProperty] private double _value;
    [ObservableProperty] private bool _hasValue;
    [ObservableProperty] private TagState _state = TagState.NoData;
    [ObservableProperty] private DateTime _timestamp;
    [ObservableProperty] private double _min = double.NaN;
    [ObservableProperty] private double _max = double.NaN;

    public string ValueText => HasValue ? Value.ToString(Def.Format) : "--";
    public bool IsAlarm => State is TagState.High or TagState.Low;
    public double Percent => HasValue && Def.DisplayMax > Def.DisplayMin
        ? Math.Clamp((Value - Def.DisplayMin) / (Def.DisplayMax - Def.DisplayMin) * 100, 0, 100) : 0;

    public string LimitText
    {
        get
        {
            var parts = new List<string>();
            if (Def.LowLimit is { } lo) parts.Add($"L {lo.ToString(Def.Format)}");
            if (Def.HighLimit is { } hi) parts.Add($"H {hi.ToString(Def.Format)}");
            return parts.Count == 0 ? "알람 없음" : string.Join("  ·  ", parts);
        }
    }

    public string MinMaxText => double.IsNaN(Min) ? "" : $"min {Min.ToString(Def.Format)} / max {Max.ToString(Def.Format)}";

    public void Update(double v, DateTime ts)
    {
        Value = v;
        Timestamp = ts;
        HasValue = true;
        Min = double.IsNaN(Min) ? v : Math.Min(Min, v);
        Max = double.IsNaN(Max) ? v : Math.Max(Max, v);
        OnPropertyChanged(nameof(ValueText));
        OnPropertyChanged(nameof(Percent));
        OnPropertyChanged(nameof(MinMaxText));
    }

    partial void OnStateChanged(TagState value) => OnPropertyChanged(nameof(IsAlarm));
}

/// <summary>장비 상태 패널 1줄</summary>
public partial class DeviceStatusViewModel : ObservableObject
{
    public DeviceRuntime Runtime { get; }
    public DeviceConfig Config => Runtime.Config;

    public DeviceStatusViewModel(DeviceRuntime rt) => Runtime = rt;

    [ObservableProperty] private bool _connected;
    [ObservableProperty] private long _pollCount;
    [ObservableProperty] private long _errorCount;
    [ObservableProperty] private string _lastError = "";
    [ObservableProperty] private string _responseText = "";
    [ObservableProperty] private string _lastUpdateText = "-";
    [ObservableProperty] private bool _hasStatusWord;
    [ObservableProperty] private bool _run;
    [ObservableProperty] private bool _fault;
    [ObservableProperty] private bool _door;

    public string StateText => Connected ? "ONLINE" : (string.IsNullOrEmpty(LastError) ? "CONNECTING" : "OFFLINE");

    partial void OnConnectedChanged(bool value) => OnPropertyChanged(nameof(StateText));
    partial void OnLastErrorChanged(string value) => OnPropertyChanged(nameof(StateText));

    public void Refresh()
    {
        Connected = Runtime.Connected;
        PollCount = Interlocked.Read(ref Runtime.PollCount);
        ErrorCount = Interlocked.Read(ref Runtime.ErrorCount);
        LastError = Runtime.LastError;
        ResponseText = Runtime.PollCount > 0 ? $"{Runtime.LastResponseMs:0} ms" : "-";
        LastUpdateText = Runtime.LastUpdate == default ? "-" : Runtime.LastUpdate.ToString("HH:mm:ss");
    }
}

/// <summary>알람 1건 (활성/확인/해제 상태 관리)</summary>
public partial class AlarmItemViewModel : ObservableObject
{
    public AlarmEntity Entity { get; }

    public AlarmItemViewModel(AlarmEntity e) => Entity = e;

    public Guid Id => Entity.Id;
    public DateTime RaisedAt => Entity.RaisedAt;
    public string Device => Entity.Device;
    public string Tag => Entity.Tag;
    public string Type => Entity.Type;
    public string Message => Entity.Message;
    public double Value => Entity.Value;
    public double? Limit => Entity.Limit;
    public DateTime? AckAt => Entity.AckAt;
    public DateTime? ClearedAt => Entity.ClearedAt;

    public bool IsAcked => Entity.AckAt != null;
    public bool IsCleared => Entity.ClearedAt != null;

    public string StateText => (IsCleared, IsAcked) switch
    {
        (false, false) => "발생",
        (false, true) => "확인됨",
        (true, false) => "복귀(미확인)",
        _ => "종료"
    };

    public string Severity => Entity.Type == "COMM" ? "통신" : Entity.Type == "HIGH" ? "상한" : "하한";

    public void Acknowledge()
    {
        if (IsAcked) return;
        Entity.AckAt = DateTime.Now;
        Changed();
    }

    public void Clear()
    {
        if (IsCleared) return;
        Entity.ClearedAt = DateTime.Now;
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(IsAcked));
        OnPropertyChanged(nameof(IsCleared));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(AckAt));
        OnPropertyChanged(nameof(ClearedAt));
    }
}

/// <summary>실시간 트렌드 차트 시리즈 (최근 N개 포인트 링버퍼)</summary>
public class ChartSeries
{
    public required string TagName { get; init; }
    public required string Label { get; init; }
    public required string ColorHex { get; init; }
    public List<double> Xs { get; } = new();
    public List<double> Ys { get; } = new();
    public const int Capacity = 600;

    public void Add(DateTime t, double y)
    {
        Xs.Add(t.ToOADate());
        Ys.Add(y);
        if (Xs.Count > Capacity)
        {
            Xs.RemoveAt(0);
            Ys.RemoveAt(0);
        }
    }
}
