using System.Collections.ObjectModel;
using System.IO.Ports;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipMonitor.Models;
using EquipMonitor.Services;

namespace EquipMonitor.ViewModels;

public partial class ConnectionViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public ConnectionViewModel(MainViewModel main)
    {
        _main = main;
        Devices = new ObservableCollection<DeviceConfig>(main.Settings.Devices);
        SelectedDevice = Devices.FirstOrDefault();
        RefreshPorts();
    }

    public ObservableCollection<DeviceConfig> Devices { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveDeviceCommand), nameof(TestConnectionCommand), nameof(AddTagCommand))]
    private DeviceConfig? _selectedDevice;

    [ObservableProperty] private TagDefinition? _selectedTag;

    partial void OnSelectedDeviceChanged(DeviceConfig? value)
    {
        // 설정에 저장된 포트가 목록에 없으면 추가 (콤보박스가 값을 지우지 않도록)
        if (value != null && !string.IsNullOrEmpty(value.PortName) && !PortNames.Contains(value.PortName))
            PortNames.Add(value.PortName);
    }
    [ObservableProperty] private string _testResult = "";
    [ObservableProperty] private bool _isTesting;
    [ObservableProperty] private string _saveMessage = "";

    public bool SimulatorMode
    {
        get => _main.Settings.SimulatorMode;
        set
        {
            if (_main.Settings.SimulatorMode == value) return;
            _main.Settings.SimulatorMode = value;
            OnPropertyChanged();
            _main.NotifySimulatorChanged();
        }
    }

    public bool IsEditable => !_main.IsRunning;
    public void NotifyRunningChanged() => OnPropertyChanged(nameof(IsEditable));

    public ProtocolType[] Protocols { get; } = Enum.GetValues<ProtocolType>();
    public int[] BaudRates { get; } = [1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200];
    public Parity[] Parities { get; } = Enum.GetValues<Parity>();
    public int[] DataBitsList { get; } = [7, 8];
    public StopBits[] StopBitsList { get; } = [StopBits.One, StopBits.OnePointFive, StopBits.Two];
    public ObservableCollection<string> PortNames { get; } = new();

    [RelayCommand]
    private void RefreshPorts()
    {
        var keep = SelectedDevice?.PortName;
        PortNames.Clear();
        foreach (var p in SerialPort.GetPortNames().Concat(["COM1", "COM2", "COM3", "COM4"]).Distinct().OrderBy(p => p.Length).ThenBy(p => p))
            PortNames.Add(p);
        if (!string.IsNullOrEmpty(keep) && !PortNames.Contains(keep)) PortNames.Add(keep);
    }

    [RelayCommand]
    private void AddDevice()
    {
        var d = new DeviceConfig { Name = $"DEVICE-{Devices.Count + 1:00}", Protocol = ProtocolType.ModbusTcp, Port = 502 };
        d.Tags.Add(new TagDefinition { Name = $"{d.Id}.Value1", DisplayName = "값 1", Unit = "", Address = 0, Scale = 1, DisplayMax = 1000 });
        Devices.Add(d);
        _main.Settings.Devices.Add(d);
        SelectedDevice = d;
    }

    private bool HasSelection() => SelectedDevice != null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void RemoveDevice()
    {
        if (SelectedDevice == null) return;
        if (MessageBox.Show($"'{SelectedDevice.Name}' 장비를 삭제할까요?", "장비 삭제", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _main.Settings.Devices.Remove(SelectedDevice);
        Devices.Remove(SelectedDevice);
        SelectedDevice = Devices.FirstOrDefault();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void AddTag()
    {
        if (SelectedDevice == null) return;
        int next = SelectedDevice.Tags.Count == 0 ? 0 : SelectedDevice.Tags.Max(t => t.Address) + 1;
        SelectedDevice.Tags.Add(new TagDefinition
        {
            Name = $"{SelectedDevice.Id}.Tag{SelectedDevice.Tags.Count + 1}",
            DisplayName = $"태그 {SelectedDevice.Tags.Count + 1}",
            Address = next, Scale = 1, DisplayMax = 1000
        });
    }

    [RelayCommand]
    private void RemoveTag()
    {
        if (SelectedDevice != null && SelectedTag != null) SelectedDevice.Tags.Remove(SelectedTag);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task TestConnection()
    {
        if (SelectedDevice == null) return;
        IsTesting = true;
        TestResult = "연결 테스트 중...";
        TestResult = await _main.Acquisition.TestAsync(SelectedDevice, SimulatorMode);
        IsTesting = false;
    }

    [RelayCommand]
    private void Save()
    {
        try
        {
            _main.SaveSettings();
            SaveMessage = $"저장됨 {DateTime.Now:HH:mm:ss} — {_main.SettingsPath}";
        }
        catch (Exception ex)
        {
            SaveMessage = "저장 실패: " + ex.Message;
        }
    }

    [RelayCommand]
    private void ResetDefaults()
    {
        if (MessageBox.Show("기본 장비 구성(시뮬레이터 4종)으로 되돌릴까요?", "초기화", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var def = SettingsService.CreateDefault();
        _main.Settings.Devices.Clear();
        _main.Settings.Devices.AddRange(def.Devices);
        Devices.Clear();
        foreach (var d in def.Devices) Devices.Add(d);
        SelectedDevice = Devices.FirstOrDefault();
    }
}
