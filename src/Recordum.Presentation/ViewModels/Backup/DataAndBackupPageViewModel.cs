using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Export;

namespace Recordum.Presentation.ViewModels.Backup;

/// <summary>Impostazioni › Dati e backup: il backup automatico, «Backup ora», «Ripristina», «Esporta tutto» e la cronologia.
/// Finché è aperta segue anche i backup che partono da soli; la chiude lo scope in cui è nata.</summary>
public sealed partial class DataAndBackupPageViewModel : ObservableObject, IDisposable
{
    private readonly IBackupDialogLauncher _launcher;
    private readonly IExportDialogLauncher _export;
    private readonly BackupSchedulerHost _scheduler;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;   // i giri finiscono su un altro thread

    public DataAndBackupPageViewModel(
        BackupSettingsViewModel settings, BackupHistoryViewModel history, IBackupDialogLauncher launcher, IExportDialogLauncher export,
        BackupSchedulerHost scheduler)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        (Settings, History, _launcher, _export, _scheduler) = (settings, history, launcher, export, scheduler);
        _scheduler.Ran += OnRan;
    }

    public BackupSettingsViewModel Settings { get; }
    public BackupHistoryViewModel History { get; }

    /// <summary>La rilettura dopo un giro partito da solo (per i test).</summary>
    internal Task Following { get; private set; } = Task.CompletedTask;

    public void Dispose() => _scheduler.Ran -= OnRan;

    private void OnRan(object? sender, EventArgs e)
    {
        if (_ui is null) Following = FollowAsync();
        else _ui.Post(_ => Following = FollowAsync(), null);
    }

    private async Task FollowAsync()
    {
        try
        {
            await Settings.FollowRunAsync().ConfigureAwait(true);
            await History.LoadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // nessuno aspetta questa rilettura: se non riesce la pagina resta com'era, e riaprirla rilegge tutto
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"DataAndBackupPageViewModel follow failed: {ex}");
        }
    }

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
        var saved = await _launcher.ShowBackupAsync().ConfigureAwait(true);
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
        if (saved is not null) SavedMessage = string.Format(CultureInfo.CurrentCulture, Strings.Backup_Create_Success, saved);
#pragma warning restore CA1863
        await History.LoadAsync().ConfigureAwait(true);
    }

    public bool CanExport => _export.IsAvailable;

    [RelayCommand]
    private Task ExportAllAsync() => _export.ShowForLibraryAsync();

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
        if (await _launcher.ShowRestoreAsync().ConfigureAwait(true)) return;
        await History.LoadAsync().ConfigureAwait(true);
    }
}
