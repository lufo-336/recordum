using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.Backup;

/// <summary>La finestrella che imposta la passphrase dei backup automatici, conservata nel portachiavi del sistema.</summary>
public sealed partial class AutoBackupPassphraseViewModel(IAutoBackupKeyStore keys) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _passphrase = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _confirmPassphrase = string.Empty;

    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isSaved;

    /// <summary>Ce n'era già una: i backup fatti con quella si aprono ancora con quella.</summary>
    [ObservableProperty] private bool _replacesOne;

    public string Hint => NewPassphrase.Hint(Passphrase, ConfirmPassphrase);

    private bool CanSave() => NewPassphrase.IsValid(Passphrase, ConfirmPassphrase);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave()) return;   // ExecuteAsync non consulta CanExecute
        ErrorMessage = null;
        var passphrase = Passphrase;
        // Il portachiavi di Linux è una chiamata sincrona che può attendere uno sblocco: mai sul thread dell'interfaccia (R6).
        try { await Task.Run(() => keys.WriteKey(passphrase)).ConfigureAwait(true); }
        catch (SecretStoreUnavailableException)
        {
            ErrorMessage = Strings.Backup_Settings_KeyringUnavailable;
            return;
        }
        IsSaved = true;
    }
}
