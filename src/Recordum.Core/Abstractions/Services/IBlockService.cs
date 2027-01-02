using Recordum.Core.Content;

namespace Recordum.Core.Abstractions.Services;

/// <summary>Un blocco di «I miei blocchi».</summary>
/// <param name="Habits">In quante abitudini è adesso; quelle nel cestino non contano.</param>
/// <param name="HasRecords">Se ci si è mai registrato qualcosa, in qualunque abitudine.</param>
public sealed record LibraryBlock(BlockSpec Block, int Habits, bool HasRecords);

/// <summary>I blocchi fra le abitudini (spec §4.2). Un blocco è uno solo per tutte quelle che lo usano: cambiarlo in una lo cambia in tutte.</summary>
public interface IBlockService
{
    /// <summary>In fondo alla pagina. Se c'era già stato torna quello, coi suoi giri.</summary>
    /// <exception cref="InvalidOperationException"><c>block-missing</c>: non c'è, o è stato tolto da «I miei blocchi».</exception>
    ValueTask AddToHabitAsync(Guid habitNodeId, Guid blockId, CancellationToken ct = default);

    /// <summary>Questa abitudine prende una copia sua, che si cambia senza toccare le altre. Qui la storia resta una sola: obiettivi, linee dei grafici e
    /// cronometro passano alla copia, e la copia si legge insieme a ciò che si era registrato prima. Nei totali del blocco di prima resta quello che c'era.</summary>
    /// <returns>Il blocco nuovo.</returns>
    /// <exception cref="InvalidOperationException"><c>block-missing</c>: in questa abitudine non c'è.</exception>
    ValueTask<Guid> DetachAsync(Guid habitNodeId, Guid blockId, CancellationToken ct = default);

    /// <summary>Esce dalla pagina. I giri registrati restano, gli obiettivi che qui lo contavano si chiudono, e lui resta fra «I miei blocchi».</summary>
    ValueTask RemoveFromHabitAsync(Guid habitNodeId, Guid blockId, CancellationToken ct = default);

    /// <summary>Per nome.</summary>
    ValueTask<IReadOnlyList<LibraryBlock>> ListLibraryAsync(CancellationToken ct = default);

    /// <summary>Mai usato, si cancella; se no non si può più aggiungere, ma resta nei totali.</summary>
    /// <exception cref="InvalidOperationException"><c>block-in-use</c>: un'abitudine ce l'ha ancora.</exception>
    ValueTask RemoveFromLibraryAsync(Guid blockId, CancellationToken ct = default);
}
