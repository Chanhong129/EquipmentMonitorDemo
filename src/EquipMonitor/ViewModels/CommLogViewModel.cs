using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipMonitor.Models;

namespace EquipMonitor.ViewModels;

public partial class CommLogViewModel : ObservableObject
{
    public const int MaxEntries = 800;
    private readonly List<CommLogEntry> _all = new();

    public ObservableCollection<CommLogEntry> Entries { get; } = new();
    public ObservableCollection<string> DeviceFilters { get; } = new() { "전체" };

    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private string _selectedFilter = "전체";
    [ObservableProperty] private bool _showInfo = true;
    [ObservableProperty] private long _txBytes;
    [ObservableProperty] private long _rxBytes;
    [ObservableProperty] private int _errorCount;
    [ObservableProperty] private CommLogEntry? _selectedEntry;

    partial void OnSelectedFilterChanged(string value) => Rebuild();
    partial void OnShowInfoChanged(bool value) => Rebuild();

    public void Append(IReadOnlyList<CommLogEntry> items)
    {
        foreach (var e in items)
        {
            if (e.Direction == CommDirection.ERR) ErrorCount++;
            if (!DeviceFilters.Contains(e.Device)) DeviceFilters.Add(e.Device);
        }
        if (IsPaused) return;
        _all.AddRange(items);
        if (_all.Count > MaxEntries * 3) _all.RemoveRange(0, _all.Count - MaxEntries * 3);
        foreach (var e in items.Where(Match))
        {
            Entries.Insert(0, e);
        }
        while (Entries.Count > MaxEntries) Entries.RemoveAt(Entries.Count - 1);
    }

    private bool Match(CommLogEntry e) =>
        (SelectedFilter == "전체" || e.Device == SelectedFilter) &&
        (ShowInfo || e.Direction is CommDirection.TX or CommDirection.RX or CommDirection.ERR);

    private void Rebuild()
    {
        Entries.Clear();
        foreach (var e in _all.Where(Match).Reverse().Take(MaxEntries)) Entries.Add(e);
    }

    [RelayCommand]
    private void Clear()
    {
        _all.Clear();
        Entries.Clear();
        ErrorCount = 0;
    }

    [RelayCommand]
    private void TogglePause() => IsPaused = !IsPaused;
}
