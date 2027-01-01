using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Data.Bridge;

namespace Recordum.Data.Services;

public sealed partial class HabitTemplateService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IClock clock,
    IPluginContext pluginContext,
    IHabitNodeService nodes,
    IHabitConfigService configs,
    IHabitUiPrefsService uiPrefs,
    ILogger<HabitTemplateService> logger) : IHabitTemplateService
{
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public async ValueTask<Guid> CreateAsync(HabitTemplate draft, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Id == Guid.Empty) draft.Id = Guid.NewGuid();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.HabitTemplates.Add(draft);
        await db.SaveChangesAsync(ct);
        _ = clock; _ = pluginContext; _ = logger;
        return draft.Id;
    }

    public async ValueTask UpdateAsync(Guid id, Action<HabitTemplate> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var t = await db.HabitTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return;
        mutate(t);
        await db.SaveChangesAsync(ct);
    }

    public async ValueTask DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.HabitTemplates.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
    }

    public async ValueTask<HabitTemplate?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.HabitTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async ValueTask<IReadOnlyList<HabitTemplate>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.HabitTemplates.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
    }

    public async ValueTask<Guid> InstantiateAsync(Guid templateId, Guid? parentId, CancellationToken ct = default)
    {
        HabitTemplate? tmpl;
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            tmpl = await db.HabitTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == templateId, ct);
        }
        if (tmpl is null) throw new HabitTemplateNotFoundException(templateId);

        var payload = ParsePayload(tmpl.PayloadJson);
        // Un modello dell'utente si chiama come lo chiama l'utente: rinominato, dà il nome nuovo.
        return await InstantiateTreeAsync(payload, tmpl.IsOfficial ? payload.Node?.Name ?? tmpl.Name : tmpl.Name, tmpl.Description, parentId, 0, [], ct);
    }

    private async ValueTask<Guid> InstantiateTreeAsync(
        TemplatePayload payload, string name, string? description, Guid? parentId, int sortOrder, List<Guid> habits, CancellationToken ct)
    {
        var node = new HabitNode
        {
            ParentId = parentId,
            NodeType = ParseEnum(payload.Node?.NodeType, NodeType.Habit),
            HabitType = payload.Node?.HabitType is { } ht
                ? ParseEnum<HabitType>(ht, HabitType.Action)
                : null,
            Name = name,
            Description = description,
            SortOrder = sortOrder,
            Color = string.IsNullOrWhiteSpace(payload.Node?.Color) ? "#808080" : payload.Node!.Color!,
            Icon = payload.Node?.Icon,
            ResetTime = TimeOnly.TryParseExact(payload.Node?.ResetTime, ResetTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var reset) ? reset : null,
        };
        var newId = await nodes.CreateAsync(node.ToOld(), ct);
        try
        {
            await FillAsync(newId, node, payload, ct);
            if (node.NodeType == NodeType.Habit) habits.Add(newId);
            var before = habits.Count;
            var children = node.NodeType == NodeType.Group ? payload.Children ?? [] : [];
            for (var i = 0; i < children.Count; i++)
                await InstantiateTreeAsync(children[i], children[i].Node?.Name ?? name, children[i].Node?.Description, newId, i, habits, ct);
            if (node.NodeType == NodeType.Group && payload.Goal?.Habits is { } places)
                await ChooseGoalHabitsAsync(newId, [.. places.Where(p => p >= 0 && p < habits.Count - before).Select(p => habits[before + p])], ct);
        }
        catch
        {
            // Mezza composizione in Home sarebbe peggio di nessuna: finisce nel cestino, tutta insieme.
            await nodes.SoftDeleteAsync(newId, CancellationToken.None);
            throw;
        }
        return newId;
    }

    // L'obiettivo di un gruppo nomina le sue abitudini, che nascono dopo di lui.
    private async Task ChooseGoalHabitsAsync(Guid groupId, IReadOnlyCollection<Guid> chosen, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        foreach (var goal in await db.Goals.Where(g => g.HabitNodeId == groupId).ToListAsync(ct))
            goal.CountedHabitsJson = GroupGoalRule.WriteHabits(chosen);
        await db.SaveChangesAsync(ct);
    }

    private async Task FillAsync(Guid newId, HabitNode node, TemplatePayload payload, CancellationToken ct)
    {
        if (node.NodeType == NodeType.Habit)
        {
            await configs.UpsertAsync(newId, c =>
            {
                // I5: templates saved by the builder before Task 3 (wave 2.4) wrote "repeatable" at
                // the payload ROOT and had no "config" object at all — the only shape the builder
                // produced between U8 and that fix. Read it here, before the payload.Config null-guard
                // below would otherwise skip this branch entirely and silently drop the flag on
                // instantiation. The writer no longer produces this shape; this is a compatibility
                // read only, kept because the flag can still live in an already-saved local template.
                if (payload.Config is null)
                {
                    c.Repeatable = payload.RepeatableLegacy ?? false;
                    return;
                }
                c.ScheduleType = ParseEnum(payload.Config.ScheduleType, ScheduleType.Daily);
                c.ScheduleDaysJson = payload.Config.ScheduleDaysJson;
                c.ScheduleWeeklyTarget = payload.Config.ScheduleWeeklyTarget;
                c.ScheduleEveryXDays = payload.Config.ScheduleEveryXDays;
                c.ScheduleMonthlyDaysJson = payload.Config.ScheduleMonthlyDaysJson;
                c.StreakMode = ParseEnum(payload.Config.StreakMode, StreakMode.Daily);
                c.StreakRecovery = ParseEnum(payload.Config.StreakRecovery, StreakRecovery.None);
                c.HasIntegratedTimer = payload.Config.HasIntegratedTimer ?? false;
                c.TimerMode = payload.Config.TimerMode is { } tm
                    ? ParseEnum<TimerMode>(tm, TimerMode.Stopwatch)
                    : null;
                c.TimerTargetSeconds = payload.Config.TimerTargetSeconds;
                c.StreakToleranceMinutes = payload.Config.StreakToleranceMinutes;
                c.RestTimerSeconds = payload.Config.RestTimerSeconds;
                c.TimerAutoPrompt = payload.Config.TimerAutoPrompt ?? false;
                c.SessionBaseTimer = payload.Config.SessionBaseTimer ?? false;
                if (c.TimerMode == Recordum.Core.Bridge.TimerMode.Session) c.SessionBaseTimer = true;
                c.SessionCountdownSeconds = payload.Config.SessionCountdownSeconds;
                c.SessionRepeatCount = payload.Config.SessionRepeatCount;
                c.NoteMarkerColor = payload.Config.NoteMarkerColor;
                c.QuickComplete = payload.Config.QuickComplete ?? false;
                c.Repeatable = payload.Config.Repeatable ?? payload.RepeatableLegacy ?? false;
                c.SeriesLabelsJson = payload.Config.SeriesLabels is { Count: > 0 }
                    ? JsonSerializer.Serialize(payload.Config.SeriesLabels)
                    : null;
            }, ct);
        }
        await MaterializeMetricsSegmentsGoalAsync(newId, node.Name, payload, ct);

        // Presentazione per-nodo: si scrive solo se il template la dichiara, così un template
        // che non dice niente lascia ui_prefs_json NULL = "default del tipo" (governance §6).
        if (payload.UiPrefs is not { } declared) return;
        JournalPrimaryGesture? gesture = Enum.TryParse<JournalPrimaryGesture>(declared.JournalGesture, ignoreCase: true, out var g) ? g : null;
        HomeStrip? strip = Enum.TryParse<HomeStrip>(declared.Strip, ignoreCase: true, out var s) ? s : null;
        if (gesture is null && strip is null && declared.KeyFigure is null) return;
        var prefs = await uiPrefs.GetAsync(newId, ct);
        await uiPrefs.SetAsync(newId, prefs with { JournalGesture = gesture, Strip = strip, KeyFigure = declared.KeyFigure }, ct);
    }

    // Materializes the rich parts of a template payload that node + config alone drop: metrics (with
    // unit / scale resolved by code, and the scale's labels snapshotted onto the metric so the State
    // quick-add shows them), segments, and the goal. Single DbContext + transaction so the whole
    // instantiation tail is one connection open instead of N+3 (CR7) — same pattern as
    // ComposedHabitService; the timestamp/provenance interceptor still fires on SaveChanges.
    private async Task MaterializeMetricsSegmentsGoalAsync(Guid habitId, string habitName, TemplatePayload payload, CancellationToken ct)
    {
        if (payload.Metrics is not { Count: > 0 } && payload.Segments is not { Count: > 0 } && payload.Goal is null)
            return;

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var unitsByCode = await db.UnitsOfMeasure.AsNoTracking()
            .ToDictionaryAsync(u => u.Code, u => u.Id, StringComparer.OrdinalIgnoreCase, ct);
        var scalesByCode = await db.ScaleTemplates.AsNoTracking()
            .ToDictionaryAsync(s => s.Code, s => s.Id, StringComparer.OrdinalIgnoreCase, ct);

        // Risolvi-o-crea (Onda 2.5 T8): un template composto nel builder può portarsi dietro le unità
        // e le scale che ha inventato. Un codice già nel catalogo vince sempre sulla definizione
        // incorporata — così ristanziare lo stesso template non moltiplica "tazze, tazze-2, tazze-3"
        // e non ridefinisce un'unità ufficiale. Dentro la stessa transazione delle metriche.
        foreach (var u in payload.Units ?? [])
        {
            if (string.IsNullOrWhiteSpace(u.Code) || unitsByCode.ContainsKey(u.Code)) continue;
            var unit = new UnitOfMeasure
            {
                Id = Guid.NewGuid(),
                Code = u.Code,
                Name = string.IsNullOrWhiteSpace(u.Name) ? u.Code : u.Name,
                Symbol = u.Symbol,
                IsOfficial = false,
            };
            db.UnitsOfMeasure.Add(unit);
            unitsByCode[unit.Code] = unit.Id;
        }
        foreach (var s in payload.Scales ?? [])
        {
            if (string.IsNullOrWhiteSpace(s.Code) || scalesByCode.ContainsKey(s.Code)) continue;
            var (anchors, max) = ReadAnchors(s);
            var scale = new ScaleTemplate
            {
                Id = Guid.NewGuid(),
                Code = s.Code,
                Name = string.IsNullOrWhiteSpace(s.Name) ? s.Code : s.Name,
                MinValue = s.MinValue,
                MaxValue = max,
                Precision = ParseEnum(s.Precision, ScalePrecision.Integer),
                IsOfficial = false,
            };
            db.ScaleTemplates.Add(scale);
            await ScaleAnchorTags.BuildAsync(db, scale.Id, anchors, ct);
            scalesByCode[scale.Code] = scale.Id;
        }

        var metricIds = new Dictionary<int, Guid>();   // per posto nel payload: un obiettivo dice di quale campo è
        if (payload.Metrics is { Count: > 0 })
        {
            for (var i = 0; i < payload.Metrics.Count; i++)
            {
                var m = payload.Metrics[i];
                if (string.IsNullOrWhiteSpace(m.Name)) continue;

                Guid? scaleId = m.ScaleCode is { } sc && scalesByCode.TryGetValue(sc, out var scaleFound) ? scaleFound : null;
                Guid? unitId = m.Unit is { } uc && unitsByCode.TryGetValue(uc, out var u) ? u : null;

                var metric = new MetricDefinition
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = habitId,
                    Name = m.Name!,
                    Type = scaleId is null ? ParseEnum(m.Type, MetricType.Integer) : MetricType.Decimal,   // GIO-23: con una scala è sempre Decimal
                    SortOrder = i,
                    UnitOfMeasureId = unitId,
                    ScaleTemplateId = scaleId,
                };
                db.MetricDefinitions.Add(metric);
                metricIds[i] = metric.Id;
            }
        }

        if (payload.Segments is { Count: > 0 })
        {
            foreach (var s in payload.Segments)
            {
                if (string.IsNullOrWhiteSpace(s.Name)) continue;
                db.SegmentDefinitions.Add(new SegmentDefinition
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = habitId,
                    Name = s.Name!,
                    IsRest = s.IsRest,
                    SortOrder = s.SortOrder,
                    Color = s.Color,
                    DurationSeconds = s.DurationSeconds,
                });
            }
        }

        if (payload.Goal is { } g)
        {
            db.Goals.Add(new Goal
            {
                Id = Guid.NewGuid(),
                HabitNodeId = habitId,
                // Il nome proprio dell'obiettivo se il modello lo dichiara; altrimenti quello dell'abitudine
                // (CR9: mai un literal hardcoded).
                Name = string.IsNullOrWhiteSpace(g.Name) ? habitName : g.Name,
                MetricDefinitionId = g.Metric is { } place
                    ? metricIds.TryGetValue(place, out var own) ? own : null
                    : metricIds.Count > 0 ? metricIds[metricIds.Keys.Min()] : null,
                TargetValue = g.Target,
                PeriodType = ParseEnum(g.PeriodType, GoalPeriodType.Open),
                RollingDays = g.RollingDays,
                RequiredCount = g.Required,
            });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static TemplatePayload ParsePayload(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new TemplatePayload();
        try
        {
            return JsonSerializer.Deserialize<TemplatePayload>(json, s_jsonOptions) ?? new TemplatePayload();
        }
        catch (JsonException)
        {
            return new TemplatePayload();
        }
    }

    private static TEnum ParseEnum<TEnum>(string? value, TEnum fallback) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed) ? parsed : fallback;

    private sealed class TemplatePayload
    {
        public NodePayload? Node { get; set; }
        public ConfigPayload? Config { get; set; }
        public UiPrefsPayload? UiPrefs { get; set; }
        public List<MetricPayload>? Metrics { get; set; }
        public List<SegmentPayload>? Segments { get; set; }
        public GoalPayload? Goal { get; set; }

        /// <summary>Unità e scale che il template porta con sé (Onda 2.5 T8) perché il builder le ha
        /// composte insieme all'abitudine. Si risolvono per Code: se il codice esiste già si usa
        /// quello del catalogo, altrimenti si crea. Assenti = comportamento storico.</summary>
        public List<UnitDefPayload>? Units { get; set; }
        public List<ScaleDefPayload>? Scales { get; set; }

        /// <summary>Le figlie di un gruppo, nell'ordine in cui stanno: ognuna è un payload intero, anche un sottogruppo.</summary>
        public List<TemplatePayload>? Children { get; set; }

        /// <summary>Compatibility read only (I5): pre-Task-3 builder templates wrote "repeatable" at
        /// the payload root instead of nested under "config". The writer no longer produces this
        /// shape — see the comment at its read site in <see cref="HabitTemplateService.InstantiateAsync"/>.</summary>
        [JsonPropertyName("repeatable")]
        public bool? RepeatableLegacy { get; set; }
    }

    private sealed class UiPrefsPayload
    {
        /// <summary>"Diary" | "QuickNote". Chiave snake_case, valore PascalCase, come gli altri enum
        /// del payload. Null = il nodo resta senza prefs e usa il default del tipo.</summary>
        public string? JournalGesture { get; set; }
        public string? KeyFigure { get; set; }
        public string? Strip { get; set; }
    }

    private sealed class MetricPayload
    {
        public string? Name { get; set; }
        public string? Type { get; set; }
        public string? Unit { get; set; }
        public string? ScaleCode { get; set; }
    }

    private sealed class SegmentPayload
    {
        public string? Name { get; set; }
        public bool IsRest { get; set; }
        public int SortOrder { get; set; }
        public string? Color { get; set; }
        public int? DurationSeconds { get; set; }
    }

    private sealed class UnitDefPayload
    {
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Symbol { get; set; }
    }

    private sealed class ScaleDefPayload
    {
        public string? Code { get; set; }
        public string? Name { get; set; }
        public int MinValue { get; set; }
        public int MaxValue { get; set; }
        public string? Precision { get; set; }
        public List<AnchorPayload>? Anchors { get; set; }
        /// <summary>Lettura dei template vecchi: nomi in fila, scaglioni da <c>MinValue</c> in su.</summary>
        public List<string>? Labels { get; set; }
    }

    private sealed class AnchorPayload
    {
        public int Value { get; set; }
        public string? Label { get; set; }
    }

    // Un payload vecchio (solo Labels) vale scaglioni MinValue + i; se sono più dei valori, Max si allarga
    // (stessa regola della migrazione 2.20).
    private static (List<ScaleAnchorDraft> Anchors, int Max) ReadAnchors(ScaleDefPayload s)
    {
        if (s.Anchors is { Count: > 0 } a) return (a.Select(x => new ScaleAnchorDraft(x.Value, x.Label)).ToList(), s.MaxValue);
        var labels = s.Labels ?? [];
        return (labels.Select((l, i) => new ScaleAnchorDraft(s.MinValue + i, l)).ToList(),
            Math.Max(s.MaxValue, s.MinValue + labels.Count - 1));
    }

    private sealed class GoalPayload
    {
        public string? Name { get; set; }
        public decimal Target { get; set; }
        public string? Unit { get; set; }
        public string? PeriodType { get; set; }
        public int? RollingDays { get; set; }

        /// <summary>Il posto del campo contato fra le metriche; assente = il primo (i modelli di prima), <see cref="NoMetric"/> =
        /// l'obiettivo conta le registrazioni.</summary>
        public int? Metric { get; set; }
        internal const int NoMetric = -1;

        /// <summary>Solo per un gruppo: i posti delle abitudini che contano, fra tutte quelle del gruppo contate in ordine
        /// d'albero (i sottogruppi si attraversano); assente = tutte.</summary>
        public List<int>? Habits { get; set; }

        /// <summary>Solo per un gruppo: quante ne servono in un giorno; assente = tutte.</summary>
        public int? Required { get; set; }
    }

    private sealed class NodePayload
    {
        public string? Name { get; set; }
        /// <summary>Solo per le figlie: quella della radice è la descrizione del modello.</summary>
        public string? Description { get; set; }
        /// <summary>L'inizio della giornata proprio del nodo, "HH:mm".</summary>
        public string? ResetTime { get; set; }
        public string? NodeType { get; set; }
        public string? HabitType { get; set; }
        public string? Color { get; set; }
        public string? Icon { get; set; }
    }

    private sealed class ConfigPayload
    {
        public string? ScheduleType { get; set; }
        public string? ScheduleDaysJson { get; set; }
        public int? ScheduleWeeklyTarget { get; set; }
        public int? ScheduleEveryXDays { get; set; }
        public string? StreakMode { get; set; }
        public string? StreakRecovery { get; set; }
        public bool? HasIntegratedTimer { get; set; }
        public string? TimerMode { get; set; }
        public int? TimerTargetSeconds { get; set; }
        public bool? Repeatable { get; set; }
        public List<string>? SeriesLabels { get; set; }
        public int? StreakToleranceMinutes { get; set; }
        public int? RestTimerSeconds { get; set; }
        public bool? TimerAutoPrompt { get; set; }
        public string? ScheduleMonthlyDaysJson { get; set; }
        public bool? SessionBaseTimer { get; set; }
        public int? SessionCountdownSeconds { get; set; }
        public int? SessionRepeatCount { get; set; }
        public string? NoteMarkerColor { get; set; }
        public bool? QuickComplete { get; set; }
    }
}
