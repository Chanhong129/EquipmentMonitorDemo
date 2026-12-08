using EquipMonitor.ViewModels;
using ScottPlot;
using ScottPlot.WPF;

namespace EquipMonitor.Views;

/// <summary>ScottPlot 다크 테마 적용 및 시리즈 다시 그리기</summary>
public static class ChartHelper
{
    public static void ApplyDarkStyle(WpfPlot plot, bool dateAxis = true)
    {
        var p = plot.Plot;
        p.FigureBackground.Color = Color.FromHex("#161C24");
        p.DataBackground.Color = Color.FromHex("#11161D");
        p.Axes.Color(Color.FromHex("#8B98A9"));
        p.Grid.MajorLineColor = Color.FromHex("#263040");
        p.Legend.BackgroundColor = Color.FromHex("#1C2430");
        p.Legend.FontColor = Color.FromHex("#E6EDF3");
        p.Legend.OutlineColor = Color.FromHex("#263040");
        p.Legend.FontSize = 11;
        p.Legend.Alignment = Alignment.UpperLeft;
        p.Axes.Bottom.TickLabelStyle.FontSize = 11;
        p.Axes.Left.TickLabelStyle.FontSize = 11;
        if (dateAxis)
        {
            p.Axes.DateTimeTicksBottom();
            p.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.DateTimeAutomatic
            {
                LabelFormatter = dt => dt.ToString("HH:mm:ss")
            };
        }
        plot.Refresh();
    }

    public static void Render(WpfPlot plot, IEnumerable<ChartSeries> series)
    {
        var p = plot.Plot;
        p.Clear();
        foreach (var s in series)
        {
            if (s.Xs.Count < 2) continue;
            var sc = p.Add.Scatter(s.Xs.ToArray(), s.Ys.ToArray());
            sc.LegendText = s.Label;
            sc.Color = Color.FromHex(s.ColorHex);
            sc.LineWidth = 2;
            sc.MarkerSize = 0;
        }
        p.ShowLegend();
        p.Axes.AutoScale();
        plot.Refresh();
    }
}
