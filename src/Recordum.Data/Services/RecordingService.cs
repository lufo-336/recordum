using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Data.Services;

public sealed class RecordingService(IDbContextFactory<RecordumDbContext> dbFactory, IEventBus eventBus, IResetTimeResolver resetTimes) : IRecordingService
{
    public async ValueTask<Guid> RecordAsync(Recording recording, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(recording);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var habit = await db.HabitNodes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == recording.HabitId, ct) ?? throw new HabitNodeNotFoundException(recording.HabitId);
        if (habit.NodeType != Core.Enums.NodeType.Habit) throw new ArgumentException("Un gruppo non si registra.", nameof(recording));

        var row = new Completion { Id = Guid.NewGuid(), HabitNodeId = habit.Id };
        db.Completions.Add(row);
        await WriteAsync(db, row, recording, ct);
        eventBus.Publish(new CompletionRecordedPayload(row.Id, row.HabitNodeId, row.CompletedAt));
        return row.Id;
    }

    public async ValueTask CorrectAsync(Guid id, Recording recording, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(recording);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await RecordingRows.Whole(db).FirstOrDefaultAsync(c => c.Id == id, ct) is not { } row) return;
        if (row.HabitNodeId != recording.HabitId) throw new ArgumentException("Una registrazione non passa a un'altra abitudine.", nameof(recording));
        await WriteAsync(db, row, recording, ct);
        eventBus.Publish(new CompletionUpdatedPayload(row.Id, row.HabitNodeId, row.CompletedAt));
    }

    private async Task WriteAsync(RecordumDbContext db, Completion row, Recording recording, CancellationToken ct)
    {
        // L'istante ha anche i decimi di millisecondo: se non cambia, non si arrotonda.
        if (row.CompletedAtMs != recording.At.ToUnixTimeMilliseconds()) (row.CompletedAt, row.CompletedAtMs) = (recording.At.UtcDateTime, recording.At.ToUnixTimeMilliseconds());
        row.IsRetroactive = recording.IsRetroactive;
        row.Label = string.IsNullOrWhiteSpace(recording.Label) ? null : recording.Label.Trim();
        await RecordingRows.PutAsync(db, await ContentRows.LoadAsync(db, [row.HabitNodeId], ct), row, recording.Values, recording.Rounds, ct);
        await RecordingRows.PutNoteAsync(db, row, recording.Note, ct);
        await RecordingRows.SettleAsync(db, row, resetTimes, ct);
        await db.SaveChangesAsync(ct);
    }

    public async ValueTask DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.Completions.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct) is not { } row) return;
        await RecordingRows.DeleteAsync(db, id, ct);
        eventBus.Publish(new CompletionDeletedPayload(row.Id, row.HabitNodeId, row.CompletedAt));
    }

    public async ValueTask<SavedRecording?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await Whole(db).FirstOrDefaultAsync(c => c.Id == id, ct) is { } row ? Read(row) : null;
    }

    public async ValueTask<IReadOnlyList<SavedRecording>> ListAsync(Guid habitId, DateOnly first, DateOnly last, CancellationToken ct = default)
    {
        if (first > last) return [];
        var (from, to) = (await resetTimes.GetDayBoundaryAsync(habitId, ct).ConfigureAwait(false)).RangeOf(first, last);
        long fromMs = from.ToUnixTimeMilliseconds(), toMs = to.ToUnixTimeMilliseconds();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await Whole(db).Where(c => c.HabitNodeId == habitId && c.CompletedAtMs >= fromMs && c.CompletedAtMs < toMs)
            .OrderBy(c => c.CompletedAtMs).ThenBy(c => c.Id).ToListAsync(ct);
        return rows.ConvertAll(Read);
    }

    private static IQueryable<Completion> Whole(RecordumDbContext db) =>
        RecordingRows.Whole(db).AsNoTracking().Include(c => c.Values).ThenInclude(v => v.Element).Include(c => c.Texts).ThenInclude(n => n.Element);

    private static SavedRecording Read(Completion row)
    {
        var (loose, rounds) = RecordingRows.Read(row);
        return new SavedRecording(row.Id, new Recording(row.HabitNodeId, DateTimeOffset.FromUnixTimeMilliseconds(row.CompletedAtMs), row.IsRetroactive, row.Label, loose, rounds)
        {
            Note = row.Texts.Find(n => n.ElementId is null)?.BodyMd,
        });
    }
}
