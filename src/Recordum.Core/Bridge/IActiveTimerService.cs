using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Recordings;

namespace Recordum.Core.Bridge;

public interface IActiveTimerService
{
    ValueTask<ActiveTimer> StartAsync(Guid habitNodeId, TimerMode mode, CancellationToken ct = default);
    ValueTask PauseAsync(Guid habitNodeId, CancellationToken ct = default);
    ValueTask ResumeAsync(Guid habitNodeId, CancellationToken ct = default);
    ValueTask<Completion> StopAsync(Guid habitNodeId, CancellationToken ct = default);

    /// <summary>Come <see cref="StopAsync"/>, e restituisce anche il timer di prima e la durata: servono ad
    /// "Annulla" per togliere la sessione e rimettere il timer (onda 5).</summary>
    ValueTask<TimerStopResult> StopWithSnapshotAsync(Guid habitNodeId, CancellationToken ct = default);

    /// <summary>Rimette un timer fermato com'era (inizio, pause, intervalli già fatti). Lancia
    /// <c>TimerAlreadyActiveException</c> se nel frattempo ne è partito un altro per la stessa abitudine.</summary>
    ValueTask RestoreAsync(RunningTimer was, CancellationToken ct = default);

    /// <summary>Stops and removes the timer WITHOUT recording a Completion; returns the elapsed
    /// seconds (net of pauses). Used by the per-cell stopwatch that pours the time into a duration field.</summary>
    ValueTask<int> StopWithoutRecordingAsync(Guid habitNodeId, CancellationToken ct = default);
    ValueTask NextSegmentAsync(Guid habitNodeId, CancellationToken ct = default);
    ValueTask<ActiveTimer?> GetActiveAsync(Guid habitNodeId, CancellationToken ct = default);
    ValueTask<IReadOnlyList<ActiveTimer>> ListActiveAsync(CancellationToken ct = default);
}
