using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Data.Services;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Data.Bridge;

public sealed partial class DiaryService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IClock clock,
    ILogger<DiaryService> logger,
    IEventBus eventBus,
    IResetTimeResolver resetTimes,
    IDeviceIdentity? deviceIdentity = null) : IDiaryService
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Diary entry {NoteId} saved for habit {HabitId}")]
    private partial void LogSaved(Guid noteId, Guid habitId);

    public async ValueTask<Guid> SaveEntryAsync(Guid habitNodeId, DateOnly day, DiaryEntryDraft draft, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (!await db.HabitNodes.AnyAsync(n => n.Id == habitNodeId, ct)) throw new HabitNodeNotFoundException(habitNodeId);

        // A11/B16: il giorno di "oggi" e l'istante di una voce retroattiva vengono dal confine
        // dell'abitudine. Mezzanotte UTC poteva cadere nel giorno prima appena il confine è locale.
        var boundary = await resetTimes.GetDayBoundaryAsync(habitNodeId, ct).ConfigureAwait(false);
        bool retro = day != boundary.Today(clock);
        var instant = retro ? boundary.NoonOf(day) : clock.UtcNow;
        var completion = new Completion
        {
            Id = Guid.NewGuid(),
            HabitNodeId = habitNodeId,
            CompletedAt = instant.UtcDateTime,
            CompletedAtMs = instant.ToUnixTimeMilliseconds(),
            IsRetroactive = retro,
        };
        db.Completions.Add(completion);
        var bridge = new CompletionBridge(await OldViews.LoadAsync(db, [habitNodeId], ct), habitNodeId);
        var (content, place) = (bridge.Content, bridge.PagePlace());
        if (place is null)
        {
            place = bridge.AddAside(db, clock, ElementKind.Text);
            content = content.With(place);
        }
        // La creazione della nota è adesso anche quando la voce è datata ieri: la creazione è un fatto, la data della voce un'intenzione (famiglia C, spec §5).
        await RecordingRows.PutAsync(db, content, completion, [new RecordingValue(place.Id) { Text = draft.Text }], [], ct);
        await RecordingRows.SettleAsync(db, completion, resetTimes, ct);
        var note = completion.Texts[0];
        await NoteTagWriter.SyncAsync(db, note.Id, draft.Text, draft.PropertyTags, ct);
        var origin = deviceIdentity?.DeviceName;
        foreach (var photo in draft.Photos) db.Attachments.Add(AttachmentService.ToEntity(note.Id, photo, origin));
        // Single SaveChanges = single atomic transaction for the whole page.
        await db.SaveChangesAsync(ct);

        LogSaved(note.Id, habitNodeId);
        eventBus.Publish(new CompletionRecordedPayload(completion.Id, habitNodeId, completion.CompletedAt));
        eventBus.Publish(new NoteCreatedPayload(note.Id, habitNodeId));
        return note.Id;
    }

    public async ValueTask DeleteEntryAsync(Guid noteOrCompletionId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var page = await Pages(db)
            .Where(n => n.Id == noteOrCompletionId || n.CompletionId == noteOrCompletionId)
            .Select(n => new { n.Id, n.HabitNodeId, Record = n.CompletionId!.Value, n.Completion!.CompletedAt }).FirstOrDefaultAsync(ct);
        if (page is null) return; // not a diary entry → nothing to do

        await RecordingRows.DeleteAsync(db, page.Record, ct);
        eventBus.Publish(new NoteDeletedPayload(page.Id, page.HabitNodeId));
        eventBus.Publish(new CompletionDeletedPayload(page.Record, page.HabitNodeId, page.CompletedAt));
    }

    /// <summary>I testi che sono il valore di un elemento. La nota di una registrazione non è una pagina.</summary>
    private static IQueryable<Note> Pages(RecordumDbContext db) => db.Notes.AsNoTracking().Where(n => n.CompletionId != null && n.ElementId != null);

    public async ValueTask EditEntryAsync(Guid noteId, DiaryEntryEdit edit, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var note = await db.Notes.Include(n => n.Completion).FirstOrDefaultAsync(n => n.Id == noteId, ct);
        if (note is null) return;
        NoteRows.SetText(db, note, edit.Text);
        await NoteTagWriter.SyncAsync(db, noteId, edit.Text, edit.PropertyTags, ct);
        var origin = deviceIdentity?.DeviceName;
        foreach (var photo in edit.AddedPhotos) db.Attachments.Add(AttachmentService.ToEntity(noteId, photo, origin));
        if (edit.RemovedPhotoIds.Count > 0)
        {
            // Solo foto di QUESTA nota: un id di un'altra nota si ignora, mai cancellare foto altrui.
            var removed = edit.RemovedPhotoIds.ToList();
            db.Attachments.RemoveRange(await db.Attachments
                .Where(a => a.NoteId == noteId && removed.Contains(a.Id)).ToListAsync(ct));
        }
        if (!db.ChangeTracker.HasChanges()) return;
        note.UpdatedAtMs = clock.UtcNowMs; // anche per una modifica di soli tag/foto: e' il timbro LWW della sync
        if (note.Completion is { } record) RecordingRows.Touch(db, record);
        await db.SaveChangesAsync(ct);
        eventBus.Publish(new NoteUpdatedPayload(note.Id, note.HabitNodeId));
    }

    public async ValueTask<IReadOnlyDictionary<Guid, IReadOnlyList<EntryTag>>> GetEntryTagsAsync(
        IReadOnlyCollection<Guid> noteIds, CancellationToken ct = default)
    {
        if (noteIds.Count == 0) return new Dictionary<Guid, IReadOnlyList<EntryTag>>();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var ids = noteIds.ToHashSet();
        var rows = await (from nt in db.NoteTags.AsNoTracking()
                          join t in db.Tags.AsNoTracking() on nt.TagId equals t.Id
                          where ids.Contains(nt.NoteId)
                          select new { nt.NoteId, t.Name, nt.Source }).ToListAsync(ct);
        return rows.GroupBy(r => r.NoteId).ToDictionary(
            g => g.Key,
            g => (IReadOnlyList<EntryTag>)g.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Source).Select(r => new EntryTag(r.Name, r.Source)).ToList());
    }

    public async ValueTask<Note?> GetEntryByCompletionAsync(Guid completionId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await Pages(db).FirstOrDefaultAsync(n => n.CompletionId == completionId, ct);
    }

    public async ValueTask<IReadOnlyDictionary<Guid, DiaryEntrySummary>> GetEntrySummariesByCompletionsAsync(
        IReadOnlyCollection<Guid> completionIds, CancellationToken ct = default)
    {
        if (completionIds.Count == 0) return new Dictionary<Guid, DiaryEntrySummary>();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var ids = completionIds.ToHashSet();
        var notes = await Pages(db)
            .Where(n => ids.Contains(n.CompletionId!.Value)).OrderBy(n => n.Element!.SortOrder).ThenBy(n => n.ElementId)
            .Select(n => new { n.Id, CompletionId = n.CompletionId!.Value, n.BodyMd }).ToListAsync(ct);
        var tags = await GetEntryTagsAsync(notes.Select(n => n.Id).ToList(), ct);
        return notes.DistinctBy(n => n.CompletionId).ToDictionary(n => n.CompletionId,
            n => new DiaryEntrySummary(n.Id, n.BodyMd, tags.GetValueOrDefault(n.Id) ?? []));
    }
}
