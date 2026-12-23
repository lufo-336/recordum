namespace Recordum.Presentation.Services;

/// <summary>Apre una cartella nel file manager del sistema.</summary>
public interface IFolderOpener
{
    /// <summary>Sul telefono non c'e' un file manager da aprire: il pulsante sparisce (la riga dello storico dice dove sta il file).</summary>
    bool IsAvailable { get; }

    Task OpenAsync(string folder);
}
