using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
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
        => Add(db, habitId, at, options, [values]);

    /// <summary>Una registrazione con più serie degli stessi campi.</summary>
    public static Guid AddSets(this RecordumDbContext db, Guid habitId, DateTimeOffset at, params (Guid Field, decimal Value)[][] sets)
        => Add(db, habitId, at, new RecordOptions(), sets);

    /// <summary>Una sessione cronometrata, dall'inizio alla fine.</summary>
    public static Guid AddSession(this RecordumDbContext db, Guid habitId, DateTimeOffset start, DateTimeOffset end, RecordOptions? options = null)
    {
        var record = Record(habitId, end, options ?? new RecordOptions());
        (record.StartedAt, record.StartedAtMs) = (start.UtcDateTime, start.ToUnixTimeMilliseconds());
        (record.EndedAt, record.EndedAtMs) = (end.UtcDateTime, end.ToUnixTimeMilliseconds());
        record.DurationSeconds = (int)(end - start).TotalSeconds;
        db.Completions.Add(record);
        return record.Id;
    }

    /// <summary>Una sessione scritta a mano: si sa quanto è durata, non quando è cominciata.</summary>
    public static Guid AddDuration(this RecordumDbContext db, Guid habitId, DateTimeOffset at, int seconds, RecordOptions? options = null)
    {
        var record = Record(habitId, at, options ?? new RecordOptions());
        record.DurationSeconds = seconds;
        db.Completions.Add(record);
        return record.Id;
    }

    /// <summary>Una pagina di diario, nel giorno dato.</summary>
    public static SeededEntry AddEntry(this RecordumDbContext db, Guid habitId, DateTimeOffset at, DateOnly day, string text)
    {
        var record = Record(habitId, at, new RecordOptions());
        var note = new Note
        {
            Id = Guid.NewGuid(), HabitNodeId = habitId, Category = NoteCategory.Diario, CompletionId = record.Id, BodyMd = text, TargetDate = day, CreatedAt = at.UtcDateTime,
        };
        db.Completions.Add(record);
        db.Notes.Add(note);
        return new SeededEntry(note.Id, record.Id);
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
            Id = Guid.NewGuid(), HabitNodeId = habitId, TimerMode = TimerMode.Stopwatch, StartedAtMs = startedAt.ToUnixTimeMilliseconds(),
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

    /// <summary>Una linea di un grafico; senza campo conta le volte.</summary>
    public static Guid AddChartLine(this RecordumDbContext db, Guid chartId, Guid habitId, Guid? fieldId = null)
    {
        var line = new ChartSeries { Id = Guid.NewGuid(), ChartId = chartId, HabitNodeId = habitId, ElementId = fieldId };
        db.ChartSeries.Add(line);
        return line.Id;
    }

    private static Completion Record(Guid habitId, DateTimeOffset at, RecordOptions options) => new()
    {
        Id = options.Id ?? Guid.NewGuid(), HabitNodeId = habitId, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds(),
        Notes = options.Note, IsRetroactive = options.Retroactive,
    };

    private static Guid Add(RecordumDbContext db, Guid habitId, DateTimeOffset at, RecordOptions options, (Guid Field, decimal Value)[][] sets)
    {
        var record = Record(habitId, at, options);
        db.Completions.Add(record);
        for (var i = 0; i < sets.Length; i++)
            db.CompletionValues.AddRange(sets[i].Select(v => Value(db, record.Id, i, v.Field, v.Value)));
        return record.Id;
    }

    /// <summary>Ogni valore nella colonna che il suo campo vuole, come fanno i moduli dell'app.</summary>
    private static CompletionValue Value(RecordumDbContext db, Guid recordId, int set, Guid fieldId, decimal value)
    {
        var field = db.Elements.Find(fieldId) ?? throw new InvalidOperationException($"Il campo {fieldId} non c'è: prima si aggiunge l'abitudine.");
        var row = new CompletionValue { Id = Guid.NewGuid(), CompletionId = recordId, ElementId = fieldId, SeriesIndex = set };
        if (field.Kind == ElementKind.Time) row.ValueSeconds = (int)value;
        else if (field is { Kind: ElementKind.Quantity, HasDecimals: false }) row.ValueInteger = (long)value;
        else row.ValueDecimal = value;
        return row;
    }
}
