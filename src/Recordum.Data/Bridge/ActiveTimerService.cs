using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Recordings;
using Recordum.Data.Services;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

/// <summary>Il cronometro come lo vedono le schermate di oggi: un tempo solo per tutta la sessione, e il numero dell'intervallo in corso.</summary>
public sealed class ActiveTimerService(IDbContextFactory<RecordumDbContext> dbFactory, IRunningTimerService timers, ICompletionService completions) : IActiveTimerService
{
    /// <param name="mode">Non conta più: che cosa si misura lo dice l'abitudine.</param>
    public async ValueTask<Old.ActiveTimer> StartAsync(Guid habitNodeId, TimerMode mode, CancellationToken ct = default)
    {
        var bridge = await OpenAsync(habitNodeId, ct);
        return ToOld(bridge.View, await timers.StartAsync(habitNodeId, bridge.TimePlace()?.Id, ct: ct));
    }

    public ValueTask PauseAsync(Guid habitNodeId, CancellationToken ct = default) => timers.PauseAsync(habitNodeId, ct);

    public ValueTask ResumeAsync(Guid habitNodeId, CancellationToken ct = default) => timers.ResumeAsync(habitNodeId, ct);

    public async ValueTask<Old.Completion> StopAsync(Guid habitNodeId, CancellationToken ct = default) =>
        (await StopWithSnapshotAsync(habitNodeId, ct)).Completion;

    public async ValueTask<TimerStopResult> StopWithSnapshotAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        var bridge = await OpenAsync(habitNodeId, ct);
        // Uno Stato non si registra senza il voto (F2a-10): il cronometro resta, e con lui il tempo.
        CompletionService.ValidatePerType(bridge.View.Type, habitNodeId, []);
        var stopped = await timers.StopAndRecordAsync(habitNodeId, bridge.CountedValues, ct);
        return new TimerStopResult((await completions.GetAsync(stopped.RecordId, ct))!, stopped.Was, stopped.Seconds);
    }

    public ValueTask RestoreAsync(RunningTimer was, CancellationToken ct = default) => timers.RestoreAsync(was, ct);

    public ValueTask<int> StopWithoutRecordingAsync(Guid habitNodeId, CancellationToken ct = default) => timers.DiscardAsync(habitNodeId, ct);

    public async ValueTask NextSegmentAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        var timer = await timers.GetAsync(habitNodeId, ct) ?? throw new ActiveTimerNotFoundException(habitNodeId);
        var view = (await OpenAsync(habitNodeId, ct)).View;
        if (!HasIntervals(view)) throw new InvalidOperationException("Si passa all'intervallo dopo solo in un'abitudine a intervalli.");
        var next = (IntervalOf(view, timer) ?? -1) + 1;
        await timers.SwitchToAsync(habitNodeId, view.Segments[next % view.Segments.Count].Id, next / view.Segments.Count, ct);
    }

    public async ValueTask<Old.ActiveTimer?> GetActiveAsync(Guid habitNodeId, CancellationToken ct = default) =>
        await timers.GetAsync(habitNodeId, ct) is { } timer ? ToOld((await OpenAsync(habitNodeId, ct)).View, timer) : null;

    public async ValueTask<IReadOnlyList<Old.ActiveTimer>> ListActiveAsync(CancellationToken ct = default)
    {
        var running = await timers.ListAsync(ct);
        if (running.Count == 0) return [];
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var views = await OldViews.LoadAsync(db, [.. running.Select(t => t.HabitId)], ct);
        return [.. running.Select(t => ToOld(views.Of(t.HabitId), t))];
    }

    private async Task<CompletionBridge> OpenAsync(Guid habitNodeId, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return new CompletionBridge(await OldViews.LoadAsync(db, [habitNodeId], ct), habitNodeId);
    }

    private static Old.ActiveTimer ToOld(OldView view, RunningTimer timer) => new()
    {
        HabitNodeId = timer.HabitId,
        StartedAtMs = timer.SinceMs,
        PausedAtMs = timer.PausedAtMs,
        AccumulatedPausedMs = timer.IdleMs,
        TimerMode = HasIntervals(view) ? TimerMode.Session : TimerMode.Stopwatch,
        SegmentIndex = IntervalOf(view, timer),
    };

    private static bool HasIntervals(OldView view) => view is { HasTimer: true, Mode: TimerMode.Session, Segments.Count: > 0 };

    /// <summary>Il numero dell'intervallo in corso, contando anche quelli dei giri di prima. Null se non sta misurando un intervallo.</summary>
    private static int? IntervalOf(OldView view, RunningTimer timer) =>
        HasIntervals(view) && view.Segments.ToList().FindIndex(s => s.Id == timer.ElementId) is >= 0 and var at ? (timer.Round * view.Segments.Count) + at : null;
}
