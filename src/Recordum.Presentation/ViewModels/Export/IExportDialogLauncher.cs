namespace Recordum.Presentation.ViewModels.Export;

/// <summary>Apre la finestra «Esporta…». I ViewModel la chiedono da qui, senza nominare una vista.</summary>
public interface IExportDialogLauncher
{
    /// <summary>Sul telefono l'esportazione non c'è ancora: le sue porte spariscono.</summary>
    bool IsAvailable { get; }

    Task ShowForNodeAsync(Guid nodeId, string name, bool isGroup);

    Task ShowForLibraryAsync();
}
