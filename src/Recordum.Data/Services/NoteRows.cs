using Microsoft.EntityFrameworkCore;
using Recordum.Core.Models;

namespace Recordum.Data.Services;

/// <summary>Le cose che valgono per ogni testo, di chiunque sia: ogni cambio lascia una versione, e prima del testo si tolgono le sue foto.</summary>
internal static class NoteRows
{
    public static void AddVersion(RecordumDbContext db, Guid noteId, string bodyMd) =>
        db.NoteHistories.Add(new NoteHistory { Id = Guid.NewGuid(), NoteId = noteId, BodyMd = bodyMd });

    /// <summary>Lo stesso testo non fa una versione.</summary>
    public static void SetText(RecordumDbContext db, Note note, string bodyMd)
    {
        if (note.BodyMd == bodyMd) return;
        note.BodyMd = bodyMd;
        AddVersion(db, note.Id, bodyMd);
    }

    /// <summary>Con chi chiama che salva. Le versioni e i tag seguono la nota.</summary>
    public static async Task RemoveAsync(RecordumDbContext db, Note note, CancellationToken ct)
    {
        db.Attachments.RemoveRange(await db.Attachments.Where(a => a.NoteId == note.Id).ToListAsync(ct));
        db.Notes.Remove(note);
    }

    /// <summary>Subito, senza passare dal contesto. Chi chiama tiene aperta la transazione.</summary>
    public static async Task DeleteAsync(RecordumDbContext db, IQueryable<Note> which, CancellationToken ct)
    {
        await db.Attachments.Where(a => which.Any(n => n.Id == a.NoteId)).ExecuteDeleteAsync(ct);
        await which.ExecuteDeleteAsync(ct);
    }
}
