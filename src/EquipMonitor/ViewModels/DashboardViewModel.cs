using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace EquipMonitor.ViewModels;

public partial class DashboardViewModel : ObservableObject
{
    public ObservableCollection<TagValueViewModel> Tags { get; } = new();
    public ObservableCollection<DeviceStatusViewModel> Devices { get; } = new();

    /// <summary>차트1: 온도 계열, 차트2: 압력/진동/전류 계열</summary>
    public List<ChartSeries> TempChart { get; } = new();
    public List<ChartSeries> ProcessChart { get; } = new();

    public event EventHandler? ChartsUpdated;

    [ObservableProperty] private int _connectedCount;
    [ObservableProperty] private int _deviceCount;
    [ObservableProperty] private int _activeAlarmCount;
    [ObservableProperty] private long _sampleCount;
    [ObservableProperty] private long _dbSavedCount;
    [ObservableProperty] private string _uptimeText = "00:00:00";
    [ObservableProperty] private string _commRateText = "0 B/s";

    public void RaiseChartsUpdated() => ChartsUpdated?.Invoke(this, EventArgs.Empty);

    public void ResetCharts()
    {
        TempChart.Clear();
        ProcessChart.Clear();
        TempChart.Add(new ChartSeries { TagName = "PLC01.Temp", Label = "Mold Temp (°C)", ColorHex = "#FF7A45" });
        TempChart.Add(new ChartSeries { TagName = "PLC01.Flow", Label = "Cooling Flow (L/min)", ColorHex = "#36CFC9" });
        TempChart.Add(new ChartSeries { TagName = "CHL02.CoolTemp", Label = "Chiller Temp (°C)", ColorHex = "#597EF7" });
        TempChart.Add(new ChartSeries { TagName = "CHL02.CoolFlow", Label = "Chiller Flow (L/min)", ColorHex = "#9254DE" });
        ProcessChart.Add(new ChartSeries { TagName = "PLC01.Pressure", Label = "Pressure (bar)", ColorHex = "#FFC53D" });
        ProcessChart.Add(new ChartSeries { TagName = "PLC01.Vibration", Label = "Vibration (mm/s)", ColorHex = "#F759AB" });
        ProcessChart.Add(new ChartSeries { TagName = "INV04.Current", Label = "Inverter Current (A)", ColorHex = "#73D13D" });
    }
}
