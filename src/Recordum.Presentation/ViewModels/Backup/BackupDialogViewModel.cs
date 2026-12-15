using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Backup;

public enum PassphraseStrength { None, Weak, Ok, Strong }

public sealed partial class BackupDialogViewModel(IBackupService backup, IBackupSaveFileDialog saveDialog, IClock clock) : ObservableObject, IDisposable
{
    private BackupSaveTarget? _target;
    private bool _settingFromTarget;

    [ObservableProperty] private string _destination = string.Empty;
    [ObservableProperty] private string _passphrase = string.Empty;
    [ObservableProperty] private string _confirmPassphrase = string.Empty;
    [ObservableProperty] private string? _successPath;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isRunning;

    public PassphraseStrength Strength => Passphrase.Length switch
    {
        0 => PassphraseStrength.None,
        < 8 => PassphraseStrength.Weak,
        < 16 => PassphraseStrength.Ok,
        _ => PassphraseStrength.Strong,
    };

    public string StrengthLabel => Strength switch
    {
        PassphraseStrength.Weak => Strings.Backup_Strength_Weak,
        PassphraseStrength.Ok => Strings.Backup_Strength_Ok,
        PassphraseStrength.Strong => Strings.Backup_Strength_Strong,
        _ => string.Empty,
    };

    partial void OnPassphraseChanged(string value) { OnPropertyChanged(nameof(Strength)); OnPropertyChanged(nameof(StrengthLabel)); RunCommand.NotifyCanExecuteChanged(); }
    partial void OnConfirmPassphraseChanged(string value) => RunCommand.NotifyCanExecuteChanged();

    partial void OnDestinationChanged(string value)
    {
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
        var target = await saveDialog.PromptAsync($"recordum-{local:yyyyMMdd-HHmm}.recbak", Strings.Backup_FileFilter);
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
    }

    private bool CanBrowse() => !IsRunning;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        if (IsRunning) return;   // ExecuteAsync non consulta CanExecute: un secondo clic non lancia un secondo backup
        var target = _target;
        IsRunning = true;
        RunCommand.NotifyCanExecuteChanged();
        BrowseCommand.NotifyCanExecuteChanged();
        SuccessPath = null;
        ErrorMessage = null;
        try
        {
            var path = target?.Path ?? Destination;
            var loggedPath = target is not null && !string.Equals(target.DisplayLocation, target.Path, StringComparison.Ordinal)
                ? target.DisplayLocation
                : null;
            var result = await backup.CreateAsync(path, Passphrase,
                new BackupOptions(BackupKind.Manual, loggedPath, target is null ? null : target.CommitAsync));
            SuccessPath = target?.DisplayLocation ?? result.Path;
        }
#pragma warning disable CA1863 // CompositeFormat caching not worth it for a once-per-dialog UI string
        catch (BackupException ex)
        {
            ErrorMessage = ex.Code == "db_busy_retry_later" ? Strings.Backup_Errors_DbBusy
                : string.Format(CultureInfo.CurrentCulture, Strings.Backup_Errors_Failed, ex.Code);
        }
        catch (Exception ex) { ErrorMessage = string.Format(CultureInfo.CurrentCulture, Strings.Backup_Errors_Failed, ex.Message); }
#pragma warning restore CA1863
        finally
        {
            if (target is not null)
            {
                target.Discard();
                _target = null;
                if (SuccessPath is null && !string.Equals(target.Path, target.DisplayLocation, StringComparison.Ordinal))
                    Destination = string.Empty;
            }
            IsRunning = false;
            RunCommand.NotifyCanExecuteChanged();
            BrowseCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanRun() =>
        !IsRunning
        && !string.IsNullOrWhiteSpace(Destination)
        && Passphrase.Length >= 12
        && Passphrase == ConfirmPassphrase;

    public void Dispose()
    {
        _target?.Discard();
        _target = null;
    }
}
