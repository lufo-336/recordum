using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Export;

namespace Recordum.Presentation.ViewModels.Backup;

/// <summary>Impostazioni › Dati e backup: il backup automatico, «Backup ora», «Ripristina», «Esporta tutto» e la cronologia.</summary>
public sealed partial class DataAndBackupPageViewModel(
    BackupSettingsViewModel settings, BackupHistoryViewModel history, IBackupDialogLauncher launcher, IExportDialogLauncher export) : ObservableObject
{
    public BackupSettingsViewModel Settings { get; } = settings;
    public BackupHistoryViewModel History { get; } = history;

    /// <summary>Dove è finito il backup appena fatto; null se l'ultimo gesto non ne ha fatto uno.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackupNowHint))]
    private string? _savedMessage;

    /// <summary>Che cosa fa «Backup ora»; dopo averlo fatto, dove è finito.</summary>
    public string BackupNowHint => SavedMessage ?? Strings.Backup_Now_Hint;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        await Settings.LoadAsync(ct).ConfigureAwait(true);
        await History.LoadAsync(ct).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task BackupNowAsync()
    {
        SavedMessage = null;
        var saved = await launcher.ShowBackupAsync().ConfigureAwait(true);
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
        if (saved is not null) SavedMessage = string.Format(CultureInfo.CurrentCulture, Strings.Backup_Create_Success, saved);
#pragma warning restore CA1863
        await History.LoadAsync().ConfigureAwait(true);
    }

    public bool CanExport => export.IsAvailable;

    [RelayCommand]
    private Task ExportAllAsync() => export.ShowForLibraryAsync();

    [RelayCommand]
    private async Task TryNowAsync()
    {
        await Settings.TryNowAsync().ConfigureAwait(true);
        await History.LoadAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        SavedMessage = null;
        // Riuscito, il database e' chiuso fino all'uscita: rileggere lo storico aspetterebbe per sempre.
        if (await launcher.ShowRestoreAsync().ConfigureAwait(true)) return;
        await History.LoadAsync().ConfigureAwait(true);
    }
}
