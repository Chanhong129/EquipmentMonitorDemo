using System.Collections.ObjectModel;
using System.IO.Ports;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace EquipMonitor.Models;

/// <summary>장비 통신 방식</summary>
public enum ProtocolType
{
    ModbusTcp,
    ModbusRtu,
    TcpClient,
    Serial
}

/// <summary>태그(측정 포인트) 정의. Modbus는 Address, ASCII 프로토콜은 Key 를 사용한다.</summary>
public partial class TagDefinition : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _displayName = "";
    [ObservableProperty] private string _unit = "";
    [ObservableProperty] private int _address;
    [ObservableProperty] private string _key = "";
    [ObservableProperty] private double _scale = 1;
    [ObservableProperty] private double? _lowLimit;
    [ObservableProperty] private double? _highLimit;
    [ObservableProperty] private double _displayMin;
    [ObservableProperty] private double _displayMax = 100;
    [ObservableProperty] private bool _isStatusWord;
    [ObservableProperty] private string _format = "F1";

    public TagDefinition Clone() => (TagDefinition)MemberwiseClone();
}

/// <summary>장비 1대의 연결 설정</summary>
public partial class DeviceConfig : ObservableObject
{
    [ObservableProperty] private string _id = Guid.NewGuid().ToString("N")[..8];
    [ObservableProperty] private string _name = "새 장비";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private ProtocolType _protocol = ProtocolType.ModbusTcp;
    [ObservableProperty] private bool _enabled = true;

    // TCP/IP
    [ObservableProperty] private string _ipAddress = "127.0.0.1";
    [ObservableProperty] private int _port = 502;

    // Serial (RS-232/485)
    [ObservableProperty] private string _portName = "COM1";
    [ObservableProperty] private int _baudRate = 9600;
    [ObservableProperty] private Parity _parity = Parity.None;
    [ObservableProperty] private int _dataBits = 8;
    [ObservableProperty] private StopBits _stopBits = StopBits.One;

    // Modbus
    [ObservableProperty] private byte _slaveId = 1;

    [ObservableProperty] private int _pollIntervalMs = 500;
    [ObservableProperty] private int _timeoutMs = 1000;

    public ObservableCollection<TagDefinition> Tags { get; set; } = new();

    [JsonIgnore]
    public bool IsSerial => Protocol is ProtocolType.Serial or ProtocolType.ModbusRtu;

    [JsonIgnore]
    public string Endpoint => IsSerial
        ? $"{PortName} · {BaudRate} {DataBits}{ParityChar(Parity)}{(StopBits == StopBits.Two ? 2 : 1)}"
        : $"{IpAddress}:{Port}";

    [JsonIgnore]
    public string ProtocolLabel => ProtocolText(Protocol);

    public static string ProtocolText(ProtocolType p) => p switch
    {
        ProtocolType.ModbusTcp => "Modbus TCP",
        ProtocolType.ModbusRtu => "Modbus RTU (RS-485)",
        ProtocolType.TcpClient => "TCP/IP Client",
        ProtocolType.Serial => "Serial (RS-232/485)",
        _ => p.ToString()
    };

    private static string ParityChar(Parity p) => p switch
    {
        Parity.Even => "E",
        Parity.Odd => "O",
        Parity.Mark => "M",
        Parity.Space => "S",
        _ => "N"
    };

    partial void OnProtocolChanged(ProtocolType value)
    {
        OnPropertyChanged(nameof(IsSerial));
        OnPropertyChanged(nameof(Endpoint));
        OnPropertyChanged(nameof(ProtocolLabel));
    }

    partial void OnIpAddressChanged(string value) => OnPropertyChanged(nameof(Endpoint));
    partial void OnPortChanged(int value) => OnPropertyChanged(nameof(Endpoint));
    partial void OnPortNameChanged(string value) => OnPropertyChanged(nameof(Endpoint));
    partial void OnBaudRateChanged(int value) => OnPropertyChanged(nameof(Endpoint));
    partial void OnParityChanged(Parity value) => OnPropertyChanged(nameof(Endpoint));
    partial void OnDataBitsChanged(int value) => OnPropertyChanged(nameof(Endpoint));
    partial void OnStopBitsChanged(StopBits value) => OnPropertyChanged(nameof(Endpoint));
}

/// <summary>앱 전체 설정 (JSON 파일로 저장)</summary>
public class AppSettings
{
    public string LineName { get; set; } = "LINE-A";
    public bool SimulatorMode { get; set; } = true;
    public string RestUrl { get; set; } = "https://httpbin.org/post";
    public string RestAuthToken { get; set; } = "";
    public bool RestAutoSend { get; set; }
    public int RestIntervalSec { get; set; } = 10;
    public int DbSaveIntervalSec { get; set; } = 1;
    public List<DeviceConfig> Devices { get; set; } = new();
}

public enum CommDirection { TX, RX, INFO, ERR }

public record CommLogEntry(DateTime Timestamp, string Device, CommDirection Direction, string Hex, string Ascii, int Length)
{
    public string TimeText => Timestamp.ToString("HH:mm:ss.fff");
}

public enum AlarmType { High, Low, Comm }
