#pragma warning disable CA1863 // CompositeFormat caching not worth it for a sentence per reload
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Services;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.HabitScreen.Detail;

/// <summary>Quanto indietro guarda il Dettaglio.</summary>
public enum TrendRange { Days30, Days90, Year, All }

/// <summary>L'andamento di una misura dell'abitudine: un grafico e una frase che dice la media, e quella del periodo prima.</summary>
public sealed partial class DetailTrendViewModel(IHabitSeriesQueryService series) : ObservableObject
{
    private DetailSubject? _subject;
    private ChartMeasure? _selected;
    private int _generation;

    [ObservableProperty] private TrendRange _range = TrendRange.Days30;
    [ObservableProperty] private ChartRenderModel? _chart;
    [ObservableProperty] private string? _caption;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSeveralMeasures))]
    private IReadOnlyList<ChartMeasure> _measures = [];

    public bool HasSeveralMeasures => Measures.Count > 1;

    /// <summary>La misura mostrata. Una casella a cui cambia l'elenco scrive null prima di rileggere la scelta: non conta.</summary>
    public ChartMeasure? SelectedMeasure
    {
        get => _selected;
        set { if (value is not null && SetProperty(ref _selected, value)) Pending = ReloadAsync(); }
    }

    /// <summary>L'ultima lettura partita.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    /// <summary>Il primo giorno che il periodo scelto conta per questa abitudine.</summary>
    public DateOnly WindowOf(DetailSubject subject) => WindowStart(subject, Range);

    public event EventHandler? RangeChanged;

    public Task LoadAsync(DetailSubject subject, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(subject);
        var chosen = _subject?.Node.Id == subject.Node.Id ? subject.Measures.FirstOrDefault(m => m.Is(_selected)) : null;
        _subject = subject;
        Measures = subject.Measures;
        _selected = chosen ?? subject.Measures[0];
        OnPropertyChanged(nameof(SelectedMeasure));
        return Pending = ReloadAsync(ct);
    }

    public Task SetRangeAsync(TrendRange range)
    {
        Range = range;
        return Pending;
    }

    public Task SetMeasureAsync(ChartMeasure measure)
    {
        SelectedMeasure = measure;
        return Pending;
    }

    partial void OnRangeChanged(TrendRange value)
    {
        Pending = ReloadAsync();
        RangeChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task ReloadAsync(CancellationToken ct = default)
    {
        if (_subject is not { } s || _selected is not { } measure) return;
        var generation = ++_generation;
        var range = Range;
        var from = WindowStart(s, range);
        var span = SpanOf(measure, range, s.Today.DayNumber - from.DayNumber + 1);
        // Le settimane si vedono intere: la prima barra non è più bassa solo perché il periodo comincia di giovedì.
        var first = SeriesBuckets.StartOf(from, span);
        if (range == TrendRange.All && first < s.Start) first = span == SeriesSpan.Week ? first : s.Start;
        var before = range == TrendRange.All ? (DateOnly?)null : from.AddDays(from.DayNumber - s.Today.DayNumber - 1);

        var days = await series.GetAsync(s.Node.Id, measure.What, measure.FieldId, before is { } b && b < first ? b : first, s.Today, ct).ConfigureAwait(true);
        if (generation != _generation) return;

        Caption = Sentence(measure, days, s, from, before, range);
        Chart = new ChartRenderModel(measure.Kind, HasSeveralMeasures ? $"{Strings.Detail_Trend_Title}, {measure.Name}" : Strings.Detail_Trend_Title,
            [new ChartSeriesModel(measure.Name, null, measure.Points([.. days.Where(d => d.Day >= first)], span, s.Today))],
            new ChartAxisModel(Scale: ChartScale.Time)
            {
                From = first.DayNumber, To = SeriesBuckets.EndOf(SeriesBuckets.StartOf(s.Today, span), span).DayNumber, Step = span switch { SeriesSpan.Week => 7, SeriesSpan.Month => 30, _ => 1 },
            },
            measure.Axis(span))
        {
            EmptyText = Strings.History_List_Empty, Summary = Caption ?? "", ShowLegend = false, References = References(s, measure, span),
        };
    }

    private static DateOnly WindowStart(DetailSubject s, TrendRange range) => range switch
    {
        TrendRange.Days90 => s.Today.AddDays(-89),
        TrendRange.Year => s.Today.AddDays(-364),
        TrendRange.All => s.Start < s.Today ? s.Start : s.Today,
        _ => s.Today.AddDays(-29),
    };

    /// <summary>I giorni fatti si contano a settimane: un giorno, fatto o non fatto, è una barra piena o niente. Il resto va giorno
    /// per giorno finché le barre ci stanno.</summary>
    private static SeriesSpan SpanOf(ChartMeasure measure, TrendRange range, int days) => days switch
    {
        > 2 * 366 => SeriesSpan.Month,
        <= 90 when measure.Rule != SeriesRule.Days => SeriesSpan.Day,
        _ => SeriesSpan.Week,
    };

    private static string? Sentence(ChartMeasure measure, IReadOnlyList<SeriesDay> days, DetailSubject s, DateOnly from, DateOnly? before, TrendRange range)
    {
        string? Average(DateOnly first, DateOnly last)
        {
            if (first < s.Start) first = s.Start;
            return first > last ? null : measure.Average([.. days.Where(d => d.Day >= first && d.Day <= last)], first, last);
        }
        if (Average(from, s.Today) is not { } now) return null;
        var sentence = string.Format(CultureInfo.CurrentCulture, Strings.Chart_Average, now);
        if (before is not { } b || Average(b, from.AddDays(-1)) is not { } then) return sentence;
        var format = range switch
        {
            TrendRange.Days90 => Strings.Chart_Before_90,
            TrendRange.Year => Strings.Chart_Before_Year,
            _ => Strings.Chart_Before_30,
        };
        return $"{sentence} {string.Format(CultureInfo.CurrentCulture, format, then)}";
    }

    /// <summary>Con che cosa si confronta una barra: quante volte a settimana chiede il programma, o l'obiettivo quando i suoi giorni
    /// sono proprio quelli di una barra.</summary>
    private static List<ChartReference> References(DetailSubject s, ChartMeasure measure, SeriesSpan span)
    {
        var lines = new List<ChartReference>();
        if (measure.Rule == SeriesRule.Days && span == SeriesSpan.Week && s.Node.HabitType != HabitType.Resistance
            && ScheduleText.PerWeek(s.Config) is > 0 and < 7 and var times)
            lines.Add(new ChartReference(times, ScheduleText.TimesAWeek(times, CultureInfo.CurrentCulture)));
        if (s.Goal is { PeriodType: GoalPeriodType.Rolling } goal && measure.AddsUp && goal.MetricDefinitionId == measure.FieldId && measure.What is SeriesWhat.Times or SeriesWhat.Measure
            && (goal.RollingDays ?? 1, span) is (1, SeriesSpan.Day) or (7, SeriesSpan.Week))
        {
            var target = measure.FromTyped(s.Goal.TargetValue);
            lines.Add(new ChartReference((double)target, string.Format(CultureInfo.CurrentCulture, Strings.Chart_Goal, measure.Write(target))));
        }
        return lines;
    }
}
