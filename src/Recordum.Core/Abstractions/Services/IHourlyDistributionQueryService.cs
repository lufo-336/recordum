namespace Recordum.Core.Abstractions.Services;

/// <summary>A che ora si registra, sull'orologio di casa. Non contano le registrazioni aggiunte dopo (la loro ora è un
/// segnaposto), a meno che si sia scritto quando sono cominciate; una sessione conta all'ora in cui comincia.</summary>
public interface IHourlyDistributionQueryService
{
    /// <summary>Quante registrazioni in ciascuna delle 24 ore.</summary>
    ValueTask<IReadOnlyList<int>> GetHourlyAsync(
        Guid habitNodeId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);

    /// <summary>Il minuto della giornata (0–1439) di ogni registrazione, in ordine qualsiasi.</summary>
    ValueTask<IReadOnlyList<int>> GetMinutesOfDayAsync(
        Guid habitNodeId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);
}
