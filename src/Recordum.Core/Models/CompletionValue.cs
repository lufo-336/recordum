namespace Recordum.Core.Models;

/// <summary>Che cosa si è segnato di un elemento: un numero o un tempo. Un testo sta nelle note (<see cref="Note.ElementId"/>).</summary>
public sealed class CompletionValue
{
    /// <summary>Ricavato da dove sta il valore (<see cref="Recordings.RecordIds"/>).</summary>
    public Guid Id { get; set; }

    public Guid CompletionId { get; set; }
    public Guid ElementId { get; set; }

    /// <summary>Il giro in cui è stato segnato; null per un elemento sciolto.</summary>
    public Guid? CompletionRoundId { get; set; }

    /// <summary>Una quantità o un voto.</summary>
    public decimal? ValueDecimal { get; set; }

    /// <summary>Un tempo, senza le pause.</summary>
    public int? ValueSeconds { get; set; }

    /// <summary>Solo per un tempo cronometrato, come le due che seguono.</summary>
    public long? StartedAtMs { get; set; }

    public long? EndedAtMs { get; set; }
    public int? PausedSeconds { get; set; }
    public long UpdatedAtMs { get; set; }

    public Completion Completion { get; set; } = null!;
    public Element Element { get; set; } = null!;
    public CompletionRound? CompletionRound { get; set; }
}
