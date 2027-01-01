using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Data.Bridge;

namespace Recordum.Data.Services;

// La strada inversa di InstantiateAsync: da ciò che esiste al payload. Stessa classe, stesse forme: una chiave scritta qui è
// una chiave che lì si legge.
public sealed partial class HabitTemplateService
{
    private const string ResetTimeFormat = "HH:mm";

    private static readonly JsonSerializerOptions s_writeOptions = new(s_jsonOptions)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public async ValueTask<Guid> CreateFromNodeAsync(Guid nodeId, CancellationToken ct = default)
    {
        HabitNode root;
        TemplatePayload payload;
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            root = await db.HabitNodes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == nodeId, ct)
                ?? throw new HabitNodeNotFoundException(nodeId);
            var children = (await db.HabitNodes.AsNoTracking().Where(n => n.ParentId != null && !n.IsArchived)
                .OrderBy(n => n.SortOrder).ThenBy(n => n.Name).ToListAsync(ct)).ToLookup(n => n.ParentId!.Value);
            payload = await DescribeAsync(db, root, children, ct);
        }
        return await CreateAsync(new HabitTemplate
        {
            Name = root.Name,
            Description = root.Description,
            PayloadJson = JsonSerializer.Serialize(payload, s_writeOptions),
        }, ct);
    }

    private static async Task<TemplatePayload> DescribeAsync(
        RecordumDbContext db, HabitNode node, ILookup<Guid, HabitNode> childrenOf, CancellationToken ct)
    {
        var prefs = HabitUiPrefsJson.Deserialize(node.UiPrefsJson);
        var payload = new TemplatePayload
        {
            Node = new NodePayload
            {
                Name = node.Name,
                Description = node.Description,
                NodeType = node.NodeType.ToString(),
                HabitType = node.HabitType?.ToString(),
                Color = node.Color,
                Icon = node.Icon,
                ResetTime = node.ResetTime?.ToString(ResetTimeFormat, CultureInfo.InvariantCulture),
            },
            // Le colonne aperte non sono composizione: sono come si è lasciata la schermata.
            UiPrefs = prefs is { JournalGesture: null, KeyFigure: null, Strip: null }
                ? null
                : new UiPrefsPayload
                {
                    JournalGesture = prefs.JournalGesture?.ToString(),
                    KeyFigure = prefs.KeyFigure,
                    Strip = prefs.Strip?.ToString(),
                },
        };

        var metrics = (await OldFields.LoadAsync(db, [node.Id], includeRemoved: false, ct)).GetValueOrDefault(node.Id) ?? [];
        if (metrics.Count > 0)
        {
            var scaleIds = metrics.Select(m => m.ScaleTemplateId).OfType<Guid>().ToList();
            var scales = await db.ScaleTemplates.AsNoTracking().Include(s => s.Anchors).Where(s => scaleIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
            ScaleTemplate? ScaleOf(Guid? id) => id is { } found ? scales.GetValueOrDefault(found) : null;
            payload.Metrics = [.. metrics.Select(m => new MetricPayload
            {
                Name = m.Name, Type = m.Type.ToString(), Unit = m.UnitOfMeasure?.Code, ScaleCode = ScaleOf(m.ScaleTemplateId)?.Code,
            })];
            // Unità e scale di Recordum ci sono in ogni archivio; quelle dell'utente viaggiano col modello.
            payload.Units = [.. metrics.Select(m => m.UnitOfMeasure).OfType<UnitOfMeasure>().Where(u => !u.IsOfficial).DistinctBy(u => u.Id)
                .Select(u => new UnitDefPayload { Code = u.Code, Name = u.Name, Symbol = u.Symbol })];
            payload.Scales = [.. metrics.Select(m => ScaleOf(m.ScaleTemplateId)).OfType<ScaleTemplate>().Where(s => !s.IsOfficial).DistinctBy(s => s.Id)
                .Select(s => new ScaleDefPayload
                {
                    Code = s.Code, Name = s.Name, MinValue = s.MinValue, MaxValue = s.MaxValue, Precision = s.Precision.ToString(),
                    Anchors = [.. s.Anchors.OrderBy(a => a.Value).Select(a => new AnchorPayload { Value = a.Value, Label = a.Label })],
                })];
        }

        var segments = await db.SegmentDefinitions.AsNoTracking().Where(s => s.HabitNodeId == node.Id).OrderBy(s => s.SortOrder).ToListAsync(ct);
        if (segments.Count > 0)
            payload.Segments = [.. segments.Select(s => new SegmentPayload
            {
                Name = s.Name, IsRest = s.IsRest, SortOrder = s.SortOrder, Color = s.Color, DurationSeconds = s.DurationSeconds,
            })];

        var goal = await db.Goals.AsNoTracking()
            .Where(g => g.HabitNodeId == node.Id && !g.IsClosed && g.PeriodType != GoalPeriodType.Fixed)
            .OrderBy(g => g.CreatedAt).FirstOrDefaultAsync(ct);
        if (goal is not null)
            payload.Goal = new GoalPayload
            {
                Name = goal.Name == node.Name ? null : goal.Name,
                Target = goal.TargetValue,
                PeriodType = goal.PeriodType.ToString(),
                RollingDays = goal.RollingDays,
                Metric = goal.ElementId is { } id ? metrics.FindIndex(m => m.Id == id) : GoalPayload.NoMetric,
                Required = goal.RequiredCount,
                Habits = GroupGoalRule.ReadHabits(goal.CountedHabitsJson) is { } chosen
                    ? [.. HabitsUnder(node.Id, childrenOf).Select((habit, place) => (habit, place)).Where(x => chosen.Contains(x.habit)).Select(x => x.place)]
                    : null,
            };

        if (node.NodeType == NodeType.Group)
        {
            payload.Children = [];
            foreach (var child in childrenOf[node.Id]) payload.Children.Add(await DescribeAsync(db, child, childrenOf, ct));
        }
        else if (await db.HabitConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.HabitNodeId == node.Id, ct) is { } config)
        {
            payload.Config = Describe(config);
        }
        return payload;
    }

    /// <summary>Le abitudini nell'ordine in cui il modello le farà nascere.</summary>
    private static IEnumerable<Guid> HabitsUnder(Guid groupId, ILookup<Guid, HabitNode> childrenOf)
        => childrenOf[groupId].SelectMany(c => c.NodeType == NodeType.Group ? HabitsUnder(c.Id, childrenOf) : [c.Id]);

    private static ConfigPayload Describe(HabitConfig c) => new()
    {
        ScheduleType = c.ScheduleType.ToString(),
        ScheduleDaysJson = c.ScheduleDaysJson,
        ScheduleWeeklyTarget = c.ScheduleWeeklyTarget,
        ScheduleEveryXDays = c.ScheduleEveryXDays,
        ScheduleMonthlyDaysJson = c.ScheduleMonthlyDaysJson,
        StreakMode = c.StreakMode.ToString(),
        StreakRecovery = c.StreakRecovery.ToString(),
        StreakToleranceMinutes = c.StreakToleranceMinutes,
        HasIntegratedTimer = c.HasIntegratedTimer ? true : null,
        TimerMode = c.TimerMode?.ToString(),
        TimerTargetSeconds = c.TimerTargetSeconds,
        TimerAutoPrompt = c.TimerAutoPrompt ? true : null,
        RestTimerSeconds = c.RestTimerSeconds,
        SessionBaseTimer = c.SessionBaseTimer ? true : null,
        SessionCountdownSeconds = c.SessionCountdownSeconds,
        SessionRepeatCount = c.SessionRepeatCount,
        NoteMarkerColor = c.NoteMarkerColor,
        QuickComplete = c.QuickComplete ? true : null,
        Repeatable = c.Repeatable ? true : null,
        SeriesLabels = string.IsNullOrWhiteSpace(c.SeriesLabelsJson) ? null : JsonSerializer.Deserialize<List<string>>(c.SeriesLabelsJson),
    };
}
