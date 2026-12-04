using System.Globalization;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Backup;

// ISyncService? resta opzionale perché la shell WPF congelata (ServiceRegistrar) risolve RestoreDialogViewModel senza unione.
public sealed partial class RestoreDialogViewModel(IRestoreService restore, IOpenFileDialog openDialog, ISyncService? sync = null) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceFileName))]
    private string _sourcePath = string.Empty;
    [ObservableProperty] private string _passphrase = string.Empty;
    [ObservableProperty] private BackupManifest? _manifest;
    [ObservableProperty] private bool _isPreviewLoaded;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private bool _isCompleted;
    [ObservableProperty] private string? _errorMessage;
    private int _previewVersion;
    public ObservableCollection<string> Warnings { get; } = [];
    public ObservableCollection<string> UnavailablePlugins { get; } = [];

    public string SourceFileName => string.IsNullOrWhiteSpace(SourcePath) ? string.Empty : Path.GetFileName(SourcePath);

    partial void OnSourcePathChanged(string value) { ResetPreview(); }
    partial void OnPassphraseChanged(string value) { ResetPreview(); }

    private void ResetPreview()
    {
        _previewVersion++;
        IsPreviewLoaded = false;
        Manifest = null;
        Warnings.Clear();
        UnavailablePlugins.Clear();
        IsCompleted = false;
        PreviewCommand.NotifyCanExecuteChanged();
        RunCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private async Task BrowseAsync()
    {
        if (IsRunning) return;   // ExecuteAsync non consulta CanExecute
        var p = await openDialog.PromptAsync(Strings.Backup_FileFilter);
        if (!IsRunning && !string.IsNullOrWhiteSpace(p)) SourcePath = p;
    }

    private bool CanBrowse() => !IsRunning;

    [RelayCommand(CanExecute = nameof(CanPreview))]
    private async Task PreviewAsync()
    {
        if (!CanPreview()) return;   // ExecuteAsync non consulta CanExecute
        var source = SourcePath;
        var passphrase = Passphrase;
        var version = _previewVersion;
        ErrorMessage = null;
        try
        {
            var p = await restore.PreviewAsync(source, passphrase);
            if (!IsCurrentPreviewInputs(version, source, passphrase)) return;
            var syncJoined = await IsSyncJoinedAsync();
            if (!IsCurrentPreviewInputs(version, source, passphrase)) return;
            Manifest = p.Manifest;
            Warnings.Clear();
#pragma warning disable CA1863 // CompositeFormat caching not worth it for a once-per-dialog UI string
            foreach (var id in p.InactivePlugins)
                Warnings.Add(string.Format(CultureInfo.CurrentCulture, Strings.Restore_PluginInactive, id));
#pragma warning restore CA1863
            if (syncJoined)
                Warnings.Add(Strings.Restore_SyncActiveNote);
            IsPreviewLoaded = true;
            RunCommand.NotifyCanExecuteChanged();
        }
        catch (RestoreException ex)
        {
            if (IsCurrentPreviewInputs(version, source, passphrase))
                ErrorMessage = Readable(ex.Code);
        }
    }

    private bool IsCurrentPreviewInputs(int version, string source, string passphrase) =>
        !IsRunning
        && version == _previewVersion
        && string.Equals(SourcePath, source, StringComparison.Ordinal)
        && string.Equals(Passphrase, passphrase, StringComparison.Ordinal);

    private async Task<bool> IsSyncJoinedAsync()
    {
        if (sync is null) return false;
        try { return await sync.GetJoinStateAsync(CancellationToken.None) == SyncJoinState.Joined; }
#pragma warning disable CA1031 // la nota e' di cortesia: un errore del servizio non deve rompere l'anteprima
        catch (Exception) { return false; }
#pragma warning restore CA1031
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        if (IsRunning) return;   // ExecuteAsync non consulta CanExecute
        IsRunning = true;
        PreviewCommand.NotifyCanExecuteChanged();
        RunCommand.NotifyCanExecuteChanged();
        BrowseCommand.NotifyCanExecuteChanged();
        ErrorMessage = null;
        try
        {
            var r = await restore.RestoreAsync(SourcePath, Passphrase, new RestoreOptions(SkipSafetySnapshot: false));
            UnavailablePlugins.Clear();
            foreach (var p in r.UnavailablePlugins) UnavailablePlugins.Add(p);
            IsCompleted = true;
        }
        catch (RestoreException ex) { ErrorMessage = Readable(ex.Code); }
        finally
        {
            IsRunning = false;
            PreviewCommand.NotifyCanExecuteChanged();
            RunCommand.NotifyCanExecuteChanged();
            BrowseCommand.NotifyCanExecuteChanged();
        }
    }

    private static string Readable(string code) => code switch
    {
        "invalid_format" => Strings.Restore_Errors_InvalidFormat,
        "invalid_passphrase" => Strings.Restore_Errors_InvalidPassphrase,
        "incompatible_schema" => Strings.Restore_Errors_IncompatibleSchema,
        "safety_snapshot_failed" => Strings.Restore_Errors_SafetySnapshotFailed,
        "busy" => Strings.Restore_Errors_Busy,
        "swap_failed" => Strings.Restore_Errors_SwapFailed,
#pragma warning disable CA1863 // CompositeFormat caching not worth it for a once-per-dialog UI string
        _ => string.Format(CultureInfo.CurrentCulture, Strings.Restore_Errors_Failed, code),
#pragma warning restore CA1863
    };

    private bool CanPreview() =>
        !string.IsNullOrWhiteSpace(SourcePath) && Passphrase.Length >= 12 && !IsRunning;

    private bool CanRun() => IsPreviewLoaded && !IsRunning && !IsCompleted;
}
