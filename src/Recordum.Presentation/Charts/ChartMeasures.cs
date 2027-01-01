#pragma warning disable CA1863 // CompositeFormat caching not worth it for a few labels per chart
using System.Globalization;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Formatting;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Templates;
using Recordum.Presentation.ViewModels.HabitScreen;

namespace Recordum.Presentation.Charts;

/// <summary>Che cosa di un'abitudine si può mettere in un grafico, dalla più utile in giù. La stessa lista per il Dettaglio e per
/// le Statistiche.</summary>
public static class ChartMeasures
{
    /// <param name="gone">Un campo tolto che una linea salvata mostra ancora: sta in fondo, e si legge come quando c'era.</param>
    public static IReadOnlyList<ChartMeasure> Of(
        HabitType type, HabitConfig? config, IReadOnlyList<MetricDefinition> fields, IReadOnlyList<UnitOfMeasure> units, IReadOnlyList<ScaleTemplate> scales, MetricDefinition? gone = null)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(scales);
        // Un campo di testo non ha un valore da disegnare.
        var measured = fields.Where(f => f.Type != MetricType.Text).OrderBy(f => f.SortOrder).ToList();
        // Col timer, il primo campo di tempo è già il tempo delle sessioni.
        var clocked = measured.FirstOrDefault(f => f.Type == MetricType.Seconds);
        var which = HabitCases.Resolve(type, config, fields.Count);
        Func<MeasureNature, bool, SeriesRule> reading = which switch
        {
            // Uno Stato vale l'ultima lettura del giorno, come nella testa dell'abitudine.
            HabitCase.State => (_, _) => SeriesRule.Last,
            // In un allenamento del carico conta il massimo: la media delle serie di riscaldamento non dice se si migliora. Di un
            // livello (la qualità di ogni sonno) no: lì il più alto non è un primato.
            HabitCase.Series when config?.Repeatable == true => (n, scaled) => n == MeasureNature.Reads && !scaled ? SeriesRule.Highest : MeanOrSum(n, scaled),
            _ => MeanOrSum,
        };
        IEnumerable<ChartMeasure> Fields(IEnumerable<MetricDefinition> some) => some.SelectMany(f => Field(f, reading, units, scales));
        var list = which switch
        {
            HabitCase.Abstinence => [FreeDays()],
            HabitCase.Action or HabitCase.Journal => [Days()],
            HabitCase.State => [.. Fields(measured)],
            HabitCase.Session => [Time(), .. Fields(measured.Where(f => f != clocked)), Sessions()],
            HabitCase.Series when config?.Repeatable == true => [.. Fields(measured), Sets()],
            // Quante volte si va a correre interessa quanto i chilometri; quante volte ci si pesa, no.
            HabitCase.Measured or HabitCase.Series => [.. Fields(measured),
                .. measured.Any(f => NatureOf(f, units, scales) != MeasureNature.Reads) ? [Times()] : Array.Empty<ChartMeasure>()],
            _ => (List<ChartMeasure>)[Times()],
        };
        // Soli campi di testo (o nessuno): resta quante volte, o quali giorni.
        if (list.Count == 0) list = [type == HabitType.State ? Days() : Times()];
        return gone is null ? list : [.. list, .. Fields([gone])];
    }

    private static SeriesRule MeanOrSum(MeasureNature nature, bool scaled) => nature == MeasureNature.Reads ? SeriesRule.Mean : SeriesRule.Sum;

    private static ChartMeasure Days() => new(Strings.Chart_Measure_Days, SeriesWhat.Days, SeriesRule.Days, Lower(Strings.Chart_Measure_Days),
        v => Count(v, Strings.Count_Days_One, Strings.Count_Days_Many), oneDay: Strings.Chart_OneDay_Done);

    private static ChartMeasure FreeDays() => new(Strings.Chart_Measure_FreeDays, SeriesWhat.Days, SeriesRule.Days, Lower(Strings.Chart_Measure_FreeDays),
        v => Count(v, Strings.Count_FreeDays_One, Strings.Abstinence_CleanDays), oneDay: Strings.Chart_OneDay_Free);

    private static ChartMeasure Times() => new(Strings.Chart_Measure_Times, SeriesWhat.Times, SeriesRule.Sum, Lower(Strings.Chart_Measure_Times),
        v => Count(v, Strings.Count_Times_One, Strings.Count_Times_Many));

    private static ChartMeasure Sessions() => new(Strings.Chart_Measure_Sessions, SeriesWhat.Times, SeriesRule.Sum, Lower(Strings.Chart_Measure_Sessions),
        v => Count(v, Strings.Sessions_Count_One, Strings.Sessions_Count_Many));

    private static ChartMeasure Sets() => new(Strings.Chart_Measure_Sets, SeriesWhat.Times, SeriesRule.Sum, Lower(Strings.Chart_Measure_Sets),
        v => Count(v, Strings.Count_Sets_One, Strings.Count_Sets_Many));

    private static ChartMeasure Time() => new(Strings.Chart_Measure_Time, SeriesWhat.Duration, SeriesRule.Sum, Lower(Strings.Chart_Measure_Time), Span, isTime: true);

    private static MeasureNature NatureOf(MetricDefinition f, IReadOnlyList<UnitOfMeasure> units, IReadOnlyList<ScaleTemplate> scales)
        => MeasureRules.Of(f.Type, f.ScaleTemplateId is { } s && scales.Any(x => x.Id == s), units.FirstOrDefault(x => x.Id == f.UnitOfMeasureId));

    private static IEnumerable<ChartMeasure> Field(
        MetricDefinition f, Func<MeasureNature, bool, SeriesRule> ruleOf, IReadOnlyList<UnitOfMeasure> units, IReadOnlyList<ScaleTemplate> scales)
    {
        var scale = f.ScaleTemplateId is { } s ? scales.FirstOrDefault(x => x.Id == s) : null;
        var unit = f.UnitOfMeasureId is { } u ? units.FirstOrDefault(x => x.Id == u) : null;
        var isTime = f.Type == MetricType.Seconds;
        var label = unit is null || isTime ? null : UnitLabel.For(unit);
        Func<decimal, string> write = scale is not null ? v => ScaleText.Short(scale, v) : isTime ? Span : v => UnitLabel.WithValue(AmountText.Number(v, 2), label);
        var nature = NatureOf(f, units, scales);
        ChartMeasure Of(string name, SeriesRule rule) => new(name, SeriesWhat.Measure, rule, label ?? Lower(isTime ? Strings.Chart_Measure_Time : f.Name), write, f.Id, scale, isTime,
            isTime ? 1 / (SecondsDisplay.ConvertToUnit(1, unit?.Code) ?? 1) : 1);

        var rule = ruleOf(nature, scale is not null);
        yield return Of(rule == SeriesRule.Highest ? Fmt(Strings.Chart_Measure_Highest, f.Name) : f.Name, rule);
        // Di un'unità inventata non si sa se i valori si sommano (euro) o si leggono (mmHg): si danno tutti e due i modi.
        if (nature == MeasureNature.Both && rule == SeriesRule.Sum) yield return Of(Fmt(Strings.Chart_Measure_Average, f.Name), SeriesRule.Mean);
    }

    private static string Span(decimal seconds) => AmountText.Span((long)Math.Round(seconds, MidpointRounding.AwayFromZero));

    private static string Count(decimal n, string one, string many) => AmountText.Count(n, one, many);

    /// <summary>Un nome da titolo dentro una frase: «Passi» → «passi». Una sigla («PR») resta com'è.</summary>
    private static string Lower(string name)
        => name.Length > 1 && char.IsLower(name[1]) ? char.ToLower(name[0], CultureInfo.CurrentCulture) + name[1..] : name;

    private static string Fmt(string format, string arg) => string.Format(CultureInfo.CurrentCulture, format, arg);
}
