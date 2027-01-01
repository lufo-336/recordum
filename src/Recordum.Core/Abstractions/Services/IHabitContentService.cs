using Recordum.Core.Content;
using Recordum.Core.Models;

namespace Recordum.Core.Abstractions.Services;

/// <summary>Chi usa un elemento: se è nessuno, toglierlo lo cancella davvero.</summary>
public sealed record ElementUsage(int Values, bool HasGoal, int ChartLines);

/// <summary>Di che cosa è fatta un'abitudine, letto e scritto. Ogni scrittura rispetta <see cref="ContentRules"/>.</summary>
public interface IHabitContentService
{
    /// <summary>Quello che c'è oggi: gli elementi tolti non ci sono. Vuoto anche per un'abitudine che non esiste.</summary>
    ValueTask<HabitContent> GetAsync(Guid habitNodeId, CancellationToken ct = default);

    ValueTask<IReadOnlyDictionary<Guid, HabitContent>> GetManyAsync(IReadOnlyCollection<Guid> habitNodeIds, CancellationToken ct = default);

    ValueTask<Guid> AddElementAsync(Guid habitNodeId, ElementSpec element, CancellationToken ct = default);

    ValueTask UpdateElementAsync(Guid id, Action<Element> mutate, CancellationToken ct = default);

    /// <summary>Lo toglie dalla pagina. I valori registrati restano, l'obiettivo che lo conta si chiude, le linee dei grafici restano.</summary>
    ValueTask RemoveElementAsync(Guid id, CancellationToken ct = default);

    ValueTask<ElementUsage> GetUsageAsync(Guid id, CancellationToken ct = default);

    /// <summary>L'ordine nuovo. Un id che non è dell'abitudine si ignora; chi manca resta in coda, nell'ordine che aveva.</summary>
    ValueTask ReorderAsync(Guid habitNodeId, IReadOnlyList<Guid> ids, CancellationToken ct = default);
}
