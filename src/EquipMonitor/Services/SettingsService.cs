using System.IO;
using System.IO.Ports;
using System.Text.Json;
using System.Text.Json.Serialization;
using EquipMonitor.Models;

namespace EquipMonitor.Services;

/// <summary>설정 파일(JSON) 로드/저장과 기본 장비 구성</summary>
public class SettingsService
{
    public static string DataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EquipMonitorDemo");

    public string SettingsPath => Path.Combine(DataFolder, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), JsonOptions);
                if (s is { Devices.Count: > 0 }) return s;
            }
        }
        catch
        {
            // 손상된 설정 파일은 무시하고 기본값 사용
        }
        return CreateDefault();
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(DataFolder);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, JsonOptions));
    }

    /// <summary>시뮬레이터와 바로 연결되는 4종 장비 기본 구성</summary>
    public static AppSettings CreateDefault() => new()
    {
        Devices =
        {
            new DeviceConfig
            {
                Id = "PLC01", Name = "PLC-01 사출성형기", Description = "메인 설비 PLC (Holding Register 40001~)",
                Protocol = ProtocolType.ModbusTcp, IpAddress = "127.0.0.1", Port = 5020, SlaveId = 1, PollIntervalMs = 500,
                Tags =
                {
                    Tag("PLC01.Temp", "금형 온도", "°C", address: 0, scale: 0.1, lo: null, hi: 85, min: 0, max: 120),
                    Tag("PLC01.Pressure", "유압 압력", "bar", address: 1, scale: 0.01, lo: 2.0, hi: 7.5, min: 0, max: 10, fmt: "F2"),
                    Tag("PLC01.Flow", "냉각수 유량", "L/min", address: 2, scale: 0.1, lo: 20, hi: null, min: 0, max: 80),
                    Tag("PLC01.Rpm", "스핀들 모터", "rpm", address: 3, scale: 1, lo: null, hi: 1750, min: 0, max: 2000, fmt: "F0"),
                    Tag("PLC01.Vibration", "진동", "mm/s", address: 4, scale: 0.01, lo: null, hi: 7.1, min: 0, max: 12, fmt: "F2"),
                    new TagDefinition { Name = "PLC01.Status", DisplayName = "상태 워드", Address = 5, IsStatusWord = true, Format = "F0", DisplayMax = 65535 }
                }
            },
            new DeviceConfig
            {
                Id = "CHL02", Name = "CHILLER-02 냉각기", Description = "TCP/IP ASCII 프로토콜 (RD → CT=..;CF=..)",
                Protocol = ProtocolType.TcpClient, IpAddress = "127.0.0.1", Port = 5021, PollIntervalMs = 1000,
                Tags =
                {
                    Tag("CHL02.CoolTemp", "냉각수 온도", "°C", key: "CT", lo: null, hi: 25, min: 0, max: 40),
                    Tag("CHL02.CoolFlow", "순환 유량", "L/min", key: "CF", lo: 30, hi: null, min: 0, max: 60)
                }
            },
            new DeviceConfig
            {
                Id = "SCL03", Name = "SCALE-03 계량기", Description = "RS-485 계근 인디케이터 (ST,GS,+0000.00kg)",
                Protocol = ProtocolType.Serial, PortName = "COM3", BaudRate = 9600, Parity = Parity.None, DataBits = 8, StopBits = StopBits.One,
                PollIntervalMs = 500,
                Tags =
                {
                    Tag("SCL03.Weight", "호퍼 중량", "kg", key: "WT", lo: null, hi: 1050, min: 0, max: 1200, fmt: "F1")
                }
            },
            new DeviceConfig
            {
                Id = "INV04", Name = "INVERTER-04 인버터", Description = "Modbus RTU 인버터 (Slave 2)",
                Protocol = ProtocolType.ModbusRtu, PortName = "COM4", BaudRate = 19200, Parity = Parity.Even, SlaveId = 2,
                PollIntervalMs = 500,
                Tags =
                {
                    Tag("INV04.Freq", "출력 주파수", "Hz", address: 0, scale: 0.01, lo: null, hi: 60, min: 0, max: 70, fmt: "F2"),
                    Tag("INV04.Current", "출력 전류", "A", address: 1, scale: 0.1, lo: null, hi: 18, min: 0, max: 25)
                }
            }
        }
    };

    private static TagDefinition Tag(string name, string display, string unit, int address = 0, string key = "",
        double scale = 1, double? lo = null, double? hi = null, double min = 0, double max = 100, string fmt = "F1") => new()
    {
        Name = name, DisplayName = display, Unit = unit, Address = address, Key = key, Scale = scale,
        LowLimit = lo, HighLimit = hi, DisplayMin = min, DisplayMax = max, Format = fmt
    };
}
