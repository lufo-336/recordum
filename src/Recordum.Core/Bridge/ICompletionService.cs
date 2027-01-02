using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Models;

namespace Recordum.Core.Bridge;

public interface ICompletionService
{
    /// <param name="values">Di una serie sola: per più serie c'è <see cref="RecordSetsAsync"/>.</param>
    /// <param name="interval">In una sessione a intervalli, quello su cui va la durata.</param>
    ValueTask<Guid> RecordAsync(
        Completion draft,
        IReadOnlyList<CompletionValue>? values = null,
        int interval = 0,
        CancellationToken ct = default);

    /// <summary>Più serie scritte insieme, tutte o nessuna: una registrazione per serie, nell'ordine e nello stesso giorno. La nota va sulla prima. Le serie
    /// di un blocco restano una registrazione, con un giro per serie.</summary>
    /// <returns>Gli id, nell'ordine delle serie.</returns>
    ValueTask<IReadOnlyList<Guid>> RecordSetsAsync(Completion draft, IReadOnlyList<CompletionSet> sets, CancellationToken ct = default);

    /// <summary>Cambia nota, nome e momento. La durata si corregge con <see cref="CorrectSessionAsync"/>.</summary>
    ValueTask UpdateAsync(Guid id, Action<Completion> mutate, CancellationToken ct = default);

    /// <summary>Corregge una sessione (TEL5-1): <paramref name="durationSeconds"/> è la durata netta (null = invariata);
    /// <paramref name="newTime"/> è l'ora locale dentro il giorno della registrazione secondo il reset dell'abitudine
    /// (null = invariata). Per una sessione cronometrata l'ora è l'inizio e l'intervallo si trasla intero; cambiare la
    /// durata sposta la fine. Per una sessione a mano l'ora è quella della registrazione.</summary>
    ValueTask CorrectSessionAsync(Guid completionId, int? durationSeconds, TimeOnly? newTime, CancellationToken ct = default);

    ValueTask DeleteAsync(Guid id, CancellationToken ct = default);

    ValueTask<Completion?> GetAsync(Guid id, CancellationToken ct = default);

    ValueTask<IReadOnlyList<Completion>> ListByHabitAsync(
        Guid habitNodeId,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null,
        int? take = null,
        CancellationToken ct = default);

    ValueTask<IReadOnlyList<HeatmapCell>> GetHeatmapAsync(
        Guid habitNodeId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);

    ValueTask<IReadOnlyList<DailyValue>> GetDailySumAsync(
        Guid habitNodeId,
        Guid metricDefinitionId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);

    ValueTask<IReadOnlyList<DailyMagnitude>> GetDailyMagnitudeAsync(
        Guid habitNodeId, int year, int month, CancellationToken ct = default);
}
