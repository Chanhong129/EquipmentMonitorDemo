using System.Globalization;
using System.IO;
using System.Text;
using ClosedXML.Excel;

namespace EquipMonitor.Services;

/// <summary>CSV(UTF-8 BOM, 엑셀 한글 호환) / Excel(.xlsx, ClosedXML) 내보내기</summary>
public class ExportService
{
    public record Column(string Header, Func<object, object?> Getter, string? Format = null);

    public void ExportCsv<T>(string path, IEnumerable<T> rows, IReadOnlyList<Column> cols)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", cols.Select(c => Escape(c.Header))));
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(",", cols.Select(c => Escape(FormatValue(c.Getter(r!), c.Format)))));
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    public void ExportExcel<T>(string path, string sheetName, IEnumerable<T> rows, IReadOnlyList<Column> cols)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(sheetName);
        for (int c = 0; c < cols.Count; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = cols[c].Header;
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F6F8B");
        }
        int row = 2;
        foreach (var r in rows)
        {
            for (int c = 0; c < cols.Count; c++)
            {
                var v = cols[c].Getter(r!);
                var cell = ws.Cell(row, c + 1);
                switch (v)
                {
                    case null: break;
                    case DateTime dt:
                        cell.Value = dt;
                        cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
                        break;
                    case double d:
                        cell.Value = d;
                        cell.Style.NumberFormat.Format = "0.000";
                        break;
                    case int i: cell.Value = i; break;
                    case long l: cell.Value = l; break;
                    default: cell.Value = v.ToString(); break;
                }
            }
            row++;
        }
        var range = ws.Range(1, 1, Math.Max(1, row - 1), cols.Count);
        range.SetAutoFilter();
        ws.SheetView.FreezeRows(1);
        try { ws.Columns().AdjustToContents(); } catch { ws.Columns().Width = 18; }
        wb.SaveAs(path);
    }

    private static string FormatValue(object? v, string? fmt) => v switch
    {
        null => "",
        DateTime dt => dt.ToString(fmt ?? "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
        double d => d.ToString(fmt ?? "0.###", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(fmt, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? ""
    };

    private static string Escape(string s) =>
        s.Contains(',') || s.Contains('"') || s.Contains('\n') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
}
