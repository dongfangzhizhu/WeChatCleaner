using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using WeChatCleaner.Models;

namespace WeChatCleaner.Converters;

/// <summary>FileStatus → 前景色画刷（Keep=绿, Duplicate=红）</summary>
[ValueConversion(typeof(FileStatus), typeof(Brush))]
public class StatusToColorConverter : IValueConverter
{
    public static readonly StatusToColorConverter Instance = new();

    private static readonly SolidColorBrush KeepBrush =
        new(Color.FromRgb(0x2E, 0xD5, 0x73));   // #2ED573
    private static readonly SolidColorBrush DuplicateBrush =
        new(Color.FromRgb(0xFF, 0x47, 0x57));    // #FF4757

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is FileStatus status && status == FileStatus.Keep
            ? KeepBrush
            : DuplicateBrush;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>FileStatus → 状态标签背景色（带透明度）</summary>
[ValueConversion(typeof(FileStatus), typeof(Brush))]
public class StatusToBgConverter : IValueConverter
{
    public static readonly StatusToBgConverter Instance = new();

    private static readonly SolidColorBrush KeepBgBrush =
        new(Color.FromArgb(0x30, 0x2E, 0xD5, 0x73));
    private static readonly SolidColorBrush DuplicateBgBrush =
        new(Color.FromArgb(0x30, 0xFF, 0x47, 0x57));

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is FileStatus status && status == FileStatus.Keep
            ? KeepBgBrush
            : DuplicateBgBrush;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>long bytes → 格式化大小字符串</summary>
[ValueConversion(typeof(long), typeof(string))]
public class FileSizeConverter : IValueConverter
{
    public static readonly FileSizeConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is long bytes ? FileItem.FormatSize(bytes) : "—";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>bool → Visibility（false=Collapsed）</summary>
[ValueConversion(typeof(bool), typeof(Visibility))]
public class BoolToVisibilityConverter : IValueConverter
{
    public static readonly BoolToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>bool → Visibility（反向，true=Collapsed）</summary>
[ValueConversion(typeof(bool), typeof(Visibility))]
public class InvertBoolToVisibilityConverter : IValueConverter
{
    public static readonly InvertBoolToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>进度条宽度计算（Value / Maximum * ActualWidth）</summary>
public class ProgressWidthConverter : IMultiValueConverter
{
    public static readonly ProgressWidthConverter Instance = new();

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length == 3
            && values[0] is double val
            && values[1] is double max
            && values[2] is double width
            && max > 0)
        {
            return Math.Max(0, Math.Min(width, val / max * width));
        }
        return 0d;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>ScanPhase.Counting → bool（用于 ProgressBar IsIndeterminate）</summary>
public class PhaseToIndeterminateConverter : IValueConverter
{
    public static readonly PhaseToIndeterminateConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Models.ScanPhase phase && phase == Models.ScanPhase.Counting;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>int > 0 → bool（非零则 true）</summary>
public class IntToBoolConverter : IValueConverter
{
    public static readonly IntToBoolConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is int i && i > 0;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
