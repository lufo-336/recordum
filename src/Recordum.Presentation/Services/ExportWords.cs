using System.Globalization;
using Recordum.Core.Enums;
using Recordum.Core.Formatting;
using Recordum.Core.Models;
using Recordum.Core.Services;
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

    /// <summary>Che cosa vuol dire mettere insieme i valori di questa misura: la regola è quella dei grafici.</summary>
    public MeasureNature Nature(ExportMeasure m)
        => MeasureRules.Of(m.Type, m.ScaleId is not null, m.UnitId is { } id ? _units.GetValueOrDefault(id) : null);

    public ScaleTemplate? Scale(Guid? id) => id is { } i ? _scales.GetValueOrDefault(i) : null;

    /// <summary>Un valore registrato: il nome dello scaglione, il testo, la durata in parole o il numero con l'unità.</summary>
    public string Value(ExportMeasure m, ExportValueRow v)
    {
        if (v.Text is { } text) return text;
        if (v.Seconds is { } s) return AmountText.Span(s);
        if (v.Value is not { } number) return "";
        return Scale(m.ScaleId) is { } scale ? ScaleText.Short(scale, number) : UnitLabel.WithValue(AmountText.Number(number), Unit(m.UnitId));
    }

    /// <summary>Una cifra calcolata su più valori della misura (media, somma): il tempo in parole, il resto con al più un decimale.</summary>
    public string Amount(ExportMeasure m, decimal value)
        => m.Type == MetricType.Seconds ? AmountText.Span((long)Math.Round(value * SecondsIn(m.Unit), MidpointRounding.AwayFromZero))
            : UnitLabel.WithValue(AmountText.Number(value, 1), Scale(m.ScaleId) is null ? Unit(m.UnitId) : null);

    private static decimal SecondsIn(string? unit) => 1m / (SecondsDisplay.ConvertToUnit(1, unit) ?? 1m);

    public static string Series(ExportValueRow v)
#pragma warning disable CA1863 // un documento per volta
        => v.SeriesName ?? string.Format(CultureInfo.CurrentCulture, Strings.HabitBuilder_SeriesRow, v.Series + 1);
#pragma warning restore CA1863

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
