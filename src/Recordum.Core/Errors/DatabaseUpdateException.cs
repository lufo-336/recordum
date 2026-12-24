namespace Recordum.Core.Errors;

/// <summary>Il database non si è potuto portare allo schema di questa versione. È rimasto com'era.</summary>
/// <param name="message">Per il log, non per l'utente.</param>
/// <param name="bytesNeeded">Quanto spazio libero serve, se è mancato quello.</param>
/// <param name="inner">La causa, se non è lo spazio controllato prima di cominciare.</param>
public sealed class DatabaseUpdateException(string message, long? bytesNeeded = null, Exception? inner = null) : Exception(message, inner)
{
    public long? BytesNeeded { get; } = bytesNeeded;
}
