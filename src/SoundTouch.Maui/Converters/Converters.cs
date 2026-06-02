using System.Globalization;

namespace SoundTouchMaui.Converters;

public sealed class InvertedBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b ? !b : true;

    public object ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture
    ) => value is bool b ? !b : true;
}

public sealed class StringNotEmptyConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        !string.IsNullOrWhiteSpace(value as string);

    public object ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture
    ) => throw new NotSupportedException();
}

public sealed class NowPlayingArtVisibleConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var hasArt =
            value is string s
            && !string.IsNullOrWhiteSpace(s)
            && s.StartsWith("http", StringComparison.OrdinalIgnoreCase);
        // ConverterParameter=Invert flips the result so the same bindable
        // drives the artwork image (true) and the placeholder emoji (false).
        var invert =
            parameter is string p && string.Equals(p, "Invert", StringComparison.OrdinalIgnoreCase);
        return invert ? !hasArt : hasArt;
    }

    public object ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture
    ) => throw new NotSupportedException();
}

public sealed class HeaderFontAttributesConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b && b ? FontAttributes.Bold : FontAttributes.None;

    public object ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture
    ) => throw new NotSupportedException();
}

// Tints the source/preset row when it represents the currently active
// selection. ParameterFormat: "lightActive|lightInactive|darkActive|darkInactive"
// — but for simplicity we hard-code our palette here.
public sealed class IsCurrentBackgroundConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var isCurrent = value is bool b && b;
        var isDark = Application.Current?.RequestedTheme == AppTheme.Dark;
        if (isCurrent)
            return isDark ? Color.FromArgb("#1F3D5C") : Color.FromArgb("#D9EAFB");
        return isDark ? Color.FromArgb("#1B1B26") : Color.FromArgb("#F8F8FC");
    }

    public object ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture
    ) => throw new NotSupportedException();
}
