#pragma warning disable CA1863 // CompositeFormat caching not worth it for a few labels per chart
using System.Globalization;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Charts;

/// <summary>Una riga sotto il grafico: di chi è quel colore, e i suoi numeri; o perché non si vede.</summary>
public sealed record ChartLine(string Name, string? ColorHex, string Text, bool IsDrawn);

/// <summary>Un grafico dell'utente pronto da disegnare: un riquadro per metro, uno sotto l'altro con gli stessi giorni. Umore e
/// chilometri su un asse solo si schiaccerebbero a vicenda.</summary>
public sealed record ChartPicture(IReadOnlyList<ChartRenderModel> Panels, IReadOnlyList<ChartLine> Lines)
{
    /// <summary>«24 set – 22 dic 2026, settimana per settimana»: che cosa si sta guardando.</summary>
    public string Caption { get; init; } = "";

    /// <summary>Perché non c'è niente da disegnare, e che cosa fare; null se il grafico c'è.</summary>
    public string? Problem { get; init; }
}

/// <summary>Dalle scelte dell'utente (salvate o no) a ciò che si disegna.</summary>
public sealed class ChartComposer(
    IHabitNodeService nodes, IHabitConfigService configs, IMetricDefinitionService metrics, IReferenceDataQueryService refData,
    IHabitSeriesQueryService series, IHabitStartQueryService starts, IResetTimeResolver resetTimes, IClock clock)
{
    private sealed record Drawn(int Line, ChartMeasure Measure, IReadOnlyList<ChartPoint> Points);

    /// <summary>Che cosa di un'abitudine si può mostrare; niente se non c'è più.</summary>
    /// <param name="saved">Il campo di una linea già salvata: se intanto è stato tolto c'è lo stesso, in fondo, perché i suoi valori restano.</param>
    public async Task<IReadOnlyList<ChartMeasure>> MeasuresAsync(Guid habitNodeId, Guid? saved = null, CancellationToken ct = default)
        => await nodes.GetAsync(habitNodeId, ct).ConfigureAwait(false) is { } node ? await MeasuresOfAsync(node, saved, ct).ConfigureAwait(false) : [];

    private async Task<IReadOnlyList<ChartMeasure>> MeasuresOfAsync(HabitNode node, Guid? saved, CancellationToken ct)
    {
        var config = await configs.GetAsync(node.Id, ct).ConfigureAwait(false);
        var fields = await metrics.ListByHabitAsync(node.Id, ct: ct).ConfigureAwait(false);
        var gone = saved is null || fields.Any(f => f.Id == saved) ? null
            : (await metrics.ListByHabitAsync(node.Id, includeRemoved: true, ct).ConfigureAwait(false)).FirstOrDefault(f => f.Id == saved);
        return ChartMeasures.Of(node.HabitType ?? HabitType.Action, config, fields,
            await refData.ListUnitsAsync(ct).ConfigureAwait(false), await refData.ListScalesAsync(ct).ConfigureAwait(false), gone);
    }

    /// <summary>La misura che una serie salvata indica. Un campo cancellato o una lettura che non esiste più lasciano la prima.</summary>
    public static ChartMeasure Pick(IReadOnlyList<ChartMeasure> measures, Guid? fieldId, string? key)
    {
        ArgumentNullException.ThrowIfNull(measures);
        return measures.FirstOrDefault(m => m.FieldId == fieldId && m.Key == key) ?? measures.FirstOrDefault(m => m.FieldId == fieldId) ?? measures[0];
    }

    /// <summary>La lettura scelta per una riga: la dice il suo numero d'ordine, che resta suo anche quando un'altra riga se ne va con
    /// la sua abitudine.</summary>
    public static string? MeasureKey(ChartConfig config, ChartSeries row)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(row);
        return config.Measures?.ElementAtOrDefault(row.SortOrder);
    }

    /// <summary>Il nome che una serie ha finché l'utente non gliene dà uno.</summary>
    public static string NameOf(string habit, ChartMeasure measure, int howMany)
    {
        ArgumentNullException.ThrowIfNull(measure);
        return howMany > 1 ? $"{habit} · {measure.Name}" : habit;
    }

    public async Task<ChartPicture> ComposeAsync(Chart chart, IReadOnlyList<ChartSeries> rows, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(rows);
        var kind = ChartKindParser.Parse(chart.ChartType);
        var config = ChartConfig.Parse(chart.ConfigJson);
        var span = ChartTokens.Span(config.Bucket);

        var born = new Dictionary<Guid, DateOnly>();
        var alive = new HabitNode?[rows.Count];
        for (var i = 0; i < rows.Count; i++)
        {
            // I giri di un blocco e le linee «in tutte le abitudini» li disegneranno le schermate nuove: qui nessuno li sa scrivere.
            if (rows[i] is { HabitNodeId: { } habit, BlockId: null }) alive[i] = await nodes.GetAsync(habit, ct).ConfigureAwait(false);
            if (alive[i] is { } n && !born.ContainsKey(n.Id)) born[n.Id] = await starts.GetStartDayAsync(n.Id, ct).ConfigureAwait(false);
        }
        // Il periodo è del grafico intero, che può avere abitudini con giornate che cominciano a ore diverse: vale quella dell'app.
        var today = (await resetTimes.GetAppDayBoundaryAsync(ct).ConfigureAwait(false)).Today(clock);
        var (from, to) = Window(config, today, born.Values);
        var first = SeriesBuckets.StartOf(from, span);
        var period = DayText.Range(from, to);
        var caption = kind == ChartKind.Pie ? period : string.Format(CultureInfo.CurrentCulture, span switch
        {
            SeriesSpan.Week => Strings.Chart_Caption_Week, SeriesSpan.Month => Strings.Chart_Caption_Month, _ => Strings.Chart_Caption_Day,
        }, period);

        var lines = new ChartLine[rows.Count];
        var drawn = new List<Drawn>();
        ChartMeasure? undrawn = null;
        for (var i = 0; i < rows.Count; i++)
        {
            if (alive[i] is not { } node) { lines[i] = new ChartLine(rows[i].Label ?? "—", null, Strings.Chart_Line_Gone, false); continue; }
            var measures = await MeasuresOfAsync(node, rows[i].ElementId, ct).ConfigureAwait(false);
            var measure = Pick(measures, rows[i].ElementId, MeasureKey(config, rows[i]));
            var line = new ChartLine(string.IsNullOrWhiteSpace(rows[i].Label) ? NameOf(node.Name, measure, measures.Count) : rows[i].Label!, rows[i].Color ?? node.Color, "", false);
            if (!measure.AddsUp && kind is ChartKind.Pie or ChartKind.StackedBar) { lines[i] = line with { Text = Strings.Chart_Line_NoSum }; continue; }

            undrawn ??= measure;
            var days = await series.GetAsync(node.Id, measure.What, measure.FieldId, first, to, ct).ConfigureAwait(false);
            // La prima settimana (o il primo mese) si legge intera: ciò che viene prima del periodo da solo non fa una linea.
            if (!days.Any(d => d.Day >= from)) { lines[i] = line with { Text = Strings.Chart_Line_Nothing }; continue; }
            lines[i] = line with { Text = Numbers(measure, [.. days.Where(d => d.Day >= from)], from > born[node.Id] ? from : born[node.Id], to < today ? to : today), IsDrawn = true };
            var total = days.Where(d => d.Day >= from).Sum(d => SeriesBuckets.ValueOf(d, measure.Rule));
            drawn.Add(new Drawn(i, measure, kind == ChartKind.Pie ? [new ChartPoint(0, (double)total, lines[i].Name, measure.Write(total))] : measure.Points(days, span, today)));
        }

        var time = new ChartAxisModel(Scale: ChartScale.Time)
        {
            From = first.DayNumber, To = SeriesBuckets.EndOf(SeriesBuckets.StartOf(to, span), span).DayNumber, Step = span switch { SeriesSpan.Week => 7, SeriesSpan.Month => 30, _ => 1 },
        };
        ChartRenderModel Panel(ChartMeasure measure, IReadOnlyList<ChartSeriesModel> shown, string summary) => new(kind, null, shown, time,
            // Impilate, le barre passano il tetto di ognuna.
            kind == ChartKind.StackedBar ? measure.Axis(span) with { To = null, Ticks = null } : measure.Axis(span))
        {
            EmptyText = Strings.History_List_Empty, ShowLegend = false, Summary = summary,
        };

        if (drawn.Count == 0)
            return new ChartPicture(undrawn is null ? [] : [Panel(undrawn, [], "")], lines)
            {
                Caption = caption, Problem = undrawn is not null ? null : alive.Any(n => n is not null) ? Strings.Charts_NoSum : Strings.Charts_NothingLeft,
            };
        var panels = new List<ChartRenderModel>();
        foreach (var group in drawn.GroupBy(d => d.Measure.Yardstick))
        {
            // Di una fetta interessa che parte è; la media al giorno, lì, è un numero in più.
            if (kind == ChartKind.Pie && group.Sum(d => d.Points[0].Y) is > 0 and var whole)
                foreach (var d in group)
                    lines[d.Line] = lines[d.Line] with { Text = $"{AmountText.Percent(d.Points[0].Y / whole)} · {string.Format(CultureInfo.CurrentCulture, Strings.Chart_Line_Total, d.Points[0].Reading)}" };
            var taken = new List<string>();
            foreach (var d in group) lines[d.Line] = lines[d.Line] with { ColorHex = SeriesColors.Apart(lines[d.Line].ColorHex!, taken) };
            panels.Add(Panel(group.First().Measure, [.. group.Select(d => new ChartSeriesModel(lines[d.Line].Name, lines[d.Line].ColorHex, d.Points))],
                string.Join(" ", group.Select(d => $"{lines[d.Line].Name}: {lines[d.Line].Text}."))));
        }
        if (panels.Count > 1) panels = [.. panels.Select(p => p with { AlignedWith = [.. panels.Where(o => o != p)] })];
        return new ChartPicture(panels, lines) { Caption = caption };
    }

    private static (DateOnly From, DateOnly To) Window(ChartConfig config, DateOnly today, IReadOnlyCollection<DateOnly> born)
    {
        static DateOnly? Day(string? iso) => DateOnly.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        return ChartTokens.Period(config.Range) switch
        {
            ChartPeriod.Days30 => (today.AddDays(-29), today),
            ChartPeriod.Year => (today.AddDays(-364), today),
            ChartPeriod.All => (born.Append(today).Min(), today),
            ChartPeriod.Custom when Day(config.FromIso) is { } a && Day(config.ToIso) is { } b => a <= b ? (a, b) : (b, a),
            _ => (today.AddDays(-89), today),
        };
    }

    /// <summary>«in media 5,2 km al giorno · in tutto 156 km»; di ciò che si legge, da quanto a quanto.</summary>
    private static string Numbers(ChartMeasure measure, IReadOnlyList<SeriesDay> days, DateOnly first, DateOnly last)
    {
        static string Fmt(string format, params object[] args) => string.Format(CultureInfo.CurrentCulture, format, args);
        if (days.Count == 0) return Strings.Chart_Line_Nothing;
        var values = days.Select(d => SeriesBuckets.ValueOf(d, measure.Rule)).ToList();
        var average = first > last ? null : measure.Average(days, first, last);
        var rest = measure.AddsUp ? Fmt(Strings.Chart_Line_Total, measure.Write(values.Sum()))
            : values.Min() == values.Max() ? null : Fmt(Strings.Chart_Line_Between, measure.Write(values.Min()), measure.Write(values.Max()));
        return string.Join(" · ", new[] { average is null ? null : Fmt(Strings.Chart_Line_Average, average), rest }.OfType<string>());
    }
}
