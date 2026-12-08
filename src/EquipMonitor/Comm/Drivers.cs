using System.IO;
using System.Globalization;
using System.IO.Ports;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using EquipMonitor.Models;
using ProtocolType = EquipMonitor.Models.ProtocolType;
using EquipMonitor.Simulation;
using NModbus;

namespace EquipMonitor.Comm;

/// <summary>장비 드라이버 공통 인터페이스. ReadAsync 는 태그이름 → 공학값 사전을 돌려준다.</summary>
public interface IDeviceDriver : IDisposable
{
    Task ConnectAsync(CancellationToken ct);
    Task<Dictionary<string, double>> ReadAsync(CancellationToken ct);
}

public static class DriverFactory
{
    public static IDeviceDriver Create(DeviceConfig cfg, CommLogger log, bool simulator, ProcessSimulator sim) => cfg.Protocol switch
    {
        ProtocolType.ModbusTcp => new ModbusTcpDriver(cfg, log),
        ProtocolType.ModbusRtu => new ModbusRtuDriver(cfg, log, simulator ? sim : null),
        ProtocolType.TcpClient => new TcpAsciiDriver(cfg, log),
        ProtocolType.Serial => new SerialAsciiDriver(cfg, log, simulator ? new VirtualScaleLink(sim) : new RealSerialLink(cfg)),
        _ => throw new NotSupportedException(cfg.Protocol.ToString())
    };

    /// <summary>Holding Register 배열을 태그 정의(주소, 스케일)에 따라 공학값으로 변환</summary>
    internal static Dictionary<string, double> MapRegisters(DeviceConfig cfg, int start, ushort[] regs)
    {
        var result = new Dictionary<string, double>();
        foreach (var t in cfg.Tags)
        {
            int idx = t.Address - start;
            if (idx < 0 || idx >= regs.Length) continue;
            result[t.Name] = t.IsStatusWord ? regs[idx] : regs[idx] * t.Scale;
        }
        return result;
    }

    internal static (ushort start, ushort count) RegisterRange(DeviceConfig cfg)
    {
        if (cfg.Tags.Count == 0) return (0, 1);
        int min = cfg.Tags.Min(t => t.Address), max = cfg.Tags.Max(t => t.Address);
        return ((ushort)min, (ushort)Math.Min(125, max - min + 1));
    }
}

/// <summary>Modbus TCP 마스터 (NModbus) — Function 03 Read Holding Registers</summary>
public sealed class ModbusTcpDriver : IDeviceDriver
{
    private readonly DeviceConfig _cfg;
    private readonly CommLogger _log;
    private TcpClient? _client;
    private LoggingStreamResource? _stream;
    private IModbusMaster? _master;

    public ModbusTcpDriver(DeviceConfig cfg, CommLogger log) { _cfg = cfg; _log = log; }

    public async Task ConnectAsync(CancellationToken ct)
    {
        _client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_cfg.TimeoutMs * 3);
        await _client.ConnectAsync(_cfg.IpAddress, _cfg.Port, timeout.Token);
        _stream = new LoggingStreamResource(new TcpStreamResource(_client), _log, _cfg.Name);
        _master = new ModbusFactory().CreateIpMaster(_stream);
        _master.Transport.ReadTimeout = _cfg.TimeoutMs;
        _master.Transport.WriteTimeout = _cfg.TimeoutMs;
        _master.Transport.Retries = 0;
    }

    public async Task<Dictionary<string, double>> ReadAsync(CancellationToken ct)
    {
        var (start, count) = DriverFactory.RegisterRange(_cfg);
        try
        {
            var regs = await Task.Run(() => _master!.ReadHoldingRegisters(_cfg.SlaveId, start, count), ct);
            return DriverFactory.MapRegisters(_cfg, start, regs);
        }
        finally
        {
            _stream?.FlushRx();
        }
    }

    public void Dispose()
    {
        _master?.Dispose();
        _client?.Dispose();
    }
}

/// <summary>Modbus RTU 마스터 (NModbus) — 실제 COM 포트 또는 가상 RTU 슬레이브</summary>
public sealed class ModbusRtuDriver : IDeviceDriver
{
    private readonly DeviceConfig _cfg;
    private readonly CommLogger _log;
    private readonly ProcessSimulator? _sim;
    private LoggingStreamResource? _stream;
    private IModbusMaster? _master;

    public ModbusRtuDriver(DeviceConfig cfg, CommLogger log, ProcessSimulator? sim) { _cfg = cfg; _log = log; _sim = sim; }

    public Task ConnectAsync(CancellationToken ct)
    {
        NModbus.IO.IStreamResource inner;
        if (_sim != null)
        {
            inner = new Simulation.VirtualRtuSlaveStream(_sim, _cfg.SlaveId);
        }
        else
        {
            var port = new SerialPort(_cfg.PortName, _cfg.BaudRate, _cfg.Parity, _cfg.DataBits, _cfg.StopBits);
            port.Open();
            inner = new SerialStreamResource(port);
        }
        _stream = new LoggingStreamResource(inner, _log, _cfg.Name);
        _master = new ModbusFactory().CreateRtuMaster(_stream);
        _master.Transport.ReadTimeout = _cfg.TimeoutMs;
        _master.Transport.WriteTimeout = _cfg.TimeoutMs;
        _master.Transport.Retries = 0;
        return Task.CompletedTask;
    }

    public async Task<Dictionary<string, double>> ReadAsync(CancellationToken ct)
    {
        var (start, count) = DriverFactory.RegisterRange(_cfg);
        try
        {
            var regs = await Task.Run(() => _master!.ReadHoldingRegisters(_cfg.SlaveId, start, count), ct);
            return DriverFactory.MapRegisters(_cfg, start, regs);
        }
        finally
        {
            _stream?.FlushRx();
        }
    }

    public void Dispose()
    {
        _master?.Dispose();
        _stream?.Dispose();
    }
}

/// <summary>
/// TCP/IP ASCII 장비 (예: 냉각기, 비전, 측정기). "RD\r\n" 요청 → "CT=18.20;CF=41.00;ST=RUN\r\n" 응답.
/// 태그의 Key 와 응답의 키를 매칭한다.
/// </summary>
public sealed class TcpAsciiDriver : IDeviceDriver
{
    private readonly DeviceConfig _cfg;
    private readonly CommLogger _log;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private readonly byte[] _buf = new byte[1024];

    public TcpAsciiDriver(DeviceConfig cfg, CommLogger log) { _cfg = cfg; _log = log; }

    public async Task ConnectAsync(CancellationToken ct)
    {
        _client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_cfg.TimeoutMs * 3);
        await _client.ConnectAsync(_cfg.IpAddress, _cfg.Port, timeout.Token);
        _stream = _client.GetStream();
    }

    public async Task<Dictionary<string, double>> ReadAsync(CancellationToken ct)
    {
        var req = Encoding.ASCII.GetBytes("RD\r\n");
        _log.LogBytes(_cfg.Name, CommDirection.TX, req);
        await _stream!.WriteAsync(req, ct);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_cfg.TimeoutMs);
        var line = new List<byte>();
        while (!line.Contains((byte)'\n'))
        {
            int n = await _stream.ReadAsync(_buf, timeout.Token);
            if (n == 0) throw new IOException("연결이 종료되었습니다");
            line.AddRange(_buf.AsSpan(0, n).ToArray());
        }
        _log.LogBytes(_cfg.Name, CommDirection.RX, line.ToArray());
        return Parse(Encoding.ASCII.GetString(line.ToArray()));
    }

    private Dictionary<string, double> Parse(string text)
    {
        var kv = text.Trim().Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
            .ToDictionary(p => p[0].Trim(), p => p[1].Trim(), StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, double>();
        foreach (var t in _cfg.Tags)
            if (kv.TryGetValue(t.Key, out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                result[t.Name] = v * t.Scale;
        return result;
    }

    public void Dispose() => _client?.Dispose();
}

/// <summary>
/// RS-232/485 ASCII 장비 (계근 인디케이터). "W?\r\n" 요청 → "ST,GS,+0123.45kg\r\n" 응답 파싱.
/// </summary>
public sealed partial class SerialAsciiDriver : IDeviceDriver
{
    private readonly DeviceConfig _cfg;
    private readonly CommLogger _log;
    private readonly ISerialLink _link;

    public SerialAsciiDriver(DeviceConfig cfg, CommLogger log, ISerialLink link) { _cfg = cfg; _log = log; _link = link; }

    public Task ConnectAsync(CancellationToken ct)
    {
        _link.Open();
        return Task.CompletedTask;
    }

    public Task<Dictionary<string, double>> ReadAsync(CancellationToken ct) => Task.Run(() =>
    {
        var req = Encoding.ASCII.GetBytes("W?\r\n");
        _log.LogBytes(_cfg.Name, CommDirection.TX, req);
        _link.Write(req);
        var resp = _link.ReadLine(_cfg.TimeoutMs);
        _log.LogBytes(_cfg.Name, CommDirection.RX, resp);

        var m = WeightRegex().Match(Encoding.ASCII.GetString(resp));
        if (!m.Success) throw new FormatException("계량기 응답 형식 오류");
        double weight = double.Parse(m.Groups["v"].Value, CultureInfo.InvariantCulture);
        var result = new Dictionary<string, double>();
        foreach (var t in _cfg.Tags) result[t.Name] = weight * t.Scale;
        return result;
    }, ct);

    [GeneratedRegex(@"(?<st>ST|US|OL),(?<m>GS|NT),(?<v>[+-]?\d+(\.\d+)?)")]
    private static partial Regex WeightRegex();

    public void Dispose() => _link.Dispose();
}
