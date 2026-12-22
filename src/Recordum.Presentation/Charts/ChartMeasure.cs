#pragma warning disable CA1863 // CompositeFormat caching not worth it for a few labels per chart
using System.Globalization;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Templates;

namespace Recordum.Presentation.Charts;

/// <summary>Una cosa di un'abitudine che si può mettere in un grafico: come si chiama, da dove viene, come si raggruppa e come
/// si scrivono i suoi valori.</summary>
public sealed class ChartMeasure
{
    private readonly Func<decimal, string> _write;
    private readonly string _noun;
    private readonly ScaleTemplate? _scale;
    private readonly decimal _secondsInUnit;
    private readonly string? _oneDay;

    /// <param name="secondsInUnit">Per un tempo: quanti secondi vale 1 nell'unità in cui l'utente scrive (3600 per le ore).</param>
    /// <param name="oneDay">Per ciò che un giorno c'è o non c'è: come si dice di quel giorno («fatto», «libero»).</param>
    internal ChartMeasure(string name, SeriesWhat what, SeriesRule rule, string noun, Func<decimal, string> write, Guid? fieldId = null, ScaleTemplate? scale = null, bool isTime = false, decimal secondsInUnit = 1, string? oneDay = null)
    {
        _oneDay = oneDay;
        Name = name;
        What = what;
        Rule = rule;
        FieldId = fieldId;
        IsTime = isTime;
        _noun = noun;
        _write = write;
        _scale = scale;
        _secondsInUnit = secondsInUnit;
    }

    public string Name { get; }
    public SeriesWhat What { get; }
    public SeriesRule Rule { get; }
    public Guid? FieldId { get; }

    /// <summary>I valori sono secondi.</summary>
    public bool IsTime { get; }

    /// <summary>Si accumula (chilometri, volte, giorni) o si legge (peso, livello).</summary>
    public bool AddsUp => Rule is SeriesRule.Sum or SeriesRule.Days;

    /// <summary>Ciò che si accumula riempie una barra; ciò che si legge è un punto su una linea.</summary>
    public ChartKind Kind => AddsUp ? ChartKind.Bar : ChartKind.Line;

    /// <summary>Come la riconosce un grafico salvato, insieme al campo: non cambia col nome né con la lingua.</summary>
    public string Key => (What == SeriesWhat.Measure ? Rule.ToString() : What.ToString()).ToLowerInvariant();

    /// <summary>Due misure con lo stesso metro stanno sullo stesso asse.</summary>
    public string Yardstick => _scale is { } s ? $"scale {s.Id}" : $"{(IsTime ? "time" : _noun)} {AddsUp}";

    /// <summary>Il valore come lo legge l'utente: «7 h 30 min», «3 giorni», «Buono».</summary>
    public string Write(decimal value) => _write(value);

    /// <summary>Un numero scritto dall'utente (un obiettivo: «1,5» ore) nella stessa forma dei valori.</summary>
    public decimal FromTyped(decimal typed) => typed * _secondsInUnit;

    /// <summary>La stessa misura dopo una rilettura dell'abitudine.</summary>
    public bool Is(ChartMeasure? other) => other is not null && What == other.What && Rule == other.Rule && FieldId == other.FieldId;

    /// <summary>L'asse dei valori quando ogni barra (o punto) è un giorno, una settimana o un mese.</summary>
    public ChartAxisModel Axis(SeriesSpan span)
    {
        if (_scale is { } scale)
        {
            var named = ScaleText.Named(scale);
            return new ChartAxisModel
            {
                From = scale.MinValue, To = scale.MaxValue, WholeNumbers = true,
                Ticks = named.Count == 0 ? null
                    : [.. named.Select(a => new ChartTick(a.Value, a.Name))
                        // Un capo della scala senza nome si dice col suo numero: senza, non si sa quanto è alto l'asse.
                        .Concat(new[] { scale.MinValue, scale.MaxValue }.Where(end => named.All(a => a.Value != end)).Select(end => new ChartTick(end, ScaleText.Number(scale, end))))
                        .OrderBy(t => t.At)],
            };
        }
        // Giorno per giorno una cosa c'è o non c'è: «1 giorno al giorno» non vuol dire niente.
        if (_oneDay is not null && span == SeriesSpan.Day)
            return new ChartAxisModel { From = 0, To = 1, WholeNumbers = true, Ticks = [new ChartTick(0, ""), new ChartTick(1, _oneDay)] };
        var label = AddsUp ? Per(_noun, span) : _noun;
        if (Rule == SeriesRule.Days && span == SeriesSpan.Week)
            return new ChartAxisModel(label) { From = 0, To = 7, WholeNumbers = true, Ticks = [.. Enumerable.Range(0, 8).Select(d => new ChartTick(d, d.ToString(CultureInfo.CurrentCulture)))] };
        return new ChartAxisModel(label, IsTime ? ChartScale.Duration : ChartScale.Number)
        {
            From = AddsUp ? 0 : null, WholeNumbers = Rule == SeriesRule.Days || What == SeriesWhat.Times,
        };
    }

    /// <summary>I punti del grafico. La settimana o il mese in cui siamo dice di non essere finito.</summary>
    public IReadOnlyList<ChartPoint> Points(IReadOnlyList<SeriesDay> days, SeriesSpan span, DateOnly today)
        => SeriesBuckets.Of(days, span, Rule).Select(b => new ChartPoint(b.Start.DayNumber, (double)b.Value, Where(b.Start, span, today),
            _oneDay is not null && span == SeriesSpan.Day ? _oneDay : Write(b.Value))).ToList();

    private static string Where(DateOnly start, SeriesSpan span, DateOnly today)
    {
        var end = SeriesBuckets.EndOf(start, span);
        var name = span switch
        {
            SeriesSpan.Week => DayText.Range(start, end),
            SeriesSpan.Month => DayText.Month(start),
            _ => DayText.Long(start, today),
        };
        return span != SeriesSpan.Day && start <= today && end > today ? Fmt(Strings.Chart_SoFar, name) : name;
    }

    /// <summary>La media detta come la si pensa: «3 giorni a settimana», «5,2 km al giorno», «72,5 kg». Null senza dati, o quando
    /// un ritmo sarebbe inventato perché non è ancora passata una settimana.</summary>
    /// <param name="first">Il primo giorno che conta: l'inizio del periodo, o dell'abitudine se è cominciata dopo.</param>
    public string? Average(IReadOnlyList<SeriesDay> days, DateOnly first, DateOnly last)
    {
        ArgumentNullException.ThrowIfNull(days);
        if (days.Count == 0) return null;
        var values = days.Select(d => SeriesBuckets.ValueOf(d, Rule)).ToList();
        if (!AddsUp) return Write(values.Average());
        var length = last.DayNumber - first.DayNumber + 1;
        if (length < 7) return null;
        var perDay = values.Sum() / length;
        if (IsTime) return Per(Write(perDay < 60 ? perDay : Math.Round(perDay / 60m, MidpointRounding.AwayFromZero) * 60), SeriesSpan.Day);
        // «0,3 volte al giorno» non lo pensa nessuno: sotto l'uno al giorno si dice a settimana.
        return Rule == SeriesRule.Days || perDay < 1
            ? Per(Write(Math.Round(perDay * 7, 1, MidpointRounding.AwayFromZero)), SeriesSpan.Week)
            : Per(Write(Math.Round(perDay, 1, MidpointRounding.AwayFromZero)), SeriesSpan.Day);
    }

    private static string Per(string what, SeriesSpan span) => Fmt(span switch
    {
        SeriesSpan.Week => Strings.Chart_Per_Week,
        SeriesSpan.Month => Strings.Chart_Per_Month,
        _ => Strings.Chart_Per_Day,
    }, what);

    private static string Fmt(string format, string arg) => string.Format(CultureInfo.CurrentCulture, format, arg);
}
