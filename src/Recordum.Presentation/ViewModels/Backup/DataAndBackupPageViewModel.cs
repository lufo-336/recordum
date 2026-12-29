using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Export;

namespace Recordum.Presentation.ViewModels.Backup;

/// <summary>Impostazioni › Dati e backup: il backup automatico, «Backup ora», «Ripristina», «Torna a prima del ripristino», «Esporta tutto» e la cronologia.
/// Finché è aperta segue anche i backup che partono da soli; la chiude lo scope in cui è nata.</summary>
public sealed partial class DataAndBackupPageViewModel : ObservableObject, IDisposable
{
    private readonly IBackupDialogLauncher _launcher;
    private readonly IExportDialogLauncher _export;
    private readonly BackupSchedulerHost _scheduler;
    private readonly IBackupStoragePaths? _paths;
    private readonly IClock? _clock;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;   // i giri finiscono su un altro thread
    private IReadOnlyList<PreRestoreSnapshot> _undoSnapshots = [];
    private bool _disposed;

    public DataAndBackupPageViewModel(
        BackupSettingsViewModel settings, BackupHistoryViewModel history, IBackupDialogLauncher launcher, IExportDialogLauncher export,
        BackupSchedulerHost scheduler, IBackupStoragePaths? paths = null, IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        (Settings, History, _launcher, _export, _scheduler, _paths, _clock) = (settings, history, launcher, export, scheduler, paths, clock);
        _scheduler.Ran += OnRan;
    }

    public BackupSettingsViewModel Settings { get; }
    public BackupHistoryViewModel History { get; }

    /// <summary>Vero se nella cartella dei backup c'è almeno una copia <c>pre-restore-*.recbak</c> entro i 30 giorni (TEL5-38).</summary>
    public bool CanUndoRestore => _undoSnapshots.Count > 0;

    /// <summary>Quando erano i dati di prima e fino a quando restano sul dispositivo; null se non c'è una copia.</summary>
    public string? UndoRestoreHint
    {
        get
        {
            if (_undoSnapshots.Count == 0) return null;
            var latest = _undoSnapshots[0];
            var zone = _clock?.LocalTimeZone ?? TimeZoneInfo.Utc;
            var created = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(latest.CreatedAtUtc, DateTimeKind.Utc), zone);
            var expires = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(latest.ExpiresAtUtc, DateTimeKind.Utc), zone);
            var culture = CultureInfo.CurrentCulture;
            var pattern = Settings.UsesFiles ? Strings.Backup_UndoRestore_Hint_Phone : Strings.Backup_UndoRestore_Hint;
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
            return string.Format(culture, pattern, created.ToString("d", culture), created.ToString("t", culture), expires.ToString("d", culture));
#pragma warning restore CA1863
        }
    }

    /// <summary>La rilettura dopo un giro partito da solo (per i test).</summary>
    internal Task Following { get; private set; } = Task.CompletedTask;

    public void Dispose()
    {
        _disposed = true;
        _scheduler.Ran -= OnRan;
    }

    private void OnRan(object? sender, EventArgs e)
    {
        if (_disposed) return;
        if (_ui is null) Following = FollowAsync();
        else _ui.Post(_ => Following = FollowAsync(), null);
    }

    private async Task FollowAsync()
    {
        if (_disposed) return;
        try
        {
            await Settings.FollowRunAsync().ConfigureAwait(true);
            if (_disposed) return;
            await History.LoadAsync().ConfigureAwait(true);
            if (_disposed) return;
            RefreshUndoSnapshots();
        }
#pragma warning disable CA1031 // nessuno aspetta questa rilettura: se non riesce la pagina resta com'era, e riaprirla rilegge tutto
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FailureLog.Write("DataAndBackupPageViewModel follow failed", ex);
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
        RefreshUndoSnapshots();
    }

    private void RefreshUndoSnapshots()
    {
        _undoSnapshots = _paths is null
            ? []
            : PreRestoreSnapshots.ListAndPrune(_paths.BackupsDirectory, (_clock?.UtcNow ?? DateTimeOffset.UtcNow).UtcDateTime);
        OnPropertyChanged(nameof(CanUndoRestore));
        OnPropertyChanged(nameof(UndoRestoreHint));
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
        RefreshUndoSnapshots();
        await History.LoadAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task UndoRestoreAsync()
    {
        SavedMessage = null;
        RefreshUndoSnapshots();
        if (_undoSnapshots.Count == 0) return;
        if (await _launcher.ShowUndoRestoreAsync(_undoSnapshots).ConfigureAwait(true)) return;
        RefreshUndoSnapshots();
        await History.LoadAsync().ConfigureAwait(true);
    }
}
