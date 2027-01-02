using Recordum.Core.Models;

namespace Recordum.Core.Bridge;

/// <summary>Le pagine di un diario. Una pagina è una registrazione col testo nell'elemento Testo dell'abitudine: una nota che ha sia la registrazione sia
/// l'elemento (<see cref="Note.IsRecordedText"/>). Nascono e spariscono insieme.</summary>
public interface IDiaryService
{
    /// <summary>Creates the page of <paramref name="day"/>, the completion and its text, in one
    /// transaction, and returns the note id. The completion lands on <paramref name="day"/> (at the
    /// current time-of-day) so calendar/streak see the right day; it is retroactive when day != today.</summary>
    ValueTask<Guid> SaveEntryAsync(Guid habitNodeId, DateOnly day, DiaryEntryDraft draft, CancellationToken ct = default);

    /// <summary>Text-only entry: empty Tag row, no photos.</summary>
    ValueTask<Guid> SaveEntryAsync(Guid habitNodeId, DateOnly day, string text, CancellationToken ct = default)
        => SaveEntryAsync(habitNodeId, day, new DiaryEntryDraft(text, [], []), ct);

    /// <summary>Deletes a diary entry — the completion with its text and photos — given either the
    /// note id or the completion id. No-op if it is not a page.</summary>
    ValueTask DeleteEntryAsync(Guid noteOrCompletionId, CancellationToken ct = default);

    /// <summary>Updates the note body (+ version history, only if the text changed) and its tags. The completion
    /// changes with it: an older deletion on another device must not take the page away.</summary>
    ValueTask EditEntryAsync(Guid noteId, DiaryEntryEdit edit, CancellationToken ct = default);

    /// <summary>Text-only edit: the Tag row and photos are left as they are.</summary>
    ValueTask EditEntryAsync(Guid noteId, string text, CancellationToken ct = default)
        => EditEntryAsync(noteId, new DiaryEntryEdit(text, null, [], []), ct);

    /// <summary>Tags of each given note, ordered by name; notes without tags are omitted.</summary>
    ValueTask<IReadOnlyDictionary<Guid, IReadOnlyList<EntryTag>>> GetEntryTagsAsync(
        IReadOnlyCollection<Guid> noteIds, CancellationToken ct = default);

    /// <summary>The text of the page <paramref name="completionId"/>, or null.</summary>
    ValueTask<Note?> GetEntryByCompletionAsync(Guid completionId, CancellationToken ct = default);

    /// <summary>Maps each given completion id to the text of its page (id, body, tags ordered by name), for
    /// joining the Cronologia list to diary text in two queries; omits ids with no text.</summary>
    ValueTask<IReadOnlyDictionary<Guid, DiaryEntrySummary>> GetEntrySummariesByCompletionsAsync(
        IReadOnlyCollection<Guid> completionIds, CancellationToken ct = default);
}
