using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Backup;

public sealed partial class BackupDialogViewModel(IBackupService backup, IBackupSaveFileDialog saveDialog, IClock clock) : ObservableObject, IDisposable
{
    private const string Extension = ".recbak";
    private BackupSaveTarget? _target;
    private bool _settingFromTarget;

    [ObservableProperty] private string _destination = string.Empty;
    /// <summary>Perché quello scritto in <see cref="Destination"/> non va bene; null appena lo si corregge.</summary>
    [ObservableProperty] private string? _destinationError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PassphraseHint))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private string _passphrase = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PassphraseHint))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private string _confirmPassphrase = string.Empty;

    [ObservableProperty] private string? _successPath;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isRunning;

    public string PassphraseHint => NewPassphrase.Hint(Passphrase, ConfirmPassphrase);

    partial void OnDestinationChanged(string value)
    {
        DestinationError = null;
        if (!_settingFromTarget && _target is not null && !string.Equals(value, _target.DisplayLocation, StringComparison.Ordinal))
        {
            _target.Discard();
            _target = null;
        }
        RunCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private async Task BrowseAsync()
    {
        if (IsRunning) return;   // ExecuteAsync non consulta CanExecute
        // Nome in ora locale (TEL5-27): e' cio' che l'utente vede nella cartella.
        var local = TimeZoneInfo.ConvertTime(clock.UtcNow, clock.LocalTimeZone);
        var target = await saveDialog.PromptAsync($"recordum-{local:yyyyMMdd-HHmm}{Extension}", Strings.Backup_FileFilter);
        if (target is null) return;
        if (IsRunning)
        {
            target.Discard();
            return;
        }
        _target?.Discard();
        _target = target;
        _settingFromTarget = true;
        try { Destination = target.DisplayLocation; }
        finally { _settingFromTarget = false; }
        DestinationError = null;   // lo stesso file di prima non è un cambio, ma adesso il sistema ha chiesto
    }

    private bool CanBrowse() => !IsRunning;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        if (!CanRun()) return;   // ExecuteAsync non consulta CanExecute: un secondo clic non lancia un secondo backup
        var target = _target;
        if (target is null && !AcceptTypedDestination()) return;
        IsRunning = true;
        RunCommand.NotifyCanExecuteChanged();
        BrowseCommand.NotifyCanExecuteChanged();
        SuccessPath = null;
        ErrorMessage = null;
        try
        {
            var path = target?.Path ?? Destination;
            // Solo una copia si consegna. Un percorso vero no: quello che c'è lì è un file dell'utente, e resta suo anche se va male.
            var options = target is not null && IsCopy(target)
                ? new BackupOptions(BackupKind.Manual, target.DisplayLocation, target.CommitAsync)
                : new BackupOptions(BackupKind.Manual);
            var result = await backup.CreateAsync(path, Passphrase, options);
            SuccessPath = target?.DisplayLocation ?? result.Path;
        }
#pragma warning disable CA1863 // CompositeFormat caching not worth it for a once-per-dialog UI string
        catch (BackupException ex)
        {
            ErrorMessage = ex.Code == "db_busy_retry_later" ? Strings.Backup_Errors_DbBusy
                : string.Format(CultureInfo.CurrentCulture, Strings.Backup_Errors_Failed, ex.Code);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or UnauthorizedAccessException)
        {
            ErrorMessage = Strings.Backup_Errors_DestinationNotWritable;
        }
        catch (Exception ex) { ErrorMessage = string.Format(CultureInfo.CurrentCulture, Strings.Backup_Errors_Failed, ex.Message); }
#pragma warning restore CA1863
        finally
        {
            // Un percorso vero resta scelto dopo un errore (riprovare non deve richiedere «sostituire?»); un documento
            // consegnato o scartato no, va scelto di nuovo.
            if (target is not null && (SuccessPath is not null || IsCopy(target)))
            {
                target.Discard();
                _target = null;
                if (SuccessPath is null) Destination = string.Empty;
            }
            IsRunning = false;
            RunCommand.NotifyCanExecuteChanged();
            BrowseCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanRun() =>
        !IsRunning
        && !string.IsNullOrWhiteSpace(Destination)
        && NewPassphrase.IsValid(Passphrase, ConfirmPassphrase);

    /// <summary>Un documento da consegnare (telefono): si scrive in una copia, e il suo posto non è un percorso.</summary>
    private static bool IsCopy(BackupSaveTarget target) => !string.Equals(target.Path, target.DisplayLocation, StringComparison.Ordinal);

    /// <summary>Un percorso scritto a mano: intero, con l'estensione dei backup, e mai sopra un file che c'è già. La
    /// finestra di sistema chiede «sostituire?», un campo di testo no.</summary>
    private bool AcceptTypedDestination()
    {
        var path = Destination.Trim();
        if (!Path.IsPathFullyQualified(path) || string.IsNullOrEmpty(Path.GetFileName(path)))
        {
            DestinationError = Strings.Backup_Create_Path_Error;
            return false;
        }

        if (!string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase)) path += Extension;
        Destination = path;
        if (!File.Exists(path)) return true;
        DestinationError = Strings.Backup_Create_Exists;
        return false;
    }

    public void Dispose()
    {
        _target?.Discard();
        _target = null;
    }
}
