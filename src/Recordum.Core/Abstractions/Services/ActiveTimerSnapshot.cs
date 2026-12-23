using Recordum.Core.Enums;
using Recordum.Core.Models;

namespace Recordum.Core.Abstractions.Services;

/// <summary>I dati per rimettere <c>active_timer</c> com'era prima di uno stop ("Annulla" dopo ■, onda 5).</summary>
public sealed record ActiveTimerSnapshot(
    Guid HabitNodeId,
    TimerMode TimerMode,
    long StartedAtMs,
    int? SegmentIndex,
    long? PausedAtMs,
    long AccumulatedPausedMs);

/// <summary>Esito di <see cref="IActiveTimerService.StopWithSnapshotAsync"/>: la sessione registrata, il timer di prima
/// e la durata attiva (al netto delle pause).</summary>
public sealed record TimerStopResult(Completion Completion, ActiveTimerSnapshot PreviousTimer, int DurationSeconds);
