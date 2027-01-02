using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Data.Services;

public sealed class RunningTimerService(IDbContextFactory<RecordumDbContext> dbFactory, IClock clock, IEventBus eventBus, IResetTimeResolver resetTimes) : IRunningTimerService
{
    public async ValueTask<RunningTimer?> GetAsync(Guid habitId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return (await TimerRows.ListAsync(db, habitId, ct)).SingleOrDefault();
    }

    public async ValueTask<IReadOnlyList<RunningTimer>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await TimerRows.ListAsync(db, habitId: null, ct);
    }

    public async ValueTask<RunningTimer> StartAsync(Guid habitId, Guid? elementId, int round = 0, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (elementId is { } id) await EnsureTimeAsync(db, habitId, id, ct);
        var timer = new RunningTimer(habitId, elementId, round, clock.UtcNowMs, null, 0, []);
        await InsertAsync(db, timer, ct);
        return timer;
    }

    public async ValueTask RestoreAsync(RunningTimer was, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(was);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await InsertAsync(db, was, ct);
    }

    /// <summary>Che ce ne sia uno solo lo garantiscono le chiavi del database, non una lettura prima: fra «c'è già?» e l'inserimento un altro avvio (o un
    /// «Annulla») poteva passare.</summary>
    private async Task InsertAsync(RecordumDbContext db, RunningTimer timer, CancellationToken ct)
    {
        var row = new ActiveTimer { Id = Guid.NewGuid() };
        TimerRows.Write(db, timer, row, draft: null);
        db.ActiveTimers.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 or 1555 }) // UNIQUE o PRIMARY KEY: cronometro o bozza
        {
            throw new TimerAlreadyActiveException(timer.HabitId);
        }
        Publish(timer.HabitId, WellKnownEvents.TimerStarted);
    }

    public async ValueTask PauseAsync(Guid habitId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.ActiveTimers.FirstOrDefaultAsync(t => t.HabitNodeId == habitId, ct) is not { PausedAtMs: null } row) return;
        row.PausedAtMs = clock.UtcNowMs;
        await db.SaveChangesAsync(ct);
        Publish(habitId, WellKnownEvents.TimerPaused);
    }

    public async ValueTask ResumeAsync(Guid habitId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.ActiveTimers.FirstOrDefaultAsync(t => t.HabitNodeId == habitId, ct) is not { PausedAtMs: { } since } row) return;
        row.AccumulatedPausedMs += clock.UtcNowMs - since;
        row.PausedAtMs = null;
        await db.SaveChangesAsync(ct);
        Publish(habitId, WellKnownEvents.TimerResumed);
    }

    public async ValueTask SwitchToAsync(Guid habitId, Guid elementId, int round, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var (row, draft, timer) = await OpenAsync(db, habitId, ct);
        await EnsureTimeAsync(db, habitId, elementId, ct);
        TimerRows.Write(db, timer.SwitchTo(elementId, round, clock.UtcNowMs), row, draft);
        await db.SaveChangesAsync(ct);
    }

    public async ValueTask<StoppedTimer> StopAndRecordAsync(Guid habitId, IReadOnlyList<RecordingValue>? beside = null, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var (row, draft, timer) = await OpenAsync(db, habitId, ct);
        var now = clock.UtcNowMs;
        var endMs = timer.PausedAtMs ?? now;
        var (content, loose, rounds) = Place(db, await ContentRows.LoadAsync(db, [habitId], ct), habitId, timer.TimesAt(now));

        var record = new Completion { Id = Guid.NewGuid(), HabitNodeId = habitId, CompletedAt = DateTimeOffset.FromUnixTimeMilliseconds(endMs).UtcDateTime, CompletedAtMs = endMs };
        db.Completions.Add(record);
        await RecordingRows.PutAsync(db, content, record, [.. loose, .. beside ?? []], rounds, ct);
        await RecordingRows.SettleAsync(db, record, resetTimes, ct);
        // La registrazione e il cronometro insieme: se qualcosa va storto resta tutto com'era, e la sessione non si perde né si raddoppia.
        await RemoveAsync(db, habitId, row, draft, ct);
        eventBus.Publish(new CompletionRecordedPayload(record.Id, habitId, record.CompletedAt));
        Publish(habitId, WellKnownEvents.TimerStopped);
        return new StoppedTimer(record.Id, timer, (int)(timer.TotalMs(now) / 1000));
    }

    public async ValueTask<int> DiscardAsync(Guid habitId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var (row, draft, timer) = await OpenAsync(db, habitId, ct);
        await RemoveAsync(db, habitId, row, draft, ct);
        Publish(habitId, WellKnownEvents.TimerStopped);
        return (int)(timer.TotalMs(clock.UtcNowMs) / 1000);
    }

    private static async Task<(ActiveTimer Row, RecordDraft? Draft, RunningTimer Timer)> OpenAsync(RecordumDbContext db, Guid habitId, CancellationToken ct)
    {
        var row = await db.ActiveTimers.FirstOrDefaultAsync(t => t.HabitNodeId == habitId, ct) ?? throw new ActiveTimerNotFoundException(habitId);
        var draft = await db.RecordDrafts.FirstOrDefaultAsync(d => d.HabitNodeId == habitId, ct);
        return (row, draft, TimerRows.Read(row, draft?.PayloadJson));
    }

    private static async Task RemoveAsync(RecordumDbContext db, Guid habitId, ActiveTimer row, RecordDraft? draft, CancellationToken ct)
    {
        db.ActiveTimers.Remove(row);
        if (draft is not null) db.RecordDrafts.Remove(draft);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Un altro «ferma» è arrivato prima: la sessione l'ha registrata lui.
            throw new ActiveTimerNotFoundException(habitId);
        }
    }

    private static async Task EnsureTimeAsync(RecordumDbContext db, Guid habitId, Guid elementId, CancellationToken ct)
    {
        if ((await ContentRows.LoadAsync(db, [habitId], ct)).Time(habitId, elementId) is null)
            throw new ArgumentException($"{elementId} non è un tempo dell'abitudine {habitId}.", nameof(elementId));
    }

    /// <summary>Ogni tempo dove sta il suo elemento. Se non c'è più, dove l'abitudine tiene il suo; se non ne ha, in uno messo da parte: chi si è cronometrato
    /// non perde niente perché nel frattempo l'abitudine è cambiata.</summary>
    private (ContentRows Content, List<RecordingValue> Loose, List<RecordingRound> Rounds) Place(
        RecordumDbContext db, ContentRows content, Guid habitId, IReadOnlyList<TakenTime> times)
    {
        var placed = new Dictionary<(Guid? Block, int Round, Guid Element), TakenTime>();
        foreach (var time in times)
        {
            var place = (time.Element is { } id ? content.Time(habitId, id) : null) ?? content.SessionTime(habitId);
            if (place is null) (content, place) = content.WithAside(db, clock, habitId, ElementKind.Time);
            var key = (place.BlockId, place.BlockId is null ? 0 : time.Round, place.Id);
            placed[key] = placed.TryGetValue(key, out var before) ? before.And(time) : time;
        }

        return (content, [.. placed.Where(p => p.Key.Block is null).Select(Value)],
            [.. placed.Where(p => p.Key.Block is not null).GroupBy(p => (p.Key.Round, p.Key.Block)).OrderBy(r => r.Key.Round).Select(r => new RecordingRound(null, r.Key.Block!.Value, [.. r.Select(Value)]))]);

        static RecordingValue Value(KeyValuePair<(Guid? Block, int Round, Guid Element), TakenTime> time) => new(
            time.Key.Element, Seconds: time.Value.Seconds, StartedAt: DateTimeOffset.FromUnixTimeMilliseconds(time.Value.StartedAtMs),
            EndedAt: DateTimeOffset.FromUnixTimeMilliseconds(time.Value.EndedAtMs), PausedSeconds: time.Value.PausedSeconds);
    }

    private void Publish(Guid habitId, EventName name) => eventBus.Publish(new TimerChangedPayload(habitId, name));
}
