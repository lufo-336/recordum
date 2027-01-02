using Microsoft.EntityFrameworkCore;
using Recordum.Core.Content;
using Recordum.Core.Models;
using Recordum.Core.Recordings;

namespace Recordum.Data.Services;

/// <summary>Come una registrazione diventa righe, in un posto solo. Chi chiama salva.</summary>
internal static class RecordingRows
{
    /// <param name="content">Di che cosa è fatta l'abitudine, comprese le cose tolte: le registrazioni vecchie ne hanno i valori.</param>
    /// <param name="record">Già nel contesto: nuova, o caricata coi suoi valori e i suoi giri. Quello che c'era e non c'è più si toglie.</param>
    public static void Put(
        RecordumDbContext db, ContentRows content, Completion record, IReadOnlyList<RecordingValue> values, IReadOnlyList<RecordingRound> rounds)
    {
        // Un'abitudine fatta di un blocco solo, segnata a vuoto, è una volta di quel blocco (spec §12.1).
        if (values.Count + rounds.Count == 0 && content.Now(record.HabitNodeId) is { Loose.Count: 0, Blocks: [{ } only] })
            rounds = [new RecordingRound(record.Rounds.Find(r => r.BlockId == only.Id)?.Id, only.Id, [])];

        var oldValues = record.Values.OrderBy(v => v.Id).ToList();
        var oldRounds = record.Rounds.ToList();
        PutValues(db, record, oldValues, null, values, content.Loose(record.HabitNodeId));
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
            PutValues(db, record, oldValues, row.Id, round.Values, link.Block.Elements);
        }

        db.CompletionValues.RemoveRange(oldValues);
        db.CompletionRounds.RemoveRange(oldRounds);
    }

    /// <summary>Una registrazione è una cosa sola: se è cambiato un suo valore o un suo giro è cambiata anche lei, o un altro dispositivo che l'ha cancellata prima
    /// si porterebbe via la correzione. Da chiamare prima di salvare.</summary>
    public static void Touch(RecordumDbContext db, Completion record)
    {
        var changed = db.ChangeTracker.Entries<CompletionValue>().Any(e => e.State != EntityState.Unchanged && e.Entity.CompletionId == record.Id)
            || db.ChangeTracker.Entries<CompletionRound>().Any(e => e.State != EntityState.Unchanged && e.Entity.CompletionId == record.Id);
        if (changed && db.Entry(record) is { State: EntityState.Unchanged } entry) entry.Property(c => c.UpdatedAtMs).IsModified = true;
    }

    /// <param name="record">Coi suoi valori e i suoi giri. I valori restano nell'ordine in cui sono.</param>
    public static (List<RecordingValue> Loose, List<RecordingRound> Rounds) Read(Completion record)
    {
        var values = record.Values.ToLookup(v => v.CompletionRoundId, v => new RecordingValue(
            v.ElementId, v.ValueDecimal, v.ValueSeconds, Instant(v.StartedAtMs), Instant(v.EndedAtMs), v.PausedSeconds ?? 0) { Text = v.ValueText });
        return ([.. values[null]], [.. record.Rounds.OrderBy(r => r.RoundIndex).ThenBy(r => r.Id).Select(r => new RecordingRound(r.Id, r.BlockId, [.. values[r.Id]]))]);
    }

    private static DateTimeOffset? Instant(long? ms) => ms is { } at ? DateTimeOffset.FromUnixTimeMilliseconds(at) : null;

    private static void PutValues(
        RecordumDbContext db, Completion record, List<CompletionValue> old, Guid? roundId, IReadOnlyList<RecordingValue> values, IEnumerable<Element> elements)
    {
        var kinds = elements.ToDictionary(e => e.Id, e => e.Kind);
        if (values.DistinctBy(v => v.ElementId).Count() != values.Count) throw new ArgumentException("Lo stesso elemento è segnato due volte nello stesso posto.", nameof(values));
        foreach (var value in values)
        {
            if (!kinds.TryGetValue(value.ElementId, out var kind)) throw new ArgumentException($"L'elemento {value.ElementId} non sta qui.", nameof(values));
            var row = old.Find(v => v.CompletionRoundId == roundId && v.ElementId == value.ElementId);
            // Un elemento può aver cambiato specie dopo: i valori di prima restano com'erano.
            if (!Fits(kind, value) && !(row is not null && IsLike(row, value))) throw new ArgumentException($"Il valore di {value.ElementId} non è della sua specie ({kind}).", nameof(values));
            if (row is null)
            {
                row = new CompletionValue { Id = RecordIds.ForValue(record.Id, roundId, value.ElementId), CompletionId = record.Id, CompletionRoundId = roundId, ElementId = value.ElementId };
                db.CompletionValues.Add(row);
            }
            old.Remove(row);
            (row.ValueDecimal, row.ValueSeconds, row.ValueText) = (value.Number, value.Seconds, value.Text);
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
        (row.ValueDecimal is null, row.ValueSeconds is null, row.ValueText is null) == (value.Number is null, value.Seconds is null, value.Text is null);
}
