using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Backup;

/// <summary>Impostazioni › Dati e backup: backup automatico, "Backup ora" / "Ripristina..." e lo storico.</summary>
public sealed partial class DataAndBackupPageViewModel : ObservableObject
{
    private readonly IBackupDialogLauncher _launcher;

    public DataAndBackupPageViewModel(BackupSettingsViewModel settings, BackupHistoryViewModel history, IBackupDialogLauncher launcher)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Settings = settings;
        History = history;
        _launcher = launcher;
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(BackupSettingsViewModel.InertWarning) or nameof(BackupSettingsViewModel.SelfDisabled))
            {
                OnPropertyChanged(nameof(AutoBackupOffWarning));
                OnPropertyChanged(nameof(AutoBackupOffText));
            }
        };
    }

    public BackupSettingsViewModel Settings { get; }
    public BackupHistoryViewModel History { get; }

    /// <summary>Acceso senza passphrase leggibile, o spento dallo scheduler per lo stesso motivo (segnale
    /// <c>backup.auto.disabled_reason</c>): in entrambi i casi l'utente non deve credere che i backup girino.</summary>
    public bool AutoBackupOffWarning => Settings.InertWarning || Settings.SelfDisabled;

    public string AutoBackupOffText => Settings.SelfDisabled
        ? Strings.Backup_Settings_SelfDisabledWarning
        : Strings.Backup_Settings_InertWarning;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        await Settings.LoadAsync(ct).ConfigureAwait(true);
        await History.LoadAsync(ct).ConfigureAwait(true);
        OnPropertyChanged(nameof(AutoBackupOffWarning));
        OnPropertyChanged(nameof(AutoBackupOffText));
    }

    [RelayCommand]
    private async Task BackupNowAsync()
    {
        await _launcher.ShowBackupAsync().ConfigureAwait(true);
        await History.LoadAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        // Riuscito, il database e' chiuso fino all'uscita: rileggere lo storico aspetterebbe per sempre.
        if (await _launcher.ShowRestoreAsync().ConfigureAwait(true)) return;
        await History.LoadAsync().ConfigureAwait(true);
    }
}
