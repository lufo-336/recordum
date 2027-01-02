using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Recordum.Core;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Formatting;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Export;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Services.Queries;

/// <summary>Raccoglie quello che un export contiene, come dati: ogni valore di ogni registrazione, note e voci del
/// periodo, cifre. Gli istanti escono nel fuso dell'utente e ogni riga porta il giorno dell'abitudine. Le parole le
/// aggiunge chi conosce la lingua (<see cref="ExportModel.Reading"/>).</summary>
public sealed class ExportQueryService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IClock clock,
    ICompletionService completions,
    INoteService notes,
    IDiaryService diary,
    IMetricDefinitionService metrics,
    IGoalService goals,
    IHabitConfigService configs,
    IStreakAggregator streaks,
    IAbstinenceService abstinence,
    IAttachmentService attachments,
    IReferenceDataQueryService refData,
    IResetTimeResolver resetTimes,
    IHabitStartQueryService starts,
    IScheduleEvaluator scheduler) : IExportQueryService
{
    private const int MapWeeks = 53;

    /// <summary>Un nodo da esportare, coi nomi dei gruppi in cui vive.</summary>
    private sealed record Subject(HabitNode Node, IReadOnlyList<string> Groups, bool Archived);

    /// <summary>Ciò che vale per tutto l'export e si legge una volta sola.</summary>
    private sealed record Shared(
        ExportRequest Request, Dictionary<Guid, UnitOfMeasure> Units, Dictionary<Guid, ScaleTemplate> Scales,
        ILookup<Guid, Attachment> Photos);

    public async ValueTask<ExportModel> BuildAsync(ExportRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var generatedAt = Local(clock.UtcNow);
        var (subjects, title) = await SelectAsync(request, ct).ConfigureAwait(false);
        var shared = new Shared(request,
            (await refData.ListUnitsAsync(ct).ConfigureAwait(false)).ToDictionary(u => u.Id),
            (await refData.ListScalesAsync(ct).ConfigureAwait(false)).ToDictionary(s => s.Id),
            (request.Layout.Notes ? await attachments.ListAllAsync(ct).ConfigureAwait(false) : []).ToLookup(a => a.NoteId));

        var habits = new List<ExportHabitModel>(subjects.Count);
        foreach (var subject in subjects)
            habits.Add(await BuildHabitAsync(subject, shared, ct).ConfigureAwait(false));

        var from = request.From ?? (habits.Count == 0 ? request.To : habits.Min(h => h.From));
        return new ExportModel(request.Subject, title, from, request.To, generatedAt, habits);
    }

    // ---- che cosa ----

    /// <summary>Le abitudini nell'ordine della Home. Un gruppo esce come lo si vede, senza le archiviate; «tutto» è tutto.</summary>
    private async Task<(List<Subject> Subjects, string Title)> SelectAsync(ExportRequest request, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var nodes = await db.HabitNodes.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
        var byParent = nodes.OrderBy(n => n.SortOrder).ThenBy(n => n.CreatedAt).ToLookup(n => n.ParentId);
        var byId = nodes.ToDictionary(n => n.Id);

        var found = new List<Subject>();
        void Walk(HabitNode node, IReadOnlyList<string> groups, bool archived, bool withArchived)
        {
            archived |= node.IsArchived;
            if (archived && !withArchived) return;
            if (node.NodeType == NodeType.Habit) { found.Add(new Subject(node, groups, archived)); return; }
            IReadOnlyList<string> inside = [.. groups, node.Name];
            foreach (var child in byParent[node.Id]) Walk(child, inside, archived, withArchived);
        }

        if (request.Subject == ExportSubject.Library)
        {
            foreach (var root in byParent[null]) Walk(root, [], archived: false, withArchived: true);
            return (found, "Recordum");
        }

        if (request.HabitNodeId is not { } id || !byId.TryGetValue(id, out var chosen)) return (found, "");
        if (request.Subject == ExportSubject.SingleHabit && chosen.NodeType != NodeType.Habit) return (found, "");
        var above = new List<string>();
        for (var p = chosen.ParentId; p is { } pid && byId.TryGetValue(pid, out var parent); p = parent.ParentId) above.Insert(0, parent.Name);
        if (chosen.NodeType == NodeType.Habit) found.Add(new Subject(chosen, above, chosen.IsArchived));
        else foreach (var child in byParent[chosen.Id]) Walk(child, [.. above, chosen.Name], archived: false, withArchived: false);
        return (found, chosen.Name);
    }

    // ---- una abitudine ----

    private async Task<ExportHabitModel> BuildHabitAsync(Subject subject, Shared shared, CancellationToken ct)
    {
        var node = subject.Node;
        var request = shared.Request;
        // Il confine è quello dell'abitudine esportata, risolto qui dentro e non una volta per tutte:
        // un export di libreria copre abitudini con reset_time diversi, ed è tutto il punto della cascata.
        var day = await resetTimes.GetDayBoundaryAsync(node.Id, ct).ConfigureAwait(false);
        var today = day.Today(clock);
        var start = await starts.GetStartDayAsync(node.Id, ct).ConfigureAwait(false);
        var from = request.From is { } asked && asked > start ? asked : start;
        var config = await configs.GetAsync(node.Id, ct).ConfigureAwait(false);
        var isAbstinence = node.HabitType == HabitType.Resistance;

        var fields = (await metrics.ListByHabitAsync(node.Id, includeRemoved: false, ct).ConfigureAwait(false)).ToList();
        // Un campo tolto resta nelle registrazioni che aveva: il file lo dice, la scheda dell'abitudine no.
        var everField = (await metrics.ListByHabitAsync(node.Id, includeRemoved: true, ct).ConfigureAwait(false)).ToList();
        var records = isAbstinence ? [] : await RecordsAsync(node.Id, day, from, request.To, ct).ConfigureAwait(false);
        // Un campo di un blocco staccato e quello da cui viene sono una misura sola: ciò che si era registrato prima va sotto quello di oggi.
        var lineage = await LineageAsync([.. fields.Select(f => f.Id)], ct).ConfigureAwait(false);
        foreach (var value in records.SelectMany(r => r.Values).Where(v => !lineage.ContainsKey(v.MetricDefinitionId)))
            if (fields.Find(f => lineage[f.Id].Contains(value.MetricDefinitionId)) is { } now) value.MetricDefinitionId = now.Id;
        var rows = Rows(records, everField, SeriesNames(config), shared.Units, day, request.Layout.Notes);
        var periods = isAbstinence ? await PeriodsAsync(node.Id, request, ct).ConfigureAwait(false) : [];
        var done = isAbstinence ? FreeDays.Between(periods, day, from, Min(request.To, today)) : rows.Select(r => r.Day).ToHashSet();

        var noteRows = request.Layout.Notes ? await NotesAsync(node.Id, day, records, shared, ct).ConfigureAwait(false) : [];
        if (request.From is null && noteRows.Count > 0 && noteRows[0].Day < from) from = noteRows[0].Day;

        return new ExportHabitModel(node.Id, node.Name, node.HabitType ?? HabitType.Action, node.Color,
            await SummaryAsync(node, config, fields, shared, day, start, from, today, done,
                isAbstinence ? periods.Count : records.Count, ct).ConfigureAwait(false) with
            {
                TotalSeconds = records.Any(c => c.DurationSeconds is not null) ? records.Sum(c => (long)(c.DurationSeconds ?? 0)) : null,
            },
            request.Layout.Completions ? rows : [], noteRows,
            request.Layout.Heatmap ? Map(node, fields, shared, rows, done, from, Min(request.To, today)) : null)
        {
            From = from,
            Groups = subject.Groups,
            Archived = subject.Archived,
            Description = string.IsNullOrWhiteSpace(node.Description) ? null : node.Description,
            Measures = everField.Where(f => fields.Exists(x => x.Id == f.Id) || rows.Exists(r => r.Values.Any(v => v.MeasureId == f.Id)))
                .Select(f => Measure(f, rows, shared.Units)).ToList(),
            Periods = periods.Select(Row).ToList(),
        };
    }

    private async Task<IReadOnlyDictionary<Guid, HashSet<Guid>>> LineageAsync(List<Guid> ids, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await ElementLineage.ResolveAsync(db, ids, ct).ConfigureAwait(false);
    }

    private async Task<List<Old.Completion>> RecordsAsync(Guid habitId, DayBoundary day, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (from > to) return [];
        // ListByHabitAsync ha il limite superiore inclusivo: l'ultimo istante che appartiene ancora
        // alla finestra semiaperta è un tick prima del suo estremo.
        var (fromUtc, toExclusive) = day.RangeOf(from, to);
        var list = await completions.ListByHabitAsync(habitId, fromUtc, toExclusive.AddTicks(-1), take: null, ct).ConfigureAwait(false);
        return [.. list.OrderBy(c => c.CompletedAtMs)];
    }

    /// <param name="withNotes">Falso: neanche le note delle registrazioni, non solo quelle dell'abitudine. Chi le toglie
    /// prima di dare il file a qualcuno intende tutto ciò che ha scritto.</param>
    private List<ExportCompletionRow> Rows(List<Old.Completion> records, List<Old.MetricDefinition> fields, string[] seriesNames,
        Dictionary<Guid, UnitOfMeasure> units, DayBoundary day, bool withNotes)
    {
        var order = fields.Select((f, i) => (f.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return records.Select(c => new ExportCompletionRow(day.DayOf(c.CompletedAtMs), Local(c.CompletedAtMs), c.IsRetroactive)
        {
            StartedAt = c.StartedAtMs is { } s ? Local(s) : null,
            EndedAt = c.EndedAtMs is { } e ? Local(e) : null,
            DurationSeconds = c.DurationSeconds,
            Note = !withNotes || string.IsNullOrWhiteSpace(c.Notes) ? null : c.Notes,
            Values = c.Values.Where(v => order.ContainsKey(v.MetricDefinitionId))
                .OrderBy(v => v.SeriesIndex).ThenBy(v => order[v.MetricDefinitionId])
                // Una serie registrata da sola ha il nome nella registrazione; quelli in ordine valgono per le serie registrate insieme.
                .Select(v => Value(v, fields[order[v.MetricDefinitionId]], c.Label is { } label ? [label] : c.Values.Exists(o => o.SeriesIndex > 0) ? seriesNames : [], units)).ToList(),
        }).ToList();
    }

    private static ExportValueRow Value(Old.CompletionValue v, Old.MetricDefinition field, string[] seriesNames, Dictionary<Guid, UnitOfMeasure> units)
    {
        var declared = UnitCode(field, units);
        var name = v.SeriesIndex < seriesNames.Length && !string.IsNullOrWhiteSpace(seriesNames[v.SeriesIndex]) ? seriesNames[v.SeriesIndex] : null;
        var (number, unit) = v switch
        {
            { ValueDecimal: { } d } => ((decimal?)d, declared),
            { ValueInteger: { } i } => (i, declared),
            // Name the unit the exported number is actually in. A duration with no time unit
            // to convert into stays a second count, whatever the metric declares.
            { ValueSeconds: { } s } => (SecondsDisplay.ConvertToUnit(s, declared) ?? s, DurationUnit(declared)),
            _ => (null, null),
        };
        return new ExportValueRow(field.Id, field.Name, v.SeriesIndex, number, unit)
        {
            SeriesName = name,
            Seconds = v.ValueSeconds,
            Text = v.ValueText,
        };
    }

    private static ExportMeasure Measure(Old.MetricDefinition field, List<ExportCompletionRow> rows, Dictionary<Guid, UnitOfMeasure> units)
    {
        var values = rows.SelectMany(r => r.Values).Where(v => v.MeasureId == field.Id && v.Value is not null).ToList();
        var declared = UnitCode(field, units);
        var measure = new ExportMeasure(field.Id, field.Name, field.Type,
            field.Type == MetricType.Seconds ? DurationUnit(declared) : values.FirstOrDefault()?.Unit ?? declared)
        {
            UnitId = field.UnitOfMeasureId,
            ScaleId = field.ScaleTemplateId,
            Count = values.Count,
        };
        return values.Count == 0 ? measure : measure with
        {
            Total = values.Sum(v => v.Value!.Value),
            Average = Math.Round(values.Average(v => v.Value!.Value), 4),
            Minimum = values.Min(v => v.Value!.Value),
            Maximum = values.Max(v => v.Value!.Value),
        };
    }

    private static string? UnitCode(Old.MetricDefinition field, Dictionary<Guid, UnitOfMeasure> units)
        => field.UnitOfMeasureId is { } id && units.TryGetValue(id, out var unit) ? unit.Code : null;

    private static string DurationUnit(string? declared) => SecondsDisplay.IsTimeUnit(declared) ? declared! : "seconds";

    private static string[] SeriesNames(Old.HabitConfig? config)
    {
        if (string.IsNullOrWhiteSpace(config?.SeriesLabelsJson)) return [];
        try { return JsonSerializer.Deserialize<string[]>(config.SeriesLabelsJson) ?? []; }
        catch (JsonException) { return []; }
    }

    // ---- astinenza ----

    private async Task<List<AbstinencePeriod>> PeriodsAsync(Guid habitId, ExportRequest request, CancellationToken ct)
        => (await abstinence.ListPeriodsAsync(habitId, request.From ?? DateOnly.MinValue, request.To, ct).ConfigureAwait(false))
            .Where(p => p.EndedAtMs != p.StartedAtMs)   // durata zero = riparazione dell'unione, non un periodo vissuto
            .OrderBy(p => p.StartedAtMs).ToList();

    private ExportPeriodRow Row(AbstinencePeriod p)
    {
        DateTimeOffset start = Local(p.StartedAtMs);
        DateTimeOffset? end = p.EndedAtMs is { } e ? Local(e) : null;
        return new ExportPeriodRow(start, end, (end ?? Local(clock.UtcNow)) - start, end is null);
    }

    // ---- note ----

    private async Task<List<ExportNoteRow>> NotesAsync(Guid habitId, DayBoundary day, List<Old.Completion> records, Shared shared, CancellationToken ct)
    {
        var request = shared.Request;
        var list = (await notes.ListByHabitAsync(habitId, ct).ConfigureAwait(false))
            .Select(n => (Note: n, Day: NoteAnchor.For(n, day)))
            .Where(n => n.Day <= request.To && (request.From is null || n.Day >= request.From))
            .OrderBy(n => n.Day).ThenBy(n => n.Note.CreatedAt).ToList();
        var tags = await diary.GetEntryTagsAsync(list.Select(n => n.Note.Id).ToList(), ct).ConfigureAwait(false);
        var times = records.Where(c => !c.IsRetroactive).ToDictionary(c => c.Id, c => c.CompletedAtMs);

        var rows = new List<ExportNoteRow>(list.Count);
        foreach (var (note, noteDay) in list)
        {
            var photos = new List<ExportAttachmentRef>();
            foreach (var a in shared.Photos[note.Id])
                photos.Add(new ExportAttachmentRef(a.Id, a.Filename, a.MimeType, ImagePath(a))
                {
                    Content = request.Layout.Photos ? await attachments.ReadContentAsync(a.Id, ct).ConfigureAwait(false) : null,
                });
            rows.Add(new ExportNoteRow(noteDay,
                note.CompletionId is { } cid && times.TryGetValue(cid, out var ms) ? Local(ms) : null,
                note.IsRecordedText, note.BodyMd)
            {
                Tags = (tags.GetValueOrDefault(note.Id) ?? []).Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Attachments = photos,
            });
        }
        return rows;
    }

    /// <summary>Where an exported photo lives next to the document: <c>images/&lt;id:N&gt;.&lt;ext&gt;</c>. The id keeps
    /// two photos named <c>IMG_0001.jpg</c> apart.</summary>
    private static string ImagePath(Attachment a)
    {
        var ext = Path.GetExtension(a.Filename).TrimStart('.').ToLowerInvariant();
        return $"images/{a.Id:N}.{(string.IsNullOrEmpty(ext) ? "bin" : ext)}";
    }

    // ---- cifre ----

    private async Task<ExportSummary> SummaryAsync(HabitNode node, Old.HabitConfig? config, List<Old.MetricDefinition> fields, Shared shared,
        DayBoundary day, DateOnly start, DateOnly from, DateOnly today, HashSet<DateOnly> done, int records, CancellationToken ct)
    {
        // I giorni di fila sono quelli dell'abitudine, non quelli della finestra: esportare gli ultimi 30 giorni
        // non accorcia una fila di 90.
        var runs = await streaks.GetHistoryAsync(node.Id, start, today, ct).ConfigureAwait(false);
        var schedule = node.HabitType == HabitType.Resistance ? null : ScheduleAdherence.Between(scheduler, new ScheduledRules(
            config?.ScheduleType ?? ScheduleType.Daily, config?.ScheduleDaysJson, config?.ScheduleWeeklyTarget,
            config?.ScheduleEveryXDays, config?.ScheduleMonthlyDaysJson, start), from, shared.Request.To, done, today);
        var summary = new ExportSummary(runs.FirstOrDefault(r => r.IsCurrent)?.Length ?? 0, runs.Count == 0 ? 0 : runs.Max(r => r.Length), records, null, null)
        {
            StreakInWeeks = config?.StreakMode == StreakMode.Weekly,
            DaysDone = done.Count,
            DaysExpected = schedule?.Expected,
            ExpectedDaysDone = schedule?.Done,
        };

        if (node.HabitType == HabitType.Resistance || await goals.GetActiveAsync(node.Id, ct).ConfigureAwait(false) is not { } goal) return summary;
        // L'obiettivo si misura sul suo periodo, qualunque sia quello esportato.
        var (goalFrom, goalTo) = GoalWindow.Of(goal, start, today);
        var actual = await goals.ProgressAsync(goal, goalFrom, goalTo, ct).ConfigureAwait(false);
        string? unit = null;
        if (goal.ElementId is { } metricId)
        {
            // A duration metric sums value_seconds, but the target was typed in the metric's unit —
            // report both in the same unit, or a 7.5-hour night reads as 27000 against a target of 10.
            var field = fields.FirstOrDefault(m => m.Id == metricId);
            var isDuration = field?.Type == MetricType.Seconds;
            var declared = field is null ? null : UnitCode(field, shared.Units);
            actual = SecondsDisplay.ConvertTotal(actual, isDuration, declared);
            unit = isDuration ? DurationUnit(declared) : declared;
        }
        return summary with
        {
            GoalActual = actual,
            GoalTarget = goal.TargetValue,
            GoalUnit = unit,
            GoalMeasureId = goal.ElementId,
            GoalName = string.IsNullOrWhiteSpace(goal.Name) ? null : goal.Name,
        };
    }

    // ---- mappa dei giorni ----

    /// <summary>Le settimane fino alla fine del periodo, al massimo un anno; un periodo più corto dà meno colonne, così un
    /// export di 30 giorni non mostra niente degli altri undici mesi.</summary>
    private static ExportHeatmap? Map(HabitNode node, List<Old.MetricDefinition> fields, Shared shared, List<ExportCompletionRow> rows,
        HashSet<DateOnly> done, DateOnly from, DateOnly to)
    {
        if (from > to) return null;
        var lastMonday = Monday(to);
        var first = lastMonday.AddDays(-(MapWeeks - 1) * 7);
        if (from > first) first = from;
        var firstMonday = Monday(first);

        var type = node.HabitType ?? HabitType.Action;
        var scale = fields.FirstOrDefault()?.ScaleTemplateId is { } id && shared.Scales.TryGetValue(id, out var s) ? s : null;
        var values = type == HabitType.Resistance ? done.ToDictionary(d => d, _ => 1m)
            : rows.GroupBy(r => r.Day).ToDictionary(g => g.Key, g => DayValue(type, fields, [.. g]));
        var shown = values.Where(v => v.Key >= first && v.Key <= to).OrderBy(v => v.Key).ToList();
        var max = shown.Count == 0 ? 0m : shown.Max(v => v.Value);
        return new ExportHeatmap(firstMonday, (lastMonday.DayNumber - firstMonday.DayNumber) / 7 + 1, shown.Select(v =>
        {
            var at = v.Key.DayNumber - firstMonday.DayNumber;
            decimal? fraction = type == HabitType.State && scale is not null && scale.MaxValue > scale.MinValue
                ? Math.Clamp((v.Value - scale.MinValue) / (scale.MaxValue - scale.MinValue), 0m, 1m) : null;
            return new ExportHeatmapCell(at / 7, at % 7, DayIntensity.Step(type, v.Value, max, fraction));
        }).ToList());
    }

    /// <summary>Quanto vale un giorno: uno Stato la sua ultima lettura, una misura la somma, una sessione il tempo,
    /// il resto quante volte.</summary>
    private static decimal DayValue(HabitType type, List<Old.MetricDefinition> fields, List<ExportCompletionRow> rows)
    {
        if (type is HabitType.Counter or HabitType.State && fields.FirstOrDefault() is { Type: not MetricType.Text } first)
        {
            var values = rows.SelectMany(r => r.Values).Where(v => v.MeasureId == first.Id && v.Value is not null).Select(v => v.Value!.Value).ToList();
            if (values.Count > 0) return type == HabitType.State ? values[^1] : values.Sum();
        }
        var seconds = rows.Sum(r => r.DurationSeconds ?? 0);
        return seconds > 0 ? seconds : rows.Count;
    }

    private static DateOnly Monday(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
    private DateTimeOffset Local(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, clock.LocalTimeZone);
    private DateTimeOffset Local(long unixMs) => Local(DateTimeOffset.FromUnixTimeMilliseconds(unixMs));
}
