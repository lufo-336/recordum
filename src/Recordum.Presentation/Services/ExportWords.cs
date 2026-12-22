using System.Globalization;
using Recordum.Core.Enums;
using Recordum.Core.Formatting;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Export;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Templates;

namespace Recordum.Presentation.Services;

/// <summary>Valori, unità e scale di un export come li scrive l'app.</summary>
internal sealed class ExportWords(IReadOnlyList<UnitOfMeasure> units, IReadOnlyList<ScaleTemplate> scales)
{
    private readonly Dictionary<Guid, UnitOfMeasure> _units = units.ToDictionary(u => u.Id);
    private readonly Dictionary<Guid, ScaleTemplate> _scales = scales.ToDictionary(s => s.Id);

    public string? Unit(Guid? id) => id is { } i && _units.TryGetValue(i, out var u) ? UnitLabel.For(u) : null;

    public ScaleTemplate? Scale(Guid? id) => id is { } i ? _scales.GetValueOrDefault(i) : null;

    /// <summary>Un valore registrato: il nome dello scaglione, il testo, la durata in parole o il numero con l'unità.</summary>
    public string Value(ExportMeasure m, ExportValueRow v)
    {
        if (v.Text is { } text) return text;
        if (v.Seconds is { } s) return Span(s);
        if (v.Value is not { } number) return "";
        return Scale(m.ScaleId) is { } scale ? ScaleText.Short(scale, number) : UnitLabel.WithValue(Number(number), Unit(m.UnitId));
    }

    /// <summary>Una cifra calcolata su più valori della misura (media, somma): il tempo in parole, il resto con al più un decimale.</summary>
    public string Amount(ExportMeasure m, decimal value)
        => m.Type == MetricType.Seconds ? Span((long)Math.Round(value * SecondsIn(m.Unit), MidpointRounding.AwayFromZero))
            : UnitLabel.WithValue(Number(value, 1), Scale(m.ScaleId) is null ? Unit(m.UnitId) : null);

    private static decimal SecondsIn(string? unit) => 1m / (SecondsDisplay.ConvertToUnit(1, unit) ?? 1m);

    /// <summary>Una durata in parole; oltre il giorno restano ore («230 h»): di un totale non si dicono i giorni.</summary>
    public static string Span(long seconds)
    {
        if (seconds < 86_400) return DurationFormat.FormatWords((int)Math.Max(0, seconds));
        var c = CultureInfo.CurrentCulture;
        long h = seconds / 3600, m = seconds % 3600 / 60;
        return m > 0 ? string.Create(c, $"{h:N0} h {m:00} min") : string.Create(c, $"{h:N0} h");
    }

    public static string Series(ExportValueRow v)
#pragma warning disable CA1863 // un documento per volta
        => v.SeriesName ?? string.Format(CultureInfo.CurrentCulture, Strings.HabitBuilder_SeriesRow, v.Series + 1);
#pragma warning restore CA1863

    public static string Number(decimal n, int decimals = 4)
        => Math.Round(n, decimals, MidpointRounding.AwayFromZero).ToString("#,0.####", CultureInfo.CurrentCulture);

    public static string Time(DateTimeOffset at) => at.ToString("t", CultureInfo.CurrentCulture);

    public static string Type(HabitType type)
    {
        var name = type switch
        {
            HabitType.Counter => Strings.Home_HabitType_Counter,
            HabitType.Resistance => Strings.Home_HabitType_Resistance,
            HabitType.Journal => Strings.Home_HabitType_Journal,
            HabitType.State => Strings.Home_HabitType_State,
            _ => Strings.Home_HabitType_Action,
        };
        return char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..];
    }
}
