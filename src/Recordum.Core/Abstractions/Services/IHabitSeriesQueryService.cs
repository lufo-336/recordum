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
    /// <summary>Un elemento; il tempo in secondi.</summary>
    Measure,
    /// <summary>I giri di un blocco.</summary>
    Rounds,
}

/// <summary>I valori di un'abitudine per giorno: l'unica fonte dei grafici, nel Dettaglio e nelle Statistiche, e degli obiettivi.</summary>
public interface IHabitSeriesQueryService
{
    /// <summary>I giorni con dati fra <paramref name="first"/> e <paramref name="last"/> compresi, in ordine. Il giorno è quello
    /// dell'abitudine (la sua ora di inizio della giornata).</summary>
    /// <param name="habitNodeId">Null = tutte le abitudini in cui quell'elemento o quel blocco si è registrato, sommate; quelle nel cestino no. Solo per
    /// <see cref="SeriesWhat.Measure"/> e <see cref="SeriesWhat.Rounds"/>.</param>
    /// <param name="measureId">L'elemento per <see cref="SeriesWhat.Measure"/>, il blocco per <see cref="SeriesWhat.Rounds"/>.</param>
    ValueTask<IReadOnlyList<SeriesDay>> GetAsync(
        Guid? habitNodeId, SeriesWhat what, Guid? measureId, DateOnly first, DateOnly last, CancellationToken ct = default);
}
