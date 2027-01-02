namespace Recordum.Core.Recordings;

/// <summary>Le registrazioni, coi loro valori e i loro giri. Chi le scrive passa di qui: un valore sta in un posto solo.</summary>
public interface IRecordingService
{
    /// <exception cref="ArgumentException">Un elemento non è di questa abitudine, o il valore non è della sua specie.</exception>
    ValueTask<Guid> RecordAsync(Recording recording, CancellationToken ct = default);

    /// <summary>La registrazione diventa questa: quello che non c'è più si toglie, quello che c'era già resta la stessa riga.</summary>
    ValueTask CorrectAsync(Guid id, Recording recording, CancellationToken ct = default);

    ValueTask DeleteAsync(Guid id, CancellationToken ct = default);

    ValueTask<SavedRecording?> GetAsync(Guid id, CancellationToken ct = default);

    /// <summary>Dalla più vecchia. I giorni sono quelli dell'abitudine, col suo cambio di giorno.</summary>
    ValueTask<IReadOnlyList<SavedRecording>> ListAsync(Guid habitId, DateOnly first, DateOnly last, CancellationToken ct = default);
}
