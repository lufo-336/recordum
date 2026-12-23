using System.Globalization;
using Avalonia.Data.Converters;

namespace Recordum.UI.Converters;

/// <summary>"Dal… al…": il giorno del ViewModel ↔ la data del selettore (DateTime senza ora).</summary>
public sealed class DayToDateConverter : IValueConverter
{
    public static readonly DayToDateConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is DateOnly d ? d.ToDateTime(TimeOnly.MinValue) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is DateTime dt ? DateOnly.FromDateTime(dt) : null;
}
