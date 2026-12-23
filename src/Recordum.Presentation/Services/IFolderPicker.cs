namespace Recordum.Presentation.Services;

/// <summary>Il selettore di una cartella. Torna il percorso scelto, <c>null</c> se l'utente annulla.</summary>
public interface IFolderPicker
{
    /// <summary>Sul telefono la cartella si sceglie solo dall'onda 5: dove manca, chi la chiede si nasconde.</summary>
    bool IsAvailable { get; }

    Task<string?> PickFolderAsync(string? initialFolder);
}
