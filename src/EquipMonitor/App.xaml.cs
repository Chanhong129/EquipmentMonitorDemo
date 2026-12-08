using System.Windows;
using System.Windows.Threading;
using EquipMonitor.Services;
using EquipMonitor.ViewModels;

namespace EquipMonitor;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;

        var storage = new StorageService();
        try
        {
            storage.Initialize();
        }
        catch (Exception ex)
        {
            MessageBox.Show("DB 초기화 실패: " + ex.Message, "EquipMonitor", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        var vm = new MainViewModel(storage);
        var window = new MainWindow { DataContext = vm };

        // --capture <폴더> : 포트폴리오용 스크린샷/영상 프레임 자동 촬영 모드
        int idx = Array.FindIndex(e.Args, a => a.Equals("--capture", StringComparison.OrdinalIgnoreCase));
        if (idx >= 0 && idx + 1 < e.Args.Length)
        {
            window.Width = 1440;
            window.Height = 900;
            // 사용자의 클릭에 방해받지 않도록 화면 밖에서 렌더링 (RenderTargetBitmap 으로 캡처)
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -20000;
            window.Top = 0;
            window.ShowInTaskbar = false;
            window.ShowActivated = false;
            window.IsHitTestVisible = false;
            var capture = new DemoCapture(window, vm, e.Args[idx + 1]);
            window.Loaded += async (_, _) => await capture.RunAsync();
        }

        MainWindow = window;
        window.Show();
        vm.Start(); // 시작 즉시 수집 (기본: 시뮬레이터 모드)
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (MainWindow?.DataContext is MainViewModel vm)
        {
            try { vm.Acquisition.StopNow(); } catch { }
        }
        base.OnExit(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (!DemoCapture.IsActive)
            MessageBox.Show(e.Exception.Message, "오류", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
