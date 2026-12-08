using System.Windows;
using System.Windows.Controls;
using EquipMonitor.ViewModels;
using ScottPlot;

namespace EquipMonitor.Views;

public partial class HistoryView : UserControl
{
    private HistoryViewModel? _vm;

    public HistoryView()
    {
        InitializeComponent();
        ChartHelper.ApplyDarkStyle(HistoryPlot);
        DataContextChanged += (_, _) => Attach();
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => { if (_vm != null) _vm.ResultsChanged -= OnResults; _vm = null; };
    }

    private void Attach()
    {
        if (_vm != null) _vm.ResultsChanged -= OnResults;
        _vm = DataContext as HistoryViewModel;
        if (_vm == null) return;
        _vm.ResultsChanged += OnResults;
        OnResults(this, EventArgs.Empty);
    }

    private void OnResults(object? sender, EventArgs e)
    {
        if (_vm == null) return;
        var p = HistoryPlot.Plot;
        p.Clear();
        string[] colors = ["#22D3EE", "#FF7A45", "#FFC53D", "#73D13D", "#9254DE", "#F759AB", "#597EF7", "#36CFC9", "#FADB14", "#FF4D4F"];
        int i = 0;
        foreach (var g in _vm.Measurements.GroupBy(m => m.Tag).Take(10))
        {
            var xs = g.Select(m => m.Timestamp.ToOADate()).ToArray();
            var ys = g.Select(m => m.Value).ToArray();
            if (xs.Length < 2) continue;
            var sc = p.Add.Scatter(xs, ys);
            sc.MarkerSize = 0;
            sc.LineWidth = 1.5f;
            sc.Color = Color.FromHex(colors[i++ % colors.Length]);
            sc.LegendText = $"{g.First().Tag} ({g.First().Unit})";
        }
        if (i > 0) p.ShowLegend(); else p.HideLegend();
        p.Axes.AutoScale();
        HistoryPlot.Refresh();
    }
}
