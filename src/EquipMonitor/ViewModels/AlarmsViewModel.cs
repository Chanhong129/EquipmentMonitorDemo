using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipMonitor.Data;
using EquipMonitor.Services;

namespace EquipMonitor.ViewModels;

/// <summary>
/// 알람 관리: 상/하한 비교(히스테리시스 적용), 통신 끊김 알람, 확인(ACK), 이력, DB 저장.
/// 활성 목록에는 "복귀 + 확인" 이 모두 끝나기 전까지 남는다.
/// </summary>
public partial class AlarmsViewModel : ObservableObject
{
    private readonly StorageService _storage;
    private readonly Dictionary<string, AlarmItemViewModel> _openByKey = new();

    public AlarmsViewModel(StorageService storage) => _storage = storage;

    public ObservableCollection<AlarmItemViewModel> Active { get; } = new();
    public ObservableCollection<AlarmItemViewModel> History { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcknowledgeCommand))]
    private AlarmItemViewModel? _selectedActive;

    [ObservableProperty] private int _unackedCount;
    [ObservableProperty] private int _totalToday;

    public event Action<AlarmItemViewModel>? AlarmRaised;

    /// <summary>태그 값을 한계와 비교해서 상태를 갱신한다.</summary>
    public void Evaluate(TagValueViewModel tag)
    {
        if (!tag.HasValue || tag.Def.IsStatusWord) return;
        var d = tag.Def;
        double v = tag.Value;
        var newState = tag.State is TagState.NoData ? TagState.Normal : tag.State;

        // 히스테리시스: 한계값의 1% 만큼 되돌아와야 복귀
        if (d.HighLimit is { } hi)
        {
            double band = Math.Abs(hi) * 0.01;
            if (v > hi) newState = TagState.High;
            else if (newState == TagState.High && v < hi - band) newState = TagState.Normal;
        }
        if (d.LowLimit is { } lo && newState != TagState.High)
        {
            double band = Math.Abs(lo) * 0.01;
            if (v < lo) newState = TagState.Low;
            else if (newState == TagState.Low && v > lo + band) newState = TagState.Normal;
        }

        if (newState == tag.State) return;
        var old = tag.State;
        tag.State = newState;

        if (old is TagState.High or TagState.Low) Close(d.Name);
        if (newState is TagState.High)
            Raise(d.Name, tag.Device.Name, d.DisplayName, "HIGH", $"{d.DisplayName} 상한 초과 ({v.ToString(d.Format)} {d.Unit} > {HiText(d)})", v, d.HighLimit);
        else if (newState is TagState.Low)
            Raise(d.Name, tag.Device.Name, d.DisplayName, "LOW", $"{d.DisplayName} 하한 미달 ({v.ToString(d.Format)} {d.Unit} < {LoText(d)})", v, d.LowLimit);

        static string HiText(Models.TagDefinition d) => d.HighLimit?.ToString(d.Format) ?? "";
        static string LoText(Models.TagDefinition d) => d.LowLimit?.ToString(d.Format) ?? "";
    }

    public void EvaluateComm(DeviceStatusViewModel dev)
    {
        string key = "COMM:" + dev.Config.Id;
        bool lost = !dev.Connected && dev.ErrorCount > 0;
        if (lost && !_openByKey.ContainsKey(key))
            Raise(key, dev.Config.Name, "통신", "COMM", $"{dev.Config.Name} 통신 끊김 — {dev.LastError}", 0, null);
        else if (!lost && dev.Connected && _openByKey.ContainsKey(key))
            Close(key);
    }

    private void Raise(string key, string device, string tag, string type, string message, double value, double? limit)
    {
        var e = new AlarmEntity
        {
            Id = Guid.NewGuid(), RaisedAt = DateTime.Now, Device = device, Tag = tag,
            Type = type, Message = message, Value = Math.Round(value, 3), Limit = limit
        };
        var vm = new AlarmItemViewModel(e);
        _openByKey[key] = vm;
        Active.Insert(0, vm);
        History.Insert(0, vm);
        if (History.Count > 1000) History.RemoveAt(History.Count - 1);
        TotalToday++;
        UpdateCounts();
        _ = _storage.UpsertAlarmAsync(e);
        AlarmRaised?.Invoke(vm);
    }

    private void Close(string key)
    {
        if (!_openByKey.Remove(key, out var vm)) return;
        vm.Clear();
        _ = _storage.UpsertAlarmAsync(vm.Entity);
        if (vm.IsAcked) Active.Remove(vm);
        UpdateCounts();
    }

    private bool CanAck() => SelectedActive is { IsAcked: false };

    [RelayCommand(CanExecute = nameof(CanAck))]
    private void Acknowledge()
    {
        if (SelectedActive != null) Ack(SelectedActive);
    }

    [RelayCommand]
    public void AcknowledgeAll()
    {
        foreach (var a in Active.ToList()) Ack(a);
    }

    public void Ack(AlarmItemViewModel a)
    {
        a.Acknowledge();
        _ = _storage.UpsertAlarmAsync(a.Entity);
        if (a.IsCleared) Active.Remove(a);
        UpdateCounts();
        AcknowledgeCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ClearHistoryView() => History.Clear();

    public void ResetRuntime()
    {
        _openByKey.Clear();
    }

    private void UpdateCounts() => UnackedCount = Active.Count(a => !a.IsAcked);
}
