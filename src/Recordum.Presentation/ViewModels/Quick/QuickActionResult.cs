using Recordum.Core.Abstractions.Services;
using Recordum.Core.Recordings;

namespace Recordum.Presentation.ViewModels.Quick;

/// <summary>Che cosa ha fatto il tocco sulla riga.</summary>
public enum QuickActionOutcomeKind
{
    /// <summary>Non da qui: serve il foglio (telefono) o la schermata (computer).</summary>
    OpenSheetOrScreen,
    Checked,
    Unchecked,
    /// <summary>L'azione era già fatta e l'utente ha rifiutato di togliere la spunta: niente cambia, niente si apre.</summary>
    Declined,
    CounterIncremented,
    SessionStarted,
    SessionStopped,
    AbstinenceStarted,
}

/// <summary>Ciò che il tocco ha creato, per "Annulla" (spec telefono §10.1): toglie esattamente quello.</summary>
public abstract record QuickActionUndoToken(Guid HabitNodeId);

/// <summary>Una registrazione appena creata (spunta, +1, sessione fermata). <paramref name="StoppedTimer"/> c'è solo dopo
/// ■: l'Annulla rimette il timer com'era.</summary>
public sealed record CompletionUndoToken(Guid HabitNodeId, Guid CompletionId, RunningTimer? StoppedTimer = null)
    : QuickActionUndoToken(HabitNodeId);

/// <summary>Un periodo di astinenza appena iniziato.</summary>
public sealed record AbstinenceStartUndoToken(Guid HabitNodeId, Guid PeriodId) : QuickActionUndoToken(HabitNodeId);

/// <summary>L'esito di un tocco sulla riga. <see cref="TodayCount"/> (+1) e <see cref="DurationSeconds"/> (■) danno
/// subito il testo del toast, senza aspettare il ricaricamento asincrono della Home.</summary>
public sealed record QuickActionResult(
    QuickActionOutcomeKind Kind,
    QuickActionUndoToken? Undo = null,
    int? TodayCount = null,
    int? DurationSeconds = null,
    bool IsRetroactive = false,
    DateOnly? Day = null)
{
    /// <summary>Vero se il tocco è bastato; falso se serve il foglio o la schermata.</summary>
    public bool Handled => Kind != QuickActionOutcomeKind.OpenSheetOrScreen;

    public static QuickActionResult OpenSheetOrScreen { get; } = new(QuickActionOutcomeKind.OpenSheetOrScreen);
}
