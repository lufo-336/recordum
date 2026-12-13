using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels.HabitScreen;

namespace Recordum.UI.Tests.Fixtures;

internal static class HabitCaseSeeds
{
    private static readonly Guid Mood5 = Guid.Parse("00000002-0000-0000-0000-000000000007");
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly int[] Days = [0, 1, 2, 4, 5, 8, 9, 10, 15, 21, 22];

    private static HabitType TypeOf(HabitCase c) => c switch
    {
        HabitCase.Action => HabitType.Action,
        HabitCase.State => HabitType.State,
        HabitCase.Abstinence => HabitType.Resistance,
        HabitCase.Journal => HabitType.Journal,
        _ => HabitType.Counter,
    };

    /// <summary>Un'abitudine del caso con tre settimane di registrazioni (l'astinenza: due periodi e una ricaduta).</summary>
    public static async Task<Guid> SeedAsync(IServiceProvider sp, HabitCase c)
    {
        var clock = (PrivateDbHost.FakeClock)sp.GetRequiredService<IClock>();
        clock.Now = Now.AddDays(-40);
        var id = await sp.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            // GIO-25: l'astinenza in ambra; in cremisi "Segna una ricaduta…" sembrava rosso d'allarme.
            NodeType = NodeType.Habit, HabitType = TypeOf(c), Name = $"Esempio {c}",
            Color = c == HabitCase.Abstinence ? "#C98A1E" : "#E11D48",
        });
        var metrics = sp.GetRequiredService<IMetricDefinitionService>();
        var configs = sp.GetRequiredService<IHabitConfigService>();
        var defs = new List<MetricDefinition>();
        async Task Metric(string name, MetricType type, int order, Guid? scale = null)
        {
            var m = new MetricDefinition { HabitNodeId = id, Name = name, Type = type, SortOrder = order, ScaleTemplateId = scale };
            await metrics.CreateAsync(m);
            defs.Add(m);
        }
        switch (c)
        {
            case HabitCase.Measured:
                await Metric("pagine", MetricType.Integer, 0);
                await configs.UpsertAsync(id, x => x.Repeatable = false);
                break;
            case HabitCase.Series:
                await Metric("ripetizioni", MetricType.Integer, 0);
                await Metric("kg", MetricType.Decimal, 1);
                break;
            case HabitCase.Session:
                await Metric("tempo", MetricType.Seconds, 0);
                await configs.UpsertAsync(id, x => { x.HasIntegratedTimer = true; x.TimerMode = TimerMode.Session; x.SessionBaseTimer = true; });
                break;
            case HabitCase.State:
                await Metric("umore", MetricType.Integer, 0, Mood5);
                break;
        }

        if (c == HabitCase.Abstinence)
        {
            var abstinence = sp.GetRequiredService<IAbstinenceService>();
            await abstinence.StartAsync(id);
            clock.Now = Now.AddDays(-12);
            await abstinence.LapseAsync(id);
            clock.Now = Now.AddDays(-11);
            await abstinence.StartAsync(id);
        }
        else if (c == HabitCase.Journal)
        {
            clock.Now = Now;
            foreach (var d in Days.Take(5))
                await sp.GetRequiredService<IDiaryService>().SaveEntryAsync(id, DateOnly.FromDateTime(Now.AddDays(-d).Date),
                    $"Giornata {d}: **lenta**, poi una passeggiata.");
        }
        else
        {
            clock.Now = Now;
            foreach (var d in Days)
            {
                var at = Now.AddDays(-d).AddHours(-1);
                // La scala prima del Decimal: dalla 2.20 il servizio rende Decimal ogni campo con scala, e il ramo
                // Decimal le dava 40–45 su una scala 1–5 (la riga leggeva «Molto buono · 40»). Valore vero in value_decimal.
                var values = defs.Select(m => m switch
                {
                    { ScaleTemplateId: not null } => new CompletionValue { MetricDefinitionId = m.Id, ValueDecimal = 1 + d % 5 },
                    { Type: MetricType.Seconds } => new CompletionValue { MetricDefinitionId = m.Id, ValueSeconds = 1200 + 60 * d },
                    { Type: MetricType.Decimal } => new CompletionValue { MetricDefinitionId = m.Id, ValueDecimal = 40 + d % 3 * 2.5m },
                    _ => new CompletionValue { MetricDefinitionId = m.Id, ValueInteger = 10 + d },
                }).ToList();
                await sp.GetRequiredService<ICompletionService>().RecordAsync(new Completion
                {
                    HabitNodeId = id, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds(),
                }, values.Count > 0 ? values : null);
            }
        }
        clock.Now = Now;
        return id;
    }
}
