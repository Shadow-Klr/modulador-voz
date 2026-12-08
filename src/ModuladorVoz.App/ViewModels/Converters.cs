using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ModuladorVoz.App.ViewModels;

/// <summary>Conversores pequeños usados desde XAML con {x:Static}.</summary>
public static class Converters
{
    public static IValueConverter Not { get; } = new Lambda(v => v is bool b ? !b : v);
    public static IValueConverter InverseBoolToVis { get; } = new Lambda(v => v is true ? Visibility.Collapsed : Visibility.Visible);
    public static IValueConverter NullToVis { get; } = new Lambda(v => v is null ? Visibility.Visible : Visibility.Collapsed);

    private sealed class Lambda(Func<object?, object?> convert) : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => convert(value);
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
