using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Data;

namespace Recordum.TestKit;

/// <summary>Le cose rare di una registrazione di prova.</summary>
public sealed record RecordOptions(Guid? Id = null, string? Note = null, bool Retroactive = false);

/// <summary>Una pagina di diario di prova: la nota e la registrazione a cui appartiene.</summary>
public readonly record struct SeededEntry(Guid NoteId, Guid RecordId);

/// <summary>Registrazioni, note, periodi, cronometri e obiettivi di prova. Aggiungono al contesto e non salvano.</summary>
public static class RecordSeed
{
    /// <summary>Un campo in più per un'abitudine che c'è già.</summary>
    public static Guid AddField(this RecordumDbContext db, Guid habitId, Field field, int order = 0)
    {
        // «+1» e i campi non stanno insieme: il primo campo prende il suo posto.
        db.Elements.RemoveRange([.. db.Elements.Where(e => e.HabitNodeId == habitId && e.IsCounted && e.Name == null), .. db.Elements.Local.Where(e => e.HabitNodeId == habitId && e.IsCounted && e.Name == null)]);
        db.Elements.Add(field.ToElement(order, habitId));
        return field.Id;
    }

    /// <summary>Un blocco di un'altra abitudine, usato anche da questa: lo stesso, non una copia.</summary>
    public static Guid UseBlock(this RecordumDbContext db, Guid habitId, Guid blockId, int order = 0)
    {
        db.HabitBlocks.Add(new HabitBlock { HabitNodeId = habitId, BlockId = blockId, SortOrder = order });
        return blockId;
    }

    /// <summary>Una registrazione coi suoi valori; un tempo si scrive in secondi.</summary>
    public static Guid AddRecord(this RecordumDbContext db, Guid habitId, DateTimeOffset at, params (Guid Field, decimal Value)[] values)
        => AddRecord(db, habitId, at, new RecordOptions(), values);

    public static Guid AddRecord(this RecordumDbContext db, Guid habitId, DateTimeOffset at, RecordOptions options, params (Guid Field, decimal Value)[] values)
        => Add(db, habitId, at, options, values);

    /// <summary>Più serie scritte insieme: una registrazione per serie, a un millisecondo l'una dall'altra; se i campi sono di un blocco, una sola con un giro per
    /// serie.</summary>
    public static IReadOnlyList<Guid> AddSets(this RecordumDbContext db, Guid habitId, DateTimeOffset at, params (Guid Field, decimal Value)[][] sets)
    {
        ArgumentNullException.ThrowIfNull(sets);
        if (Field(db, sets[0][0].Field).BlockId is not { } block) return [.. sets.Select((set, i) => AddRecord(db, habitId, at.AddMilliseconds(i), set))];
        var record = Record(db, habitId, at, new RecordOptions());
        for (var i = 0; i < sets.Length; i++) AddRound(db, record.Id, block, i, sets[i]);
        return [record.Id];
    }

    /// <summary>Un giro di un blocco; senza valori conta lo stesso.</summary>
    public static Guid AddRound(this RecordumDbContext db, Guid recordId, Guid blockId, int index, params (Guid Field, decimal Value)[] values)
    {
        var round = new CompletionRound { Id = Guid.NewGuid(), CompletionId = recordId, BlockId = blockId, RoundIndex = index };
        db.CompletionRounds.Add(round);
        db.CompletionValues.AddRange(values.Select(v => Value(db, recordId, round.Id, v.Field, v.Value)));
        return round.Id;
    }

    /// <summary>Una sessione cronometrata, dall'inizio alla fine.</summary>
    public static Guid AddSession(this RecordumDbContext db, Guid habitId, DateTimeOffset start, DateTimeOffset end, RecordOptions? options = null)
    {
        var record = Record(db, habitId, end, options ?? new RecordOptions());
        var time = AddTime(db, habitId, record.Id, (int)(end - start).TotalSeconds);
        (time.StartedAtMs, time.EndedAtMs, time.PausedSeconds) = (start.ToUnixTimeMilliseconds(), end.ToUnixTimeMilliseconds(), 0);
        return record.Id;
    }

    /// <summary>Una sessione scritta a mano: si sa quanto è durata, non quando è cominciata.</summary>
    public static Guid AddDuration(this RecordumDbContext db, Guid habitId, DateTimeOffset at, int seconds, RecordOptions? options = null)
    {
        var record = Record(db, habitId, at, options ?? new RecordOptions());
        AddTime(db, habitId, record.Id, seconds);
        return record.Id;
    }

    /// <summary>Il tempo di una sessione, dove lo tiene l'abitudine: il suo elemento, il primo intervallo, o un elemento tolto se le sessioni non ci sono più.</summary>
    private static CompletionValue AddTime(RecordumDbContext db, Guid habitId, Guid recordId, int seconds)
    {
        var mine = Elements(db, e => e.HabitNodeId == habitId && e.Kind == ElementKind.Time && e.UnitOfMeasureId == null).FirstOrDefault();
        var blocks = db.HabitBlocks.Where(l => l.HabitNodeId == habitId).Select(l => l.BlockId).ToList().Union(db.HabitBlocks.Local.Where(l => l.HabitNodeId == habitId).Select(l => l.BlockId)).ToList();
        if (mine is null && blocks.Count > 0)
            mine = Elements(db, e => e.BlockId != null && blocks.Contains(e.BlockId.Value) && e.Kind == ElementKind.Time && e.UnitOfMeasureId == null).OrderBy(e => e.SortOrder).FirstOrDefault();
        if (mine is null) db.Elements.Add(mine = new Element { Id = Guid.NewGuid(), HabitNodeId = habitId, Kind = ElementKind.Time, RemovedAt = DateTime.UnixEpoch });

        CompletionRound? round = null;
        if (mine.BlockId is { } block) db.CompletionRounds.Add(round = new CompletionRound { Id = Guid.NewGuid(), CompletionId = recordId, BlockId = block });
        var row = new CompletionValue { Id = Guid.NewGuid(), CompletionId = recordId, CompletionRoundId = round?.Id, ElementId = mine.Id, ValueSeconds = seconds };
        db.CompletionValues.Add(row);
        return row;
    }

    /// <summary>Nel database e nel contesto: una prova spesso aggiunge tutto e salva alla fine.</summary>
    private static List<Element> Elements(RecordumDbContext db, System.Linq.Expressions.Expression<Func<Element, bool>> which) =>
        [.. db.Elements.Where(which).ToList().Union(db.Elements.Local.Where(which.Compile()))];

    /// <summary>Una pagina di diario, nel giorno dato.</summary>
    public static SeededEntry AddEntry(this RecordumDbContext db, Guid habitId, DateTimeOffset at, DateOnly day, string text)
    {
        var record = Record(db, habitId, at, new RecordOptions());
        // Dove la scrive l'app: nel testo senza nome, o in uno tolto se l'abitudine non è un diario.
        var place = Elements(db, e => e.HabitNodeId == habitId && e.Kind == ElementKind.Text && e.Name == null).FirstOrDefault();
        if (place is null) db.Elements.Add(place = new Element { Id = Guid.NewGuid(), HabitNodeId = habitId, Kind = ElementKind.Text, RemovedAt = DateTime.UnixEpoch });
        return new SeededEntry(AddText(db, record, place.Id, text, day), record.Id);
    }

    /// <summary>Il testo di un elemento; senza elemento, la nota della registrazione.</summary>
    private static Guid AddText(RecordumDbContext db, Completion record, Guid? elementId, string text, DateOnly? day = null)
    {
        var note = new Note
        {
            Id = elementId is { } element ? RecordIds.ForText(record.Id, null, element) : RecordIds.ForNote(record.Id), HabitNodeId = record.HabitNodeId, CompletionId = record.Id,
            ElementId = elementId, BodyMd = text, TargetDate = day, CreatedAt = record.CompletedAt,
        };
        db.Notes.Add(note);
        return note.Id;
    }

    /// <summary>Una nota libera.</summary>
    public static Guid AddNote(this RecordumDbContext db, Guid habitId, DateTimeOffset at, string text, DateOnly? day = null, Guid? id = null)
    {
        var note = new Note { Id = id ?? Guid.NewGuid(), HabitNodeId = habitId, BodyMd = text, TargetDate = day, CreatedAt = at.UtcDateTime };
        db.Notes.Add(note);
        return note.Id;
    }

    /// <summary>Un periodo di astinenza; senza fine è quello in corso.</summary>
    public static Guid AddPeriod(this RecordumDbContext db, Guid habitId, DateTimeOffset from, DateTimeOffset? to = null)
    {
        var period = new AbstinencePeriod { Id = Guid.NewGuid(), HabitNodeId = habitId, StartedAtMs = from.ToUnixTimeMilliseconds(), EndedAtMs = to?.ToUnixTimeMilliseconds() };
        db.AbstinencePeriods.Add(period);
        return period.Id;
    }

    /// <summary>Il cronometro acceso di un'abitudine.</summary>
    public static Guid AddRunningTimer(this RecordumDbContext db, Guid habitId, DateTimeOffset startedAt, DateTimeOffset? pausedAt = null, TimeSpan pausedBefore = default)
    {
        var timer = new ActiveTimer
        {
            Id = Guid.NewGuid(), HabitNodeId = habitId, StartedAtMs = startedAt.ToUnixTimeMilliseconds(),
            PausedAtMs = pausedAt?.ToUnixTimeMilliseconds(), AccumulatedPausedMs = (long)pausedBefore.TotalMilliseconds,
        };
        db.ActiveTimers.Add(timer);
        return timer.Id;
    }

    /// <summary>Un obiettivo aperto; senza campo conta le volte.</summary>
    public static Guid AddGoal(this RecordumDbContext db, Guid habitId, decimal target, Guid? fieldId = null, Action<Goal>? change = null)
    {
        var goal = new Goal { Id = Guid.NewGuid(), HabitNodeId = habitId, Name = "Obiettivo", TargetValue = target, ElementId = fieldId, PeriodType = GoalPeriodType.Open };
        change?.Invoke(goal);
        db.Goals.Add(goal);
        return goal.Id;
    }

    /// <summary>Una linea di un grafico; senza campo né blocco conta le volte, senza abitudine le somma tutte.</summary>
    public static Guid AddChartLine(this RecordumDbContext db, Guid chartId, Guid? habitId, Guid? fieldId = null, Guid? blockId = null)
    {
        var line = new ChartSeries { Id = Guid.NewGuid(), ChartId = chartId, HabitNodeId = habitId, ElementId = fieldId, BlockId = blockId };
        db.ChartSeries.Add(line);
        return line.Id;
    }

    private static Completion Record(RecordumDbContext db, Guid habitId, DateTimeOffset at, RecordOptions options)
    {
        var record = new Completion
        {
            Id = options.Id ?? Guid.NewGuid(), HabitNodeId = habitId, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds(), IsRetroactive = options.Retroactive,
        };
        db.Completions.Add(record);
        if (options.Note is { } note) AddText(db, record, null, note);
        return record;
    }

    private static Guid Add(RecordumDbContext db, Guid habitId, DateTimeOffset at, RecordOptions options, (Guid Field, decimal Value)[] values)
    {
        var record = Record(db, habitId, at, options);
        foreach (var place in values.GroupBy(v => Field(db, v.Field).BlockId))
        {
            if (place.Key is { } block) AddRound(db, record.Id, block, 0, [.. place]);
            else db.CompletionValues.AddRange(place.Select(v => Value(db, record.Id, null, v.Field, v.Value)));
        }
        // «+1» scrive il suo passo, come fa l'app.
        if (values.Length == 0 && Elements(db, e => e.HabitNodeId == habitId && e.RemovedAt == null) is [{ IsCounted: true } counted])
            db.CompletionValues.Add(Value(db, record.Id, null, counted.Id, counted.Step ?? 1));
        return record.Id;
    }

    private static Element Field(RecordumDbContext db, Guid fieldId) =>
        db.Elements.Find(fieldId) ?? throw new InvalidOperationException($"Il campo {fieldId} non c'è: prima si aggiunge l'abitudine.");

    /// <summary>Ogni valore nella colonna che il suo campo vuole, come fanno i moduli dell'app.</summary>
    private static CompletionValue Value(RecordumDbContext db, Guid recordId, Guid? roundId, Guid fieldId, decimal value)
    {
        var row = new CompletionValue { Id = Guid.NewGuid(), CompletionId = recordId, CompletionRoundId = roundId, ElementId = fieldId };
        if (Field(db, fieldId).Kind == ElementKind.Time) row.ValueSeconds = (int)value;
        else row.ValueDecimal = value;
        return row;
    }
}
