using System.Collections.Concurrent;
using EquipMonitor.Comm;
using EquipMonitor.Models;
using EquipMonitor.Simulation;

namespace EquipMonitor.Services;

/// <summary>장비별 런타임 상태 (백그라운드 스레드에서 갱신, UI 타이머가 읽음)</summary>
public sealed class DeviceRuntime
{
    public required DeviceConfig Config { get; init; }
    public volatile bool Connected;
    public volatile string LastError = "";
    public long PollCount;
    public long ErrorCount;
    public DateTime LastUpdate;
    public double LastResponseMs;
}

public readonly record struct TagSample(double Value, DateTime Timestamp);

/// <summary>
/// 데이터 수집 엔진. 장비마다 독립된 폴링 루프를 돌리고, 끊기면 3초 간격으로 자동 재연결한다.
/// </summary>
public sealed class AcquisitionService
{
    private readonly CommLogger _log;
    private readonly ProcessSimulator _sim;
    private readonly SimulatorHost _simHost;
    private CancellationTokenSource? _cts;
    private readonly List<Task> _loops = new();

    public ConcurrentDictionary<string, TagSample> Latest { get; } = new();
    public List<DeviceRuntime> Devices { get; } = new();
    public bool IsRunning => _cts != null;
    public bool SimulatorMode { get; private set; }

    public AcquisitionService(CommLogger log, ProcessSimulator sim, SimulatorHost simHost)
    {
        _log = log;
        _sim = sim;
        _simHost = simHost;
    }

    public void Start(AppSettings settings)
    {
        if (_cts != null) return;
        SimulatorMode = settings.SimulatorMode;
        if (SimulatorMode) _simHost.Start();
        _cts = new CancellationTokenSource();
        Devices.Clear();
        Latest.Clear();
        foreach (var cfg in settings.Devices.Where(d => d.Enabled))
        {
            var rt = new DeviceRuntime { Config = cfg };
            Devices.Add(rt);
            _loops.Add(Task.Run(() => PollLoop(rt, _cts.Token)));
        }
        _log.LogText("SYSTEM", CommDirection.INFO, $"데이터 수집 시작 — 장비 {Devices.Count}대, 모드: {(SimulatorMode ? "시뮬레이터" : "실장비")}");
    }

    public async Task StopAsync()
    {
        if (_cts == null) return;
        _cts.Cancel();
        try { await Task.WhenAll(_loops).WaitAsync(TimeSpan.FromSeconds(3)); } catch { }
        _loops.Clear();
        _cts.Dispose();
        _cts = null;
        _simHost.Stop();
        foreach (var d in Devices) d.Connected = false;
        _log.LogText("SYSTEM", CommDirection.INFO, "데이터 수집 정지");
    }

    /// <summary>앱 종료 시 동기 정지 (UI 스레드 블로킹 없이 취소만 요청)</summary>
    public void StopNow()
    {
        _cts?.Cancel();
        _simHost.Stop();
    }

    private async Task PollLoop(DeviceRuntime rt, CancellationToken ct)
    {
        var cfg = rt.Config;
        while (!ct.IsCancellationRequested)
        {
            IDeviceDriver? driver = null;
            try
            {
                driver = DriverFactory.Create(cfg, _log, SimulatorMode, _sim);
                _log.LogText(cfg.Name, CommDirection.INFO, $"연결 시도 {cfg.ProtocolLabel} {(SimulatorMode && cfg.IsSerial ? "(가상 포트)" : cfg.Endpoint)}");
                await driver.ConnectAsync(ct);
                rt.Connected = true;
                rt.LastError = "";
                _log.LogText(cfg.Name, CommDirection.INFO, "연결 성공");

                while (!ct.IsCancellationRequested)
                {
                    var started = DateTime.Now;
                    var values = await driver.ReadAsync(ct);
                    var now = DateTime.Now;
                    foreach (var kv in values) Latest[kv.Key] = new TagSample(kv.Value, now);
                    rt.LastResponseMs = (now - started).TotalMilliseconds;
                    rt.LastUpdate = now;
                    Interlocked.Increment(ref rt.PollCount);
                    var wait = cfg.PollIntervalMs - (int)(DateTime.Now - started).TotalMilliseconds;
                    if (wait > 0) await Task.Delay(wait, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                rt.Connected = false;
                rt.LastError = ex.Message;
                Interlocked.Increment(ref rt.ErrorCount);
                _log.LogText(cfg.Name, CommDirection.ERR, $"통신 오류: {ex.Message} — 3초 후 재연결");
            }
            finally
            {
                driver?.Dispose();
            }
            rt.Connected = false;
            try { await Task.Delay(3000, ct); } catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>연결 설정 화면의 "연결 테스트" — 1회 연결 + 1회 읽기</summary>
    public async Task<string> TestAsync(DeviceConfig cfg, bool simulatorMode)
    {
        bool startedSim = false;
        if (simulatorMode && !_simHost.IsRunning) { _simHost.Start(); startedSim = true; }
        try
        {
            using var driver = DriverFactory.Create(cfg, _log, simulatorMode, _sim);
            using var cts = new CancellationTokenSource(cfg.TimeoutMs * 4);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await driver.ConnectAsync(cts.Token);
            var values = await driver.ReadAsync(cts.Token);
            sw.Stop();
            var detail = string.Join(", ", values.Select(v => $"{v.Key.Split('.').Last()}={v.Value:0.##}"));
            return $"✔ 성공 ({sw.ElapsedMilliseconds} ms) — {detail}";
        }
        catch (Exception ex)
        {
            return $"✘ 실패 — {ex.Message}";
        }
        finally
        {
            if (startedSim && !IsRunning) _simHost.Stop();
        }
    }
}
