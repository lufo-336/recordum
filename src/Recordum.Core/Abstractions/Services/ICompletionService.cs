using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Models;

namespace Recordum.Core.Abstractions.Services;

public interface ICompletionService
{
    ValueTask<Guid> RecordAsync(
        Completion draft,
        IReadOnlyList<CompletionValue>? values = null,
        IReadOnlyList<CompletionSegment>? segments = null,
        CancellationToken ct = default);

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
