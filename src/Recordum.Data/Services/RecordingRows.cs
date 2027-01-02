using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Models;
using Recordum.Core.Recordings;

namespace Recordum.Data.Services;

/// <summary>Come una registrazione diventa righe, in un posto solo. Chi chiama salva.</summary>
internal static class RecordingRows
{
    /// <param name="content">Di che cosa è fatta l'abitudine, comprese le cose tolte: le registrazioni vecchie ne hanno i valori.</param>
    /// <param name="record">Già nel contesto: nuova, o caricata da <see cref="Whole"/>. Quello che c'era e non c'è più si toglie.</param>
    public static async Task PutAsync(
        RecordumDbContext db, ContentRows content, Completion record, IReadOnlyList<RecordingValue> values, IReadOnlyList<RecordingRound> rounds, CancellationToken ct)
    {
        // Un'abitudine fatta di un blocco solo, segnata a vuoto, è una volta di quel blocco (spec §12.1).
        if (values.Count + rounds.Count == 0 && content.Now(record.HabitNodeId) is { Loose.Count: 0, Blocks: [{ } only] })
            rounds = [new RecordingRound(record.Rounds.Find(r => r.BlockId == only.Id)?.Id, only.Id, [])];

        var oldValues = record.Values.OrderBy(v => v.Id).ToList();
        var oldTexts = record.Texts.Where(n => n.ElementId is not null).ToList();
        var oldRounds = record.Rounds.ToList();
        PutValues(db, record, oldValues, oldTexts, null, values, content.Loose(record.HabitNodeId));
        foreach (var (i, round) in rounds.Index())
        {
            var link = content.Blocks(record.HabitNodeId).FirstOrDefault(l => l.BlockId == round.BlockId)
                ?? throw new ArgumentException($"Il blocco {round.BlockId} non è dell'abitudine {record.HabitNodeId}.", nameof(rounds));
            var row = round.Id is { } id ? oldRounds.Find(r => r.Id == id) : null;
            if (row is null)
            {
                row = new CompletionRound { Id = round.Id ?? Guid.NewGuid(), CompletionId = record.Id, BlockId = round.BlockId };
                db.CompletionRounds.Add(row);
            }
            else if (row.BlockId != round.BlockId) throw new ArgumentException($"Il giro {row.Id} è di un altro blocco.", nameof(rounds));
            oldRounds.Remove(row);
            row.RoundIndex = i;
            PutValues(db, record, oldValues, oldTexts, row.Id, round.Values, link.Block.Elements);
        }

        db.CompletionValues.RemoveRange(oldValues);
        foreach (var text in oldTexts) await NoteRows.RemoveAsync(db, text, ct);
        db.CompletionRounds.RemoveRange(oldRounds);
    }

    /// <summary>La nota della registrazione; vuota, si toglie.</summary>
    public static async Task PutNoteAsync(RecordumDbContext db, Completion record, string? text, CancellationToken ct)
    {
        var row = record.Texts.Find(n => n.ElementId is null);
        if (!string.IsNullOrWhiteSpace(text)) NoteRows.SetText(db, row ?? NewText(db, record, RecordIds.ForNote(record.Id), null, null), text);
        else if (row is not null) await NoteRows.RemoveAsync(db, row, ct);
    }

    /// <summary>Le ultime cose prima di salvare: i testi sono del giorno della registrazione, e chi ne ha cambiato una parte ha cambiato lei.</summary>
    public static async Task SettleAsync(RecordumDbContext db, Completion record, IResetTimeResolver resetTimes, CancellationToken ct)
    {
        if (record.Texts.Count > 0)
        {
            var day = (await resetTimes.GetDayBoundaryAsync(record.HabitNodeId, ct).ConfigureAwait(false)).DayOf(record.CompletedAtMs);
            foreach (var text in record.Texts) text.TargetDate = day;
        }
        Touch(db, record);
    }

    /// <summary>Una registrazione è una cosa sola: se è cambiato un suo valore, un suo giro o un suo testo è cambiata anche lei, o un altro dispositivo che l'ha
    /// cancellata prima si porterebbe via la correzione. Lo stesso vale per un giro.</summary>
    public static void Touch(RecordumDbContext db, Completion record)
    {
        static bool Changed(EntityState state) => state != EntityState.Unchanged;
        var parts = db.ChangeTracker.Entries<CompletionValue>().Where(e => Changed(e.State) && e.Entity.CompletionId == record.Id).Select(e => e.Entity.CompletionRoundId)
            .Concat(db.ChangeTracker.Entries<Note>().Where(e => Changed(e.State) && e.Entity.CompletionId == record.Id).Select(e => e.Entity.CompletionRoundId)).ToHashSet();
        var rounds = db.ChangeTracker.Entries<CompletionRound>().Where(e => e.Entity.CompletionId == record.Id).ToList();
        foreach (var round in rounds.Where(r => !Changed(r.State) && parts.Contains(r.Entity.Id))) round.Property(r => r.UpdatedAtMs).IsModified = true;
        if (parts.Count + rounds.Count(r => Changed(r.State)) > 0 && db.Entry(record) is { State: EntityState.Unchanged } entry) entry.Property(c => c.UpdatedAtMs).IsModified = true;
    }

    /// <summary>La registrazione coi suoi testi, le foto e tutto. In una transazione sola: a metà, i testi resterebbero fra le note libere.</summary>
    public static async Task DeleteAsync(RecordumDbContext db, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await NoteRows.DeleteAsync(db, db.Notes.Where(n => n.CompletionId == id), ct);
        await db.Completions.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Le registrazioni con tutto quello che hanno dentro.</summary>
    public static IQueryable<Completion> Whole(RecordumDbContext db) => db.Completions.AsSplitQuery().Include(c => c.Values).Include(c => c.Rounds).Include(c => c.Texts);

    /// <param name="record">Caricata da <see cref="Whole"/>. I valori vanno nell'ordine dei loro elementi, se ci sono anche quelli.</param>
    public static (List<RecordingValue> Loose, List<RecordingRound> Rounds) Read(Completion record)
    {
        var values = record.Values.Select(v => (v.CompletionRoundId, v.Element?.SortOrder, What: new RecordingValue(
                v.ElementId, v.ValueDecimal, v.ValueSeconds, Instant(v.StartedAtMs), Instant(v.EndedAtMs), v.PausedSeconds ?? 0)))
            .Concat(record.Texts.Where(n => n.ElementId is not null).Select(n => (n.CompletionRoundId, n.Element?.SortOrder, What: new RecordingValue(n.ElementId!.Value) { Text = n.BodyMd })))
            .OrderBy(v => v.SortOrder).ThenBy(v => v.What.ElementId)
            .ToLookup(v => v.CompletionRoundId, v => v.What);
        return ([.. values[null]], [.. record.Rounds.OrderBy(r => r.RoundIndex).ThenBy(r => r.Id).Select(r => new RecordingRound(r.Id, r.BlockId, [.. values[r.Id]]))]);
    }

    private static DateTimeOffset? Instant(long? ms) => ms is { } at ? DateTimeOffset.FromUnixTimeMilliseconds(at) : null;

    private static Note NewText(RecordumDbContext db, Completion record, Guid id, Guid? roundId, Guid? elementId)
    {
        var row = new Note { Id = id, HabitNodeId = record.HabitNodeId, CompletionId = record.Id, CompletionRoundId = roundId, ElementId = elementId };
        db.Notes.Add(row);
        return row;
    }

    private static void PutValues(
        RecordumDbContext db, Completion record, List<CompletionValue> old, List<Note> oldTexts, Guid? roundId, IReadOnlyList<RecordingValue> values, IEnumerable<Element> elements)
    {
        var kinds = elements.ToDictionary(e => e.Id, e => e.Kind);
        if (values.DistinctBy(v => v.ElementId).Count() != values.Count) throw new ArgumentException("Lo stesso elemento è segnato due volte nello stesso posto.", nameof(values));
        foreach (var value in values)
        {
            if (!kinds.TryGetValue(value.ElementId, out var kind)) throw new ArgumentException($"L'elemento {value.ElementId} non sta qui.", nameof(values));
            var row = old.Find(v => v.CompletionRoundId == roundId && v.ElementId == value.ElementId);
            var text = oldTexts.Find(n => n.CompletionRoundId == roundId && n.ElementId == value.ElementId);
            // Un elemento può aver cambiato specie dopo: i valori di prima restano com'erano.
            if (!Fits(kind, value) && !(value.Text is null ? row is not null && IsLike(row, value) : text is not null)) throw new ArgumentException($"Il valore di {value.ElementId} non è della sua specie ({kind}).", nameof(values));
            if (value.Text is { } body)
            {
                if (text is not null) oldTexts.Remove(text);
                NoteRows.SetText(db, text ?? NewText(db, record, RecordIds.ForText(record.Id, roundId, value.ElementId), roundId, value.ElementId), body);
                continue;
            }
            if (row is null)
            {
                row = new CompletionValue { Id = RecordIds.ForValue(record.Id, roundId, value.ElementId), CompletionId = record.Id, CompletionRoundId = roundId, ElementId = value.ElementId };
                db.CompletionValues.Add(row);
            }
            old.Remove(row);
            (row.ValueDecimal, row.ValueSeconds) = (value.Number, value.Seconds);
            (row.StartedAtMs, row.EndedAtMs) = (value.StartedAt?.ToUnixTimeMilliseconds(), value.EndedAt?.ToUnixTimeMilliseconds());
            row.PausedSeconds = value.StartedAt is null ? null : value.PausedSeconds;
        }
    }

    private static bool Fits(ElementKind kind, RecordingValue value) => kind switch
    {
        ElementKind.Time => value is { Number: null, Seconds: >= 0, Text: null },
        ElementKind.Quantity or ElementKind.Rating => value is { Number: not null, Seconds: null, Text: null, StartedAt: null, EndedAt: null },
        ElementKind.Text => value is { Number: null, Seconds: null, Text: not null, StartedAt: null, EndedAt: null },
        _ => false,
    };

    private static bool IsLike(CompletionValue row, RecordingValue value) =>
        (row.ValueDecimal is null, row.ValueSeconds is null) == (value.Number is null, value.Seconds is null);
}
