using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Recordum.UI.Theming;

namespace Recordum.UI.Converters;

/// <summary>Colore pieno dell'abitudine (#RRGGBB) → bianco o quasi nero ad alto contrasto per il glifo sopra.</summary>
public sealed class OnHabitBrushConverter : IValueConverter
{
    public static readonly OnHabitBrushConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string hex && HabitColors.TryParse(hex, out var color))
            return new ImmutableSolidColorBrush(HabitColors.OnHabit(color));

        return Brushes.White;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
