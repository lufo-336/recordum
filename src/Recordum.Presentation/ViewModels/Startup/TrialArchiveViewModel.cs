using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.Startup;

/// <summary>La domanda a chi apre l'app con i dati di una versione di prova: metterli da parte e ricominciare, o chiudere. Finché non risponde non si tocca
/// niente.</summary>
public sealed partial class TrialArchiveViewModel(string backupsFolder) : ObservableObject
{
    private readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Falso sul telefono: la cartella dei backup è dell'app, e da fuori non si apre.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Where))]
    private bool _folderIsReachable = true;

    /// <summary>Il percorso su una riga sua: in mezzo alla frase andava a capo dopo «C:».</summary>
    public string Where => FolderIsReachable
        ? Strings.Startup_Trial_Where + "\n" + backupsFolder
        : Strings.Startup_Trial_WherePhone;

    /// <summary>Vero = mettilo da parte, falso = chiudi.</summary>
    public Task<bool> Answer => _answer.Task;

    [RelayCommand]
    private void SetAside() => _answer.TrySetResult(true);

    [RelayCommand]
    private void Close() => _answer.TrySetResult(false);
}
