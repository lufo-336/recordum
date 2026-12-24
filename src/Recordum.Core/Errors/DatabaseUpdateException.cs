namespace Recordum.Core.Errors;

/// <summary>Il database non si è potuto portare allo schema di questa versione. È rimasto com'era.</summary>
/// <param name="message">Per il log, non per l'utente.</param>
/// <param name="noSpace">È mancato lo spazio.</param>
/// <param name="bytesNeeded">Quanto ne serve libero. Null se è finito a metà: quello controllato prima di cominciare c'era, e non è bastato.</param>
/// <param name="inner">La causa, se è arrivata lavorando.</param>
/// <param name="isNewer">I dati sono di una versione più recente di questa: è l'app che va aggiornata.</param>
public sealed class DatabaseUpdateException(
    string message, bool noSpace = false, long? bytesNeeded = null, Exception? inner = null, bool isNewer = false)
    : Exception(message, inner)
{
    public bool IsNewer { get; } = isNewer;
    public bool NoSpace { get; } = noSpace;
    public long? BytesNeeded { get; } = bytesNeeded;
}
