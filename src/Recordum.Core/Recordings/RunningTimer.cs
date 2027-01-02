namespace Recordum.Core.Recordings;

/// <summary>Un tempo già preso e non ancora registrato: quello di un elemento in un giro.</summary>
/// <param name="Element">Null se l'abitudine non ha un tempo suo.</param>
public sealed record TakenTime(Guid? Element, int Round, int Seconds, long StartedAtMs, long EndedAtMs)
{
    /// <summary>Fra l'inizio e la fine, quanto non si è misurato.</summary>
    public int PausedSeconds => Math.Max(0, (int)((EndedAtMs - StartedAtMs) / 1000) - Seconds);

    /// <summary>Lo stesso elemento misurato due volte nello stesso giro ha un tempo solo.</summary>
    public TakenTime And(TakenTime other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return this with { Seconds = Seconds + other.Seconds, StartedAtMs = Math.Min(StartedAtMs, other.StartedAtMs), EndedAtMs = Math.Max(EndedAtMs, other.EndedAtMs) };
    }
}

/// <summary>Il cronometro di un'abitudine: che cosa misura adesso, e i tempi presi prima nella stessa sessione.</summary>
/// <param name="ElementId">Null se l'abitudine non ha un tempo suo: il posto si trova registrando.</param>
/// <param name="StartedAtMs">Da quando misura questo elemento.</param>
/// <param name="PausedMs">Le pause già finite, da allora.</param>
public sealed record RunningTimer(Guid HabitId, Guid? ElementId, int Round, long StartedAtMs, long? PausedAtMs, long PausedMs, IReadOnlyList<TakenTime> Taken)
{
    /// <summary>L'inizio della sessione.</summary>
    public long SinceMs => Taken.Count == 0 ? StartedAtMs : Taken.Min(t => t.StartedAtMs);

    /// <summary>Dall'inizio della sessione, quanto non si è misurato: chi fa <c>adesso − SinceMs − IdleMs</c> ha il totale.</summary>
    public long IdleMs => StartedAtMs - SinceMs - Taken.Sum(t => t.Seconds * 1000L) + PausedMs;

    /// <summary>Quanto si è misurato in tutta la sessione.</summary>
    public long TotalMs(long nowMs) => Math.Max(0, (PausedAtMs ?? nowMs) - SinceMs - IdleMs);

    /// <summary>I tempi della sessione se si fermasse adesso. Quello appena iniziato, di zero secondi, conta solo se è il solo.</summary>
    public IReadOnlyList<TakenTime> TimesAt(long nowMs)
    {
        var end = PausedAtMs ?? nowMs;
        var seconds = (int)(Math.Max(0, end - StartedAtMs - PausedMs) / 1000);
        return seconds == 0 && Taken.Count > 0 ? Taken : [.. Taken, new TakenTime(ElementId, Round, seconds, StartedAtMs, end)];
    }

    /// <summary>Il tempo di adesso si mette da parte e se ne misura un altro. I decimi che avanzano passano a quello nuovo: la somma resta il totale.</summary>
    public RunningTimer SwitchTo(Guid elementId, int round, long nowMs)
    {
        var end = PausedAtMs ?? nowMs;
        var measured = Math.Max(0, end - StartedAtMs - PausedMs);
        var cut = end - (measured % 1000);
        var taken = measured < 1000 ? Taken : [.. Taken, new TakenTime(ElementId, Round, (int)(measured / 1000), StartedAtMs, cut)];
        return new RunningTimer(HabitId, elementId, round, cut, PausedAtMs, 0, taken);
    }
}

/// <summary>Un cronometro fermato: che cosa si è registrato, com'era prima (per «Annulla») e quanto segnava.</summary>
public sealed record StoppedTimer(Guid RecordId, RunningTimer Was, int Seconds);
