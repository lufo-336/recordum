using Recordum.Core.Services;

namespace Recordum.Core.Abstractions.Services;

/// <summary>Che cosa di un'abitudine si mette in fila, giorno per giorno.</summary>
public enum SeriesWhat
{
    /// <summary>I giorni fatti; di un'astinenza, i giorni liberi.</summary>
    Days,
    /// <summary>Quante volte: una registrazione con tre serie vale tre.</summary>
    Times,
    /// <summary>La durata delle sessioni, in secondi.</summary>
    Duration,
    /// <summary>Un campo; il tempo in secondi.</summary>
    Measure,
}

/// <summary>I valori di un'abitudine per giorno: l'unica fonte dei grafici, nel Dettaglio e nelle Statistiche.</summary>
public interface IHabitSeriesQueryService
{
    /// <summary>I giorni con dati fra <paramref name="first"/> e <paramref name="last"/> compresi, in ordine. Il giorno è quello
    /// dell'abitudine (la sua ora di inizio della giornata).</summary>
    /// <param name="measureId">Il campo, quando <paramref name="what"/> è <see cref="SeriesWhat.Measure"/>.</param>
    ValueTask<IReadOnlyList<SeriesDay>> GetAsync(
        Guid habitNodeId, SeriesWhat what, Guid? measureId, DateOnly first, DateOnly last, CancellationToken ct = default);
}
