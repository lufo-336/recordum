using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Recordum.Core.Enums;
using Recordum.Presentation.ViewModels;

namespace Recordum.UI.Converters;

/// <summary>L'intenzione <see cref="QuickLogGlyph"/> della riga (o il tipo dell'abitudine) → l'icona Lucide del suo log
/// rapido in Home: azione check, contatore plus, stato sliders-horizontal, diario pen-line, astinenza rotate-ccw, sessione
/// play/square. Un tipo assente (gruppo) non ha icona.</summary>
public sealed class QuickLogIconConverter : IValueConverter
{
    public static readonly QuickLogIconConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value switch
        {
            QuickLogGlyph.Check => "Icon.Check",
            QuickLogGlyph.Plus => "Icon.Plus",
            QuickLogGlyph.Sliders => "Icon.SlidersHorizontal",
            QuickLogGlyph.Pen => "Icon.PenLine",
            QuickLogGlyph.RotateCcw => "Icon.RotateCcw",
            QuickLogGlyph.Play => "Icon.Play",
            QuickLogGlyph.Stop => "Icon.Square",
            HabitType.Action => "Icon.Check",
            HabitType.Counter => "Icon.Plus",
            HabitType.State => "Icon.SlidersHorizontal",
            HabitType.Journal => "Icon.PenLine",
            HabitType.Resistance => "Icon.RotateCcw",
            _ => null,
        };
        return key is not null && global::Avalonia.Application.Current?.TryFindResource(key, out var g) == true
            ? g as Geometry : null;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
