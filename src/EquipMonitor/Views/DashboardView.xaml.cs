using System.Windows;
using System.Windows.Controls;
using EquipMonitor.ViewModels;

namespace EquipMonitor.Views;

public partial class DashboardView : UserControl
{
    private DashboardViewModel? _vm;

    public DashboardView()
    {
        InitializeComponent();
        ChartHelper.ApplyDarkStyle(TempPlot);
        ChartHelper.ApplyDarkStyle(ProcessPlot);
        DataContextChanged += OnDataContextChanged;
        Unloaded += (_, _) => Detach();
        Loaded += (_, _) => { if (_vm == null) OnDataContextChanged(this, default); };
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Detach();
        _vm = DataContext as DashboardViewModel;
        if (_vm == null) return;
        _vm.ChartsUpdated += OnChartsUpdated;
        OnChartsUpdated(this, EventArgs.Empty);
    }

    private void Detach()
    {
        if (_vm != null) _vm.ChartsUpdated -= OnChartsUpdated;
        _vm = null;
    }

    private void OnChartsUpdated(object? sender, EventArgs e)
    {
        if (_vm == null) return;
        ChartHelper.Render(TempPlot, _vm.TempChart);
        ChartHelper.Render(ProcessPlot, _vm.ProcessChart);
    }
}
