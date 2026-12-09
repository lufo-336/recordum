using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Recordum.UI.Converters;

/// <summary>Il numero della casella grande del foglio (telefono, onda 5) e delle celle <c>MetricCellView</c> (anche sul
/// computer, decisione dell'autore del 2026-12-09): accetta come decimale sia la virgola sia il
/// punto, senza separatore delle migliaia. La tastiera numerica di Android può dare il punto anche in italiano, e con la
/// cultura it-IT "35.5" diventava 355 in silenzio (misurato, review del Task 3). Un testo che non è un numero è un errore
/// di validazione: la guardia R10 svuota il valore invece di lasciare quello di prima.</summary>
public sealed class SheetNumberConverter : IValueConverter
{
    public static readonly SheetNumberConverter Fractional = new(integer: false);
    public static readonly SheetNumberConverter Whole = new(integer: true);

    private readonly bool _integer;

    private SheetNumberConverter(bool integer) => _integer = integer;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        null => string.Empty,
        decimal d => d.ToString("0.############", culture),
        long l => l.ToString(culture),
        _ => value.ToString(),
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var text = (value as string)?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (_integer)
        {
            return long.TryParse(text, NumberStyles.AllowLeadingSign, culture, out var l)
                ? l
                : Rejected(text);
        }
        var separators = text.Count(ch => ch is ',' or '.');
        if (separators > 1) return Rejected(text);
        var normalized = text.Replace(',', '.').Replace('.', culture.NumberFormat.NumberDecimalSeparator[0]);
        return decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, culture, out var d)
            ? d
            : Rejected(text);
    }

    private static BindingNotification Rejected(string text) =>
        new(new FormatException($"'{text}' non è un numero"), BindingErrorType.DataValidationError);
}
