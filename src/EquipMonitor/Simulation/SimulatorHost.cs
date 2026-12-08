using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using EquipMonitor.Comm;
using EquipMonitor.Models;
using NModbus;

namespace EquipMonitor.Simulation;

/// <summary>
/// 시뮬레이터 모드에서 PC 내부에 가상 장비 서버들을 띄운다.
///  - Modbus TCP 슬레이브 (127.0.0.1:5020, NModbus 실제 슬레이브)
///  - TCP/IP ASCII 냉각기 서버 (127.0.0.1:5021)
///  - Mock MES REST 서버 (http://localhost:5080/api/mes/)
/// </summary>
public sealed class SimulatorHost : IDisposable
{
    public const int ModbusPort = 5020;
    public const int ChillerPort = 5021;
    public const int MesPort = 5080;
    public static string MesUrl => $"http://localhost:{MesPort}/api/mes/measurements";

    private readonly ProcessSimulator _sim;
    private readonly CommLogger _log;
    private CancellationTokenSource? _cts;
    private TcpListener? _modbusListener;
    private IModbusSlaveNetwork? _modbusNetwork;
    private TcpListener? _chillerListener;
    private HttpListener? _http;
    private readonly List<Task> _tasks = new();

    public bool IsRunning => _cts != null;

    public SimulatorHost(ProcessSimulator sim, CommLogger log)
    {
        _sim = sim;
        _log = log;
    }

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        StartModbus(ct);
        StartChiller(ct);
        StartMes(ct);
    }

    private void StartModbus(CancellationToken ct)
    {
        try
        {
            _modbusListener = new TcpListener(IPAddress.Loopback, ModbusPort);
            _modbusListener.Start();
            var factory = new ModbusFactory();
            _modbusNetwork = factory.CreateSlaveNetwork(_modbusListener);
            var slave = factory.CreateSlave(1);
            _modbusNetwork.AddSlave(slave);
            slave.DataStore.HoldingRegisters.WritePoints(0, _sim.GetPlcRegisters());
            _tasks.Add(_modbusNetwork.ListenAsync(ct));
            _tasks.Add(Task.Run(async () =>
            {
                while (!ct.IsCancellationRequested)
                {
                    slave.DataStore.HoldingRegisters.WritePoints(0, _sim.GetPlcRegisters());
                    await Task.Delay(200, ct).ConfigureAwait(false);
                }
            }, ct));
            _log.LogText("SIMULATOR", CommDirection.INFO, $"가상 Modbus TCP 슬레이브 시작 127.0.0.1:{ModbusPort} (Unit 1)");
        }
        catch (Exception ex)
        {
            _log.LogText("SIMULATOR", CommDirection.ERR, $"Modbus 시뮬레이터 시작 실패: {ex.Message}");
        }
    }

    private void StartChiller(CancellationToken ct)
    {
        try
        {
            _chillerListener = new TcpListener(IPAddress.Loopback, ChillerPort);
            _chillerListener.Start();
            _tasks.Add(Task.Run(async () =>
            {
                while (!ct.IsCancellationRequested)
                {
                    var client = await _chillerListener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                    _ = Task.Run(() => ServeChiller(client, ct), ct);
                }
            }, ct));
            _log.LogText("SIMULATOR", CommDirection.INFO, $"가상 냉각기 TCP 서버 시작 127.0.0.1:{ChillerPort}");
        }
        catch (Exception ex)
        {
            _log.LogText("SIMULATOR", CommDirection.ERR, $"냉각기 시뮬레이터 시작 실패: {ex.Message}");
        }
    }

    private async Task ServeChiller(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                while (!ct.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line == null) break;
                    if (!line.Trim().Equals("RD", StringComparison.OrdinalIgnoreCase)) continue;
                    var inv = CultureInfo.InvariantCulture;
                    string resp = $"CT={_sim.Get("CoolTemp").ToString("F2", inv)};CF={_sim.Get("CoolFlow").ToString("F2", inv)};ST=RUN\r\n";
                    var bytes = Encoding.ASCII.GetBytes(resp);
                    await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
                }
            }
            catch
            {
                // 클라이언트 종료
            }
        }
    }

    private void StartMes(CancellationToken ct)
    {
        try
        {
            _http = new HttpListener();
            _http.Prefixes.Add($"http://localhost:{MesPort}/api/mes/");
            _http.Start();
            _tasks.Add(Task.Run(async () =>
            {
                int seq = 0;
                while (!ct.IsCancellationRequested && _http.IsListening)
                {
                    var ctx = await _http.GetContextAsync().ConfigureAwait(false);
                    string body;
                    using (var r = new StreamReader(ctx.Request.InputStream, Encoding.UTF8)) body = await r.ReadToEndAsync(ct);
                    seq++;
                    string resp = $$"""
                    {
                      "result": "OK",
                      "message": "MES 수신 완료 (Mock)",
                      "receiptNo": "MES-{{DateTime.Now:yyyyMMdd}}-{{seq:D5}}",
                      "receivedBytes": {{Encoding.UTF8.GetByteCount(body)}},
                      "serverTime": "{{DateTime.Now:yyyy-MM-ddTHH:mm:ss}}"
                    }
                    """;
                    var bytes = Encoding.UTF8.GetBytes(resp);
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.StatusCode = ctx.Request.HttpMethod == "POST" ? 200 : 405;
                    await ctx.Response.OutputStream.WriteAsync(bytes, ct);
                    ctx.Response.Close();
                }
            }, ct));
            _log.LogText("SIMULATOR", CommDirection.INFO, $"Mock MES REST 서버 시작 {MesUrl}");
        }
        catch (Exception ex)
        {
            _http = null;
            _log.LogText("SIMULATOR", CommDirection.ERR, $"Mock MES 서버 시작 실패: {ex.Message}");
        }
    }

    public void Stop()
    {
        if (_cts == null) return;
        _cts.Cancel();
        try { _modbusListener?.Stop(); } catch { }
        try { _modbusNetwork?.Dispose(); } catch { }
        try { _chillerListener?.Stop(); } catch { }
        try { _http?.Close(); } catch { }
        _tasks.Clear();
        _cts.Dispose();
        _cts = null;
        _log.LogText("SIMULATOR", CommDirection.INFO, "가상 장비 서버 정지");
    }

    public void Dispose() => Stop();
}
