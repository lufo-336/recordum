using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Time;
using Recordum.Data.Bridge;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Services.Aggregators;

/// <summary>
/// The core streak engine: turns a habit's completion history into a list of <see cref="StreakRun"/>s.
/// It is "scheduling-aware" because a missed day only breaks a streak when the habit was actually
/// scheduled that day (via <see cref="IScheduleEvaluator"/>).
///
/// <para>The behavior is composed from three orthogonal strategies, each resolved from keyed DI so a
/// habit's config selects the right one without any <c>switch</c> here:</para>
/// <list type="bullet">
///   <item><b>streak mode</b> — how a day "counts" (Daily / Weekly / Occurrences / Both).</item>
///   <item><b>recovery policy</b> — what a miss does (None breaks immediately; GraceDay tolerates one;
///   Manual waits for the user; Retroactive lets a late completion heal the gap).</item>
/// </list>
///
/// <para>Two things sit outside that matrix: <b>pauses</b> (<see cref="IStreakPauseService"/>) freeze a
/// run — paused days are neither clean nor a break — and <b>abstinence</b> (Resistance habits), whose
/// semantics are inverted (a "completion" is a relapse), so it short-circuits to
/// <c>ComputeAbstinenceAsync</c>, which reads the <c>abstinence_period</c> rows directly.</para>
/// </summary>
public sealed class SchedulingAwareStreakAggregator(
    IHabitNodeService nodes,
    IHabitConfigService configs,
    ICompletionService completions,
    IStreakPauseService pauses,
    IScheduleEvaluator scheduler,
    [FromKeyedServices(StreakMode.Daily)] IStreakModeEvaluator dailyEval,
    [FromKeyedServices(StreakMode.Weekly)] IStreakModeEvaluator weeklyEval,
    [FromKeyedServices(StreakMode.Occurrences)] IStreakModeEvaluator occurrencesEval,
    [FromKeyedServices(StreakMode.Both)] IStreakModeEvaluator bothEval,
    [FromKeyedServices(StreakRecovery.None)] IStreakRecoveryPolicy noneRec,
    [FromKeyedServices(StreakRecovery.GraceDay)] IStreakRecoveryPolicy graceRec,
    [FromKeyedServices(StreakRecovery.Manual)] IStreakRecoveryPolicy manualRec,
    [FromKeyedServices(StreakRecovery.Retroactive)] IStreakRecoveryPolicy retroRec,
    IAbstinenceService abstinence,
    IClock clock,
    IResetTimeResolver resetTimes,
    IHabitStartQueryService starts) : IStreakAggregator
{
    public async ValueTask<IReadOnlyList<StreakRun>> GetHistoryAsync(
        Guid habitNodeId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
    {
        if (fromDate > toDate)
            throw new ArgumentException("fromDate must be <= toDate", nameof(fromDate));

        var habitNode = await nodes.GetAsync(habitNodeId, ct).ConfigureAwait(false);
        if (habitNode is null || habitNode.NodeType != NodeType.Habit)
            return Array.Empty<StreakRun>();

        var dayBoundary = await resetTimes.GetDayBoundaryAsync(habitNodeId, ct).ConfigureAwait(false);

        if (habitNode.HabitType == HabitType.Resistance)
            return await ComputeAbstinenceAsync(habitNode, fromDate, toDate, dayBoundary, ct).ConfigureAwait(false);

        // F0-2a: a habit with no config row behaves as a default daily habit instead of having no streaks.
        var cfg = (await configs.GetAsync(habitNodeId, ct).ConfigureAwait(false))?.ToRow()
                  ?? new HabitConfig { HabitNodeId = habitNodeId };

        var history = await configs.ListHistoryAsync(habitNodeId, ct).ConfigureAwait(false);
        var timeline = new HabitConfigTimeline(cfg, [.. history.Select(BridgeMaps.ToRow)], dayBoundary);
        var habitCreatedDate = dayBoundary.DayOf(habitNode.CreatedAt);
        // Il primo giorno delle altre cifre: può venire prima della creazione, con una registrazione aggiunta dopo.
        var firstDay = await starts.GetStartDayAsync(habitNodeId, ct).ConfigureAwait(false);

        // Dal lunedì: una settimana tagliata dalla finestra si giudica intera.
        var heatmap = await completions.GetHeatmapAsync(habitNodeId, ScheduleAdherence.MondayOf(fromDate), toDate, ct).ConfigureAwait(false);
        var dailyLive = heatmap.ToDictionary(c => c.Date, c => c.Count - c.RetroactiveCount);
        var dailyAll = heatmap.ToDictionary(c => c.Date, c => c.Count);

        var pauseList = await pauses.ListByHabitAsync(habitNodeId, ct).ConfigureAwait(false);

        var modeEvaluators = new Dictionary<StreakMode, IStreakModeEvaluator>
        {
            [StreakMode.Daily] = dailyEval,
            [StreakMode.Weekly] = weeklyEval,
            [StreakMode.Occurrences] = occurrencesEval,
            [StreakMode.Both] = bothEval,
        };

        var recoveryPolicies = new Dictionary<StreakRecovery, IStreakRecoveryPolicy>
        {
            [StreakRecovery.None] = noneRec,
            [StreakRecovery.GraceDay] = graceRec,
            [StreakRecovery.Manual] = manualRec,
            [StreakRecovery.Retroactive] = retroRec,
        };

        var runs = new List<StreakRun>();
        DateOnly? runStart = null;
        var runEnd = default(DateOnly);
        var length = 0;
        var recoveriesUsed = 0;
        var pendingAbsorbs = 0;
        var missesInWindow = 0;
        var windowAnchor = (DateOnly?)null;

        var today = dayBoundary.Today(clock);

        for (var day = fromDate; day <= toDate; day = day.AddDays(1))
        {
            var cfgForDay = timeline.ResolveFor(day);

            var isPaused = pauseList.Any(p => day >= p.PauseFrom && day <= p.PauseTo);
            if (isPaused)
            {
                if (runStart is not null) runEnd = day;
                continue;
            }

            // Frequenza «Libera» (solo storico): il giorno non conta e non rompe, prima di ogni valutatore —
            // Occurrences e Weekly ignorano IsScheduled e farebbero comunque una serie.
            if (cfgForDay.ScheduleType == ScheduleType.Free) continue;

            var rules = new ScheduledRules(
                cfgForDay.ScheduleType,
                cfgForDay.ScheduleDaysJson,
                cfgForDay.ScheduleWeeklyTarget,
                cfgForDay.ScheduleEveryXDays,
                cfgForDay.ScheduleMonthlyDaysJson,
                firstDay);

            // Le registrazioni fatte dopo contano solo per chi lo ha scelto: nel giorno, nella sua settimana, e prima della creazione.
            var (daily, judgedFrom) = cfgForDay.StreakRecovery == StreakRecovery.Retroactive ? (dailyAll, firstDay) : (dailyLive, habitCreatedDate);
            var isScheduled = day >= judgedFrom && scheduler.IsScheduled(day, rules);
            var completedCount = daily.GetValueOrDefault(day, 0);
            var weekState = BuildWeekState(day, cfgForDay, daily, judgedFrom, today);
            var ctx = new DayContext(day, isScheduled, IsPaused: false, CompletedValue: 0m,
                                     CompletedCount: completedCount, WeekState: weekState);
            var verdict = modeEvaluators[cfgForDay.StreakMode].Evaluate(ctx);

            // Oggi non è finito: quel che manca si può ancora fare, e fino a domani non è perso.
            if (verdict == DayVerdict.Misses && day == today) verdict = DayVerdict.Neutral;
            if (verdict == DayVerdict.Neutral) continue;

            if (verdict == DayVerdict.Counts)
            {
                runStart ??= day;
                runEnd = day;
                length++;
                // Commit any pending absorptions: a follow-up Counts day "confirms"
                // them as recoveries that bridged the gap.
                recoveriesUsed += pendingAbsorbs;
                pendingAbsorbs = 0;
                if (windowAnchor is null || day >= windowAnchor.Value.AddDays(7))
                {
                    windowAnchor = day;
                    missesInWindow = 0;
                }
                continue;
            }

            // Misses
            if (cfgForDay.StreakRecovery == StreakRecovery.Manual)
            {
                if (cfgForDay.StreakBrokenAt is { } brokenAt
                    && dayBoundary.DayOf(brokenAt) <= day
                    && runStart is { } rsm)
                {
                    runs.Add(new StreakRun(rsm, runEnd, length, false, recoveriesUsed, StreakBreakReason.Manual));
                    runStart = null; length = 0; recoveriesUsed = 0;
                    missesInWindow = 0; windowAnchor = null;
                }
                continue;
            }
            var policy = recoveryPolicies[cfgForDay.StreakRecovery];
            var absorbed = policy.TryAbsorb(new RecoveryContext(day, missesInWindow,
                cfgForDay.StreakBrokenAt, runStart ?? day));
            if (absorbed)
            {
                missesInWindow++;
                pendingAbsorbs++;
                continue;
            }
            if (runStart is { } rs)
            {
                runs.Add(new StreakRun(rs, runEnd, length, false, recoveriesUsed, StreakBreakReason.Missed));
                runStart = null; length = 0; recoveriesUsed = 0;
                pendingAbsorbs = 0;
                missesInWindow = 0; windowAnchor = null;
            }
        }

        if (runStart is { } rsFinal)
        {
            // Letto fino a oggi, un periodo che nessun giorno perso ha chiuso è quello in corso, anche se l'ultimo giorno buono
            // è venerdì e oggi è domenica (giorni liberi, settimane contate alla fine). Una lettura che si ferma prima non sa
            // che cosa è successo dopo: lì vale solo se arriva a ieri.
            var isCurrent = toDate >= today || runEnd >= today.AddDays(-1);
            runs.Add(new StreakRun(rsFinal, runEnd, length, isCurrent, recoveriesUsed, null));
        }

        return runs;
    }

    // Abstinence (Resistance): clean runs come from abstinence_period rows. Each period [start, end]
    // (or [start, today] if open) is a clean run; the gap between a period's end and the next start is
    // "relapsed, not resumed" and is not counted. Pauses freeze a run (neither clean nor break). The
    // open period is the current run. Schedule/mode/recovery do not apply. See spec 2026-06-28.
    private async ValueTask<IReadOnlyList<StreakRun>> ComputeAbstinenceAsync(
        Old.HabitNode habitNode, DateOnly fromDate, DateOnly toDate, DayBoundary day, CancellationToken ct)
    {
        var createdDate = day.DayOf(habitNode.CreatedAt);
        var lifeStart = createdDate < fromDate ? createdDate : fromDate; // full life for true lengths (CR11)
        var today = day.Today(clock);

        var periods = await abstinence.ListPeriodsAsync(habitNode.Id, lifeStart, toDate, ct).ConfigureAwait(false);
        if (periods.Count == 0) return Array.Empty<StreakRun>();

        var pauseList = await pauses.ListByHabitAsync(habitNode.Id, ct).ConfigureAwait(false);
        bool IsPaused(DateOnly d) => pauseList.Any(p => d >= p.PauseFrom && d <= p.PauseTo);

        int CleanDays(DateOnly s, DateOnly e)
        {
            var n = 0;
            for (var d = s; d <= e; d = d.AddDays(1))
                if (!IsPaused(d)) n++;
            return n;
        }

        var runs = new List<StreakRun>();
        foreach (var p in periods)
        {
            if (p.EndedAtMs == p.StartedAtMs) continue;   // durata zero (riparazione dell'unione): non è una ricaduta
            var startDay = day.DayOf(p.StartedAtMs);
            var isOpen = p.EndedAtMs is null;
            var endDay = isOpen
                ? today
                : day.DayOf(p.EndedAtMs!.Value);
            if (startDay > toDate) continue;
            if (endDay < startDay) endDay = startDay;

            var length = CleanDays(startDay, endDay);
            runs.Add(new StreakRun(startDay, endDay, length, isOpen, 0, isOpen ? null : StreakBreakReason.Lapse));
        }

        return runs.Where(r => r.End >= fromDate).ToList();
    }

    private static WeeklyPeriodState? BuildWeekState(
        DateOnly day, HabitConfig cfg, IReadOnlyDictionary<DateOnly, int> daily, DateOnly judgedFrom, DateOnly today)
    {
        if (cfg.StreakMode != StreakMode.Weekly && cfg.StreakMode != StreakMode.Both) return null;
        var weekStart = ScheduleAdherence.MondayOf(day);
        var weekEnd = weekStart.AddDays(6);
        if (judgedFrom > weekEnd) return null;   // prima di nascere non ci sono settimane
        // La settimana in cui nasce chiede solo la sua parte; di domenica può non chiedere niente, e allora vale solo se è fatta.
        var first = weekStart < judgedFrom ? judgedFrom : weekStart;
        var share = ScheduleAdherence.WeekShare(cfg.ScheduleWeeklyTarget ?? 1, first);
        var completionsSoFar = 0;
        for (var d = first; d <= day; d = d.AddDays(1))
            completionsSoFar += daily.GetValueOrDefault(d, 0);
        // La settimana in corso si giudica a oggi: raggiunto il numero vale subito, come vale subito il giorno fatto. Contando
        // «entrambe» il numero sono giorni, e una settimana raggiunta il venerdì non ne deve aggiungere uno che sabato sparisce.
        var closes = day == weekEnd || (day == today && cfg.StreakMode == StreakMode.Weekly);
        return new WeeklyPeriodState(Math.Max(1, share), completionsSoFar, closes && (share > 0 || completionsSoFar > 0));
    }
}
