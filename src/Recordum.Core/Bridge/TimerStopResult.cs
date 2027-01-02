using Recordum.Core.Models;
using Recordum.Core.Recordings;

namespace Recordum.Core.Bridge;

/// <summary>Esito di <see cref="IActiveTimerService.StopWithSnapshotAsync"/>: la sessione registrata, il timer di prima
/// ("Annulla" dopo ■, onda 5) e la durata attiva (al netto delle pause).</summary>
public sealed record TimerStopResult(Completion Completion, RunningTimer PreviousTimer, int DurationSeconds);
