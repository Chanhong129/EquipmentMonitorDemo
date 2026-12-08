using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EquipMonitor.Simulation;
using EquipMonitor.ViewModels;

namespace EquipMonitor;

/// <summary>
/// 포트폴리오 자료 자동 촬영 모드 (실행 인자: --capture &lt;폴더&gt;).
/// 시뮬레이터로 데이터를 쌓은 뒤 각 화면을 돌며 PNG 스크린샷과 데모 영상용 프레임을 저장하고 종료한다.
/// 창 자체를 RenderTargetBitmap 으로 렌더링하므로 다른 창에 가려져도 깨끗하게 찍힌다.
/// </summary>
public sealed class DemoCapture
{
    public static bool IsActive { get; private set; }

    private readonly Window _window;
    private readonly MainViewModel _vm;
    private readonly string _outDir;
    private readonly string _frameDir;
    private int _frame;
    private StreamWriter? _log;

    public DemoCapture(Window window, MainViewModel vm, string outDir)
    {
        _window = window;
        _vm = vm;
        _outDir = Path.GetFullPath(outDir);
        _frameDir = Path.Combine(_outDir, "frames");
        IsActive = true;
    }

    public async Task RunAsync()
    {
        Directory.CreateDirectory(_outDir);
        Directory.CreateDirectory(_frameDir);
        foreach (var f in Directory.GetFiles(_frameDir, "*.png")) File.Delete(f);
        _log = new StreamWriter(Path.Combine(_outDir, "capture.log"), false) { AutoFlush = true };
        try
        {
            Log("capture start");
            var sim = _vm.Simulator;
            sim.ScheduleEvent("Temp", 6);
            sim.ScheduleEvent("CoolFlow", 18);
            sim.ScheduleEvent("Vibration", 30);
            sim.ScheduleEvent("Current", 40);

            // 1) 데이터 축적 (약 50초) — 중간에 첫 알람 하나는 확인 처리
            await Task.Delay(TimeSpan.FromSeconds(26));
            var first = _vm.Alarms.Active.LastOrDefault();
            if (first != null) _vm.Alarms.Ack(first);
            sim.ScheduleEvent("Temp", 23);      // 대시보드 촬영 시점에 활성 알람이 보이도록
            sim.ScheduleEvent("Pressure", 26);
            await Task.Delay(TimeSpan.FromSeconds(22));
            Log($"alarms={_vm.Alarms.Active.Count} samples={_vm.Dashboard.SampleCount}");

            // 2) 대시보드
            await Go(0);
            await Frames(12);
            await Shot("01_dashboard.png");

            // 3) 연결 설정 (PLC 선택)
            await Go(1);
            _vm.Connection.SelectedDevice = _vm.Connection.Devices.FirstOrDefault();
            await _vm.Connection.TestConnectionCommand.ExecuteAsync(null);
            await Frames(3);
            await Shot("02_connection.png");

            // 3-1) RTU 장비 화면도 한 장
            _vm.Connection.SelectedDevice = _vm.Connection.Devices.FirstOrDefault(d => d.Protocol == Models.ProtocolType.ModbusRtu);
            await _vm.Connection.TestConnectionCommand.ExecuteAsync(null);
            await Frames(2);
            await Shot("02b_connection_rtu.png");

            // 4) 알람
            await Go(2);
            await Frames(3);
            await Shot("03_alarms.png");

            // 5) 통신 로그
            await Go(3);
            _vm.CommLog.ShowInfo = false;
            await Frames(3);
            await Shot("04_commlog.png");
            _vm.CommLog.ShowInfo = true;

            // 6) 데이터 조회 + 내보내기 샘플
            await Go(4);
            _vm.History.SelectedTag = _vm.History.TagOptions.FirstOrDefault(t => t.Name == "PLC01.Temp") ?? _vm.History.TagOptions[0];
            _vm.History.QuickRange("10");
            await _vm.History.Query();
            await Frames(3);
            await Shot("05_history.png");
            var samples = Path.Combine(_outDir, "..", "samples");
            Directory.CreateDirectory(samples);
            _vm.History.ExportTo(Path.Combine(samples, "measurements_sample.csv"), false);
            _vm.History.ExportTo(Path.Combine(samples, "measurements_sample.xlsx"), false);
            _vm.History.ExportTo(Path.Combine(samples, "alarms_sample.xlsx"), true);
            Log("export: " + _vm.History.StatusText);

            // 7) REST API — 스크린샷에는 로컬 Mock MES 응답 사용 (외부 응답에 공인 IP 가 찍히지 않도록)
            await Go(5);
            _vm.Api.Url = SimulatorHost.MesUrl;
            var r = await _vm.Api.Send();
            Log($"mock mes: {r?.Summary}");
            await Task.Delay(1500);
            r = await _vm.Api.Send();
            Log($"mock mes #2: {r?.Summary}");
            await Frames(4);
            await Shot("06_api.png");

            // 8) 마무리 — 대시보드
            await Go(0);
            await Frames(5);
            Log($"done frames={_frame}");
        }
        catch (Exception ex)
        {
            Log("ERROR " + ex);
        }
        finally
        {
            _log?.Dispose();
            File.WriteAllText(Path.Combine(_outDir, "done.txt"), DateTime.Now.ToString("O"));
            _window.Close();
        }
    }

    private async Task Go(int index)
    {
        _vm.SelectedNav = _vm.NavItems[index];
        await Task.Delay(900);
        await _window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
    }

    /// <summary>0.5초 간격으로 seconds 초 동안 영상 프레임 저장</summary>
    private async Task Frames(double seconds)
    {
        int n = (int)(seconds * 2);
        for (int i = 0; i < n; i++)
        {
            await Task.Delay(500);
            await _window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            Save(Path.Combine(_frameDir, $"frame_{++_frame:D4}.png"));
        }
    }

    private async Task Shot(string name)
    {
        await _window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        Save(Path.Combine(_outDir, name), 1.5);
        Log("shot " + name);
    }

    private void Save(string path, double scale = 1.0)
    {
        var el = (FrameworkElement)_window.Content;
        el.UpdateLayout();
        int w = (int)Math.Ceiling(el.ActualWidth * scale);
        int h = (int)Math.Ceiling(el.ActualHeight * scale);
        var rtb = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        rtb.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    private void Log(string msg) => _log?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {msg}");
}
