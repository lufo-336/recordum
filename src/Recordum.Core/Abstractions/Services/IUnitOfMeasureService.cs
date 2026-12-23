using Recordum.Core.Models;

namespace Recordum.Core.Abstractions.Services;

/// <summary>Le unità dell'utente («vasche»): si creano e si correggono, non si cancellano. Un campo che usa l'unità la tiene
/// (chiave esterna Restrict), e l'unione fra dispositivi porterebbe la cancellazione dove l'unità è appena stata scelta.</summary>
public interface IUnitOfMeasureService
{
    /// <summary>Un nome vuoto lancia <see cref="InvalidOperationException"/> («name»).</summary>
    ValueTask<UnitOfMeasure> CreateAsync(string name, string? symbol, CancellationToken ct = default);

    /// <summary>Nome e simbolo cambiano ovunque l'unità si legge; il codice no: è la chiave dei modelli salvati.
    /// Un'unità ufficiale lancia <see cref="InvalidOperationException"/> («official»).</summary>
    ValueTask UpdateAsync(Guid id, string name, string? symbol, CancellationToken ct = default);
}
