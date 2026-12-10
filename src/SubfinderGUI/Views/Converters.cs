using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace SubfinderGUI.Views;

/// <summary>
/// 把资源键解析成实际资源，用于数据驱动的图标与本地化标签。
/// </summary>
public sealed class ResourceKeyConverter : IValueConverter
{
    /// <summary>共享实例。</summary>
    public static readonly ResourceKeyConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value?.ToString() is not { Length: > 0 } key || Application.Current is null)
        {
            return null;
        }

        return Application.Current.TryFindResource(key, out var resource) ? resource : null;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// 值转字符串后与参数比较，用于分段按钮的选中态。
/// </summary>
public sealed class EqualsConverter : IValueConverter
{
    /// <summary>共享实例。</summary>
    public static readonly EqualsConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.OrdinalIgnoreCase);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// 布尔取反，用于可见性反转。
/// </summary>
public sealed class InverseBoolConverter : IValueConverter
{
    /// <summary>共享实例。</summary>
    public static readonly InverseBoolConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;
}

/// <summary>
/// 把数据源密钥状态映射到语义色。
/// </summary>
public sealed class ProviderStatusBrushConverter : IValueConverter
{
    /// <summary>共享实例。</summary>
    public static readonly ProviderStatusBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value switch
        {
            Models.ProviderKeyStatus.Configured => "SuccessBrush",
            Models.ProviderKeyStatus.Missing => "WarningBrush",
            _ => "TextTertiaryBrush"
        };

        return Application.Current?.TryFindResource(key, out var brush) == true ? brush : null;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// 把 nuclei 严重级别映射到语义色。
/// </summary>
public sealed class SeverityBrushConverter : IValueConverter
{
    /// <summary>共享实例。</summary>
    public static readonly SeverityBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value?.ToString()?.ToLowerInvariant() switch
        {
            "critical" or "high" => "DangerBrush",
            "medium" => "WarningBrush",
            "low" or "info" => "InfoBrush",
            _ => "TextTertiaryBrush"
        };

        return Application.Current?.TryFindResource(key, out var brush) == true ? brush : null;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
