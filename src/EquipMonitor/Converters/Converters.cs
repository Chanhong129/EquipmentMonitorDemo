using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using EquipMonitor.Models;
using EquipMonitor.ViewModels;

namespace EquipMonitor.Converters;

internal static class Brushes2
{
    public static SolidColorBrush Hex(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public static readonly SolidColorBrush Ok = Hex("#22C55E");
    public static readonly SolidColorBrush Alarm = Hex("#EF4444");
    public static readonly SolidColorBrush Warn = Hex("#F59E0B");
    public static readonly SolidColorBrush Accent = Hex("#22D3EE");
    public static readonly SolidColorBrush Off = Hex("#3A4556");
    public static readonly SolidColorBrush Sub = Hex("#8B98A9");
    public static readonly SolidColorBrush Text = Hex("#E6EDF3");
    public static readonly SolidColorBrush Purple = Hex("#A78BFA");
}

public class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is bool b ? !b : value;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => value is bool b ? !b : value;
}

/// <summary>프로토콜에 따라 TCP/시리얼/Modbus 설정 그룹 표시</summary>
public class ProtocolVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        if (value is not ProtocolType pt) return Visibility.Collapsed;
        bool show = (p as string) switch
        {
            "tcp" => pt is ProtocolType.ModbusTcp or ProtocolType.TcpClient,
            "serial" => pt is ProtocolType.ModbusRtu or ProtocolType.Serial,
            "modbus" => pt is ProtocolType.ModbusTcp or ProtocolType.ModbusRtu,
            "ascii" => pt is ProtocolType.TcpClient or ProtocolType.Serial,
            _ => false
        };
        return show ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public class ProtocolTextConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is ProtocolType pt ? DeviceConfig.ProtocolText(pt) : "";
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public class TagStateBrushConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value switch
    {
        TagState.High or TagState.Low => Brushes2.Alarm,
        TagState.Normal => Brushes2.Accent,
        _ => Brushes2.Off
    };

    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Lamp: true → 파라미터 색(ok/alarm/warn/accent), false → 꺼짐</summary>
public class LampBrushConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        if (value is not true) return Brushes2.Off;
        return (p as string) switch
        {
            "alarm" => Brushes2.Alarm,
            "warn" => Brushes2.Warn,
            "accent" => Brushes2.Accent,
            _ => Brushes2.Ok
        };
    }

    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public class PackageBrushConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => (value as string) switch
    {
        "기본" => Brushes2.Ok,
        "표준" => Brushes2.Accent,
        _ => Brushes2.Purple
    };

    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public class DirectionBrushConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value switch
    {
        CommDirection.TX => Brushes2.Warn,
        CommDirection.RX => Brushes2.Ok,
        CommDirection.ERR => Brushes2.Alarm,
        _ => Brushes2.Sub
    };

    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public class AlarmTypeBrushConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => (value as string) switch
    {
        "COMM" => Brushes2.Purple,
        "LOW" => Brushes2.Warn,
        _ => Brushes2.Alarm
    };

    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public class ZeroToVisibilityConverter : IValueConverter
{
    /// <summary>0 이면 Visible (빈 목록 안내 등). 파라미터 "invert" 면 반대.</summary>
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        bool zero = value is int i ? i == 0 : value is long l && l == 0;
        if (p as string == "invert") zero = !zero;
        return zero ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public class NullableDoubleConverter : IValueConverter
{
    public object? Convert(object? value, Type t, object? p, CultureInfo c) => value is double d ? d.ToString(CultureInfo.InvariantCulture) : "";

    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c)
    {
        var s = (value as string)?.Trim();
        if (string.IsNullOrEmpty(s)) return null;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : DependencyProperty.UnsetValue;
    }
}
