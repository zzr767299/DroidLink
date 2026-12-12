using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using DroidLink.App.Services;
using DroidLink.Core.Models;

namespace DroidLink.App.Converters;

public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class DeviceStateToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            DeviceConnectionState.Online => "在线",
            DeviceConnectionState.Unauthorized => "待授权",
            DeviceConnectionState.Offline => "离线",
            DeviceConnectionState.Connecting => "连接中",
            _ => "未知"
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class DeviceStateToBrushConverter : IValueConverter
{
    private static readonly Brush OnlineBrush = CreateBrush("#FF34D399");
    private static readonly Brush PendingBrush = CreateBrush("#FFFBBF24");
    private static readonly Brush MutedBrush = CreateBrush("#FF627695");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            DeviceConnectionState.Online => OnlineBrush,
            DeviceConnectionState.Unauthorized => PendingBrush,
            _ => MutedBrush
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static Brush CreateBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}

public sealed class ConnectionTypeToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            DeviceConnectionType.Usb => "USB",
            DeviceConnectionType.Wireless => "无线调试",
            DeviceConnectionType.Emulator => "模拟器",
            _ => "未知连接"
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class FileSizeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            long bytes => DisplayFormat.FileSize(bytes),
            int bytes => DisplayFormat.FileSize(bytes),
            null => "—",
            _ => "—"
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class RelativeTimeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            DateTimeOffset offset => DisplayFormat.RelativeTime(offset),
            DateTime time => DisplayFormat.RelativeTime(new DateTimeOffset(time)),
            null => "—",
            _ => "—"
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class LogLevelToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            OperationLogLevel.Debug => "调试",
            OperationLogLevel.Information => "信息",
            OperationLogLevel.Warning => "警告",
            OperationLogLevel.Error => "错误",
            _ => "信息"
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class LogLevelToBrushConverter : IValueConverter
{
    private static readonly Brush InformationBrush = CreateBrush("#FF8FBDFF");
    private static readonly Brush WarningBrush = CreateBrush("#FFFBBF24");
    private static readonly Brush ErrorBrush = CreateBrush("#FFF87171");
    private static readonly Brush DebugBrush = CreateBrush("#FF7C8FA9");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            OperationLogLevel.Warning => WarningBrush,
            OperationLogLevel.Error => ErrorBrush,
            OperationLogLevel.Debug => DebugBrush,
            _ => InformationBrush
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static Brush CreateBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}

public sealed class TransferDirectionToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            TransferDirection.Upload => "上传",
            TransferDirection.Download => "下载",
            _ => "传输"
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
