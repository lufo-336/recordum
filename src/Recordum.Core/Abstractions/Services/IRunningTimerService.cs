using Recordum.Core.Recordings;

namespace Recordum.Core.Abstractions.Services;

/// <summary>Il cronometro di un'abitudine: al più uno. Sa quale tempo misura, e tiene quelli già presi finché non si registra.</summary>
public interface IRunningTimerService
{
    ValueTask<RunningTimer?> GetAsync(Guid habitId, CancellationToken ct = default);

    ValueTask<IReadOnlyList<RunningTimer>> ListAsync(CancellationToken ct = default);

    /// <summary>Lancia <c>TimerAlreadyActiveException</c> se ce n'è già uno.</summary>
    /// <param name="elementId">Il Tempo da misurare. Null se l'abitudine non ne ha uno suo.</param>
    ValueTask<RunningTimer> StartAsync(Guid habitId, Guid? elementId, int round = 0, CancellationToken ct = default);

    ValueTask PauseAsync(Guid habitId, CancellationToken ct = default);

    ValueTask ResumeAsync(Guid habitId, CancellationToken ct = default);

    /// <summary>Da adesso misura un altro Tempo; quello di prima si tiene da parte. In pausa, resta in pausa.</summary>
    ValueTask SwitchToAsync(Guid habitId, Guid elementId, int round, CancellationToken ct = default);

    /// <summary>Registra tutti i tempi della sessione, uno per elemento e per giro, e toglie il cronometro: tutto o niente.</summary>
    /// <param name="beside">I valori sciolti che vanno nella stessa registrazione.</param>
    ValueTask<StoppedTimer> StopAndRecordAsync(Guid habitId, IReadOnlyList<RecordingValue>? beside = null, CancellationToken ct = default);

    /// <summary>Toglie il cronometro senza registrare niente.</summary>
    /// <returns>I secondi che segnava.</returns>
    ValueTask<int> DiscardAsync(Guid habitId, CancellationToken ct = default);

    /// <summary>Rimette un cronometro com'era prima di fermarlo. Lancia <c>TimerAlreadyActiveException</c> se intanto ne è partito un altro.</summary>
    ValueTask RestoreAsync(RunningTimer was, CancellationToken ct = default);
}
