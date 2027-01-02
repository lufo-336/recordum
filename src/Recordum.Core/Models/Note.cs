namespace Recordum.Core.Models;

/// <summary>Un testo, con le sue foto, i suoi tag e le sue versioni. Di che cosa è lo dicono i legami: con la registrazione e l'elemento è <b>quello che si è
/// scritto</b> (la pagina di un diario, il testo di un campo); con la sola registrazione è la sua nota; senza, è una nota libera.</summary>
public sealed class Note
{
    public Guid Id { get; set; }
    public Guid HabitNodeId { get; set; }

    /// <summary>Si svuota da sé se la registrazione sparisce senza il testo (l'hanno cancellata altrove mentre qui lo si riscriveva): resta una nota libera.</summary>
    public Guid? CompletionId { get; set; }

    /// <summary>Il giro in cui è stato scritto; null per un elemento sciolto.</summary>
    public Guid? CompletionRoundId { get; set; }

    public Guid? ElementId { get; set; }

    public string BodyMd { get; set; } = string.Empty;
    public string? LastEditedDeviceName { get; set; }
    public bool IsSensitive { get; set; }
    /// <summary>Optional logical day this note belongs to (calendar "note of the day"). Null = free/un-anchored note.
    /// Per il testo di una registrazione è il giorno della registrazione.</summary>
    public DateOnly? TargetDate { get; set; }
    public DateTime CreatedAt { get; set; }
    public long UpdatedAtMs { get; set; }

    /// <summary>È il valore di un elemento, non una nota.</summary>
    public bool IsRecordedText => CompletionId is not null && ElementId is not null;

    public HabitNode HabitNode { get; set; } = null!;
    public Completion? Completion { get; set; }
    public CompletionRound? CompletionRound { get; set; }
    public Element? Element { get; set; }
    public List<NoteHistory> History { get; set; } = [];
}
