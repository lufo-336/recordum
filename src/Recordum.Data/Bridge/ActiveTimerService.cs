using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

public sealed class ActiveTimerService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IClock clock,
    ICompletionService completions,
    IEventBus eventBus) : IActiveTimerService
{
    public async ValueTask<Old.ActiveTimer> StartAsync(Guid habitNodeId, TimerMode mode, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var nowMs = clock.UtcNowMs;
        var t = new ActiveTimer
        {
            Id = Guid.NewGuid(),
            HabitNodeId = habitNodeId,
            StartedAtMs = nowMs,
            TimerMode = mode,
            SegmentIndex = mode == TimerMode.Session ? 0 : null,
        };
        db.ActiveTimers.Add(t);
        await InsertTimerAsync(db, habitNodeId, ct);
        Publish(habitNodeId, WellKnownEvents.TimerStarted);
        return t.ToOld();
    }

    public async ValueTask PauseAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var t = await db.ActiveTimers.FirstOrDefaultAsync(x => x.HabitNodeId == habitNodeId, ct);
        if (t is null || t.PausedAtMs is not null) return;
        t.PausedAtMs = clock.UtcNowMs;
        await db.SaveChangesAsync(ct);
        Publish(habitNodeId, WellKnownEvents.TimerPaused);
    }

    public async ValueTask ResumeAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var t = await db.ActiveTimers.FirstOrDefaultAsync(x => x.HabitNodeId == habitNodeId, ct);
        if (t is null || t.PausedAtMs is null) return;
        var nowMs = clock.UtcNowMs;
        t.AccumulatedPausedMs += nowMs - t.PausedAtMs.Value;
        t.PausedAtMs = null;
        await db.SaveChangesAsync(ct);
        Publish(habitNodeId, WellKnownEvents.TimerResumed);
    }

    public async ValueTask<Old.Completion> StopAsync(Guid habitNodeId, CancellationToken ct = default) =>
        (await StopWithSnapshotAsync(habitNodeId, ct)).Completion;

    public async ValueTask<TimerStopResult> StopWithSnapshotAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var t = await db.ActiveTimers.FirstOrDefaultAsync(x => x.HabitNodeId == habitNodeId, ct)
            ?? throw new ActiveTimerNotFoundException(habitNodeId);

        var endMs = t.PausedAtMs ?? clock.UtcNowMs;
        var snapshot = new ActiveTimerSnapshot(
            t.HabitNodeId, t.TimerMode, t.StartedAtMs, t.SegmentIndex, t.PausedAtMs, t.AccumulatedPausedMs);
        var duration = ElapsedSeconds(t, endMs);

        var draft = new Old.Completion
        {
            HabitNodeId = habitNodeId,
            CompletedAt = DateTimeOffset.FromUnixTimeMilliseconds(endMs).UtcDateTime,
            CompletedAtMs = endMs,
            StartedAt = DateTimeOffset.FromUnixTimeMilliseconds(t.StartedAtMs).UtcDateTime,
            StartedAtMs = t.StartedAtMs,
            EndedAt = DateTimeOffset.FromUnixTimeMilliseconds(endMs).UtcDateTime,
            EndedAtMs = endMs,
            DurationSeconds = duration,
        };

        // Prima la registrazione, poi il timer (F2a-10): se RecordAsync rifiuta la sessione (uno stato
        // senza valori) o fallisce, il timer resta e la sessione non si perde.
        // ponytail: due contesti, due transazioni — se il Remove fallisse dopo una registrazione riuscita,
        // la sessione sarebbe registrata e il timer ancora vivo; serve un'unica unità di lavoro se succede.
        draft.Id = await completions.RecordAsync(draft, values: null, interval: t.SegmentIndex ?? 0, ct);
        db.ActiveTimers.Remove(t);
        await db.SaveChangesAsync(ct);
        Publish(habitNodeId, WellKnownEvents.TimerStopped);
        return new TimerStopResult(draft, snapshot, duration);
    }

    public async ValueTask<Old.ActiveTimer> RestoreAsync(ActiveTimerSnapshot snapshot, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var t = new ActiveTimer
        {
            Id = Guid.NewGuid(),
            HabitNodeId = snapshot.HabitNodeId,
            StartedAtMs = snapshot.StartedAtMs,
            TimerMode = snapshot.TimerMode,
            SegmentIndex = snapshot.SegmentIndex,
            PausedAtMs = snapshot.PausedAtMs,
            AccumulatedPausedMs = snapshot.AccumulatedPausedMs,
        };
        db.ActiveTimers.Add(t);
        await InsertTimerAsync(db, snapshot.HabitNodeId, ct);
        Publish(snapshot.HabitNodeId, WellKnownEvents.TimerStarted);
        return t.ToOld();
    }

    // Un solo timer per abitudine lo garantisce l'indice unico ux_active_timer_habit_node_id, non una lettura prima:
    // fra "c'è già?" e l'inserimento un altro avvio (o un "Annulla") poteva passare, e usciva un DbUpdateException
    // invece della promessa del contratto (review del Task 1, onda 5).
    private const int SqliteConstraintUnique = 2067; // SQLITE_CONSTRAINT_UNIQUE

    private static async Task InsertTimerAsync(RecordumDbContext db, Guid habitNodeId, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.Sqlite.SqliteException
            { SqliteExtendedErrorCode: SqliteConstraintUnique })
        {
            throw new TimerAlreadyActiveException(habitNodeId);
        }
    }

    public async ValueTask<int> StopWithoutRecordingAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var t = await db.ActiveTimers.FirstOrDefaultAsync(x => x.HabitNodeId == habitNodeId, ct)
            ?? throw new ActiveTimerNotFoundException(habitNodeId);

        var endMs = t.PausedAtMs ?? clock.UtcNowMs;
        var elapsed = ElapsedSeconds(t, endMs);
        db.ActiveTimers.Remove(t);
        await db.SaveChangesAsync(ct);
        Publish(habitNodeId, WellKnownEvents.TimerStopped);
        return elapsed;
    }

    private void Publish(Guid habitNodeId, EventName name) => eventBus.Publish(new TimerChangedPayload(habitNodeId, name));

    /// <summary>Elapsed active seconds at <paramref name="endMs"/>, net of accumulated pauses (never negative).</summary>
    private static int ElapsedSeconds(ActiveTimer t, long endMs)
    {
        var elapsedActiveMs = endMs - t.StartedAtMs - t.AccumulatedPausedMs;
        if (elapsedActiveMs < 0) elapsedActiveMs = 0;
        return (int)(elapsedActiveMs / 1000);
    }

    public async ValueTask NextSegmentAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var t = await db.ActiveTimers.FirstOrDefaultAsync(x => x.HabitNodeId == habitNodeId, ct)
            ?? throw new ActiveTimerNotFoundException(habitNodeId);
        if (t.TimerMode != TimerMode.Session)
            throw new InvalidOperationException(
                $"NextSegment is only valid in Session mode (timer is {t.TimerMode}).");
        t.SegmentIndex = (t.SegmentIndex ?? 0) + 1;
        await db.SaveChangesAsync(ct);
    }

    public async ValueTask<Old.ActiveTimer?> GetActiveAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return (await db.ActiveTimers.AsNoTracking().FirstOrDefaultAsync(x => x.HabitNodeId == habitNodeId, ct))?.ToOld();
    }

    public async ValueTask<IReadOnlyList<Old.ActiveTimer>> ListActiveAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return (await db.ActiveTimers.AsNoTracking().ToListAsync(ct)).ConvertAll(BridgeMaps.ToOld);
    }
}
