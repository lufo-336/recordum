namespace Recordum.Core.Recordings;

/// <summary>Una volta che l'hai fatto: quando, e che cosa hai segnato. Può non avere nessun valore.</summary>
/// <param name="Label">Come si chiama questa volta, se l'utente le ha dato un nome: «Notte», «Pisolino», «Riscaldamento».</param>
/// <param name="Values">Gli elementi sciolti.</param>
/// <param name="Rounds">I giri dei blocchi, nell'ordine in cui si sono fatti.</param>
public sealed record Recording(
    Guid HabitId, DateTimeOffset At, bool IsRetroactive, string? Label, IReadOnlyList<RecordingValue> Values, IReadOnlyList<RecordingRound> Rounds)
{
    /// <summary>Quello che si è annotato su questa volta. Il testo di un elemento è un valore.</summary>
    public string? Note { get; init; }
}

/// <summary>Una ripetizione di un blocco. Conta anche senza valori.</summary>
/// <param name="Id">Null per un giro nuovo; correggendo, quello che aveva.</param>
public sealed record RecordingRound(Guid? Id, Guid BlockId, IReadOnlyList<RecordingValue> Values);

/// <summary>Un elemento segnato: un numero per quantità e voti, i secondi per un tempo, il testo per un testo.</summary>
/// <param name="StartedAt">Solo per un tempo cronometrato, come <paramref name="EndedAt"/> e <paramref name="PausedSeconds"/>.</param>
public sealed record RecordingValue(
    Guid ElementId, decimal? Number = null, int? Seconds = null, DateTimeOffset? StartedAt = null, DateTimeOffset? EndedAt = null, int PausedSeconds = 0)
{
    public string? Text { get; init; }
}

/// <summary>Una registrazione com'è nel database.</summary>
public sealed record SavedRecording(Guid Id, Recording What);
