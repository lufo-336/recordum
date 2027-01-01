using System.Globalization;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Backup;

/// <summary>Una riga dell'anteprima: «Abitudini», «12».</summary>
public sealed record RestorePreviewRow(string Label, string Value);

/// <summary>Una copia di sicurezza pre-ripristino selezionabile in «Torna a prima del ripristino» (TEL5-38).</summary>
public sealed record UndoSnapshotChoice(string Path, string Label);

public sealed partial class RestoreDialogViewModel(
    IRestoreService restore, IOpenFileDialog openDialog, IClock clock, ISyncService? sync = null) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceFileName))]
    private string _sourcePath = string.Empty;
    [ObservableProperty] private string _passphrase = string.Empty;
    [ObservableProperty] private BackupManifest? _manifest;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsRun))]
    private bool _isPreviewLoaded;
    /// <summary>«Backup fatto il 15/12/2026 14:00»; null senza anteprima.</summary>
    [ObservableProperty] private string? _previewTitle;
    [ObservableProperty] private IReadOnlyList<RestorePreviewRow> _previewRows = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    private bool _isRunning;
    /// <summary>I dati sono stati sostituiti: da qui si può solo chiudere Recordum.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit), nameof(ShowsRun))]
    private bool _isCompleted;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(IsStandardMode),
        nameof(HasSingleUndoChoice),
        nameof(HasMultipleUndoChoices),
        nameof(DialogTitle),
        nameof(LeadText),
        nameof(SourceLabel),
        nameof(PassphraseLabel),
        nameof(PassphraseHint))]
    private bool _isUndoMode;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSingleUndoChoice), nameof(HasMultipleUndoChoices), nameof(SingleUndoLabel))]
    private IReadOnlyList<UndoSnapshotChoice> _undoChoices = [];
    private int _previewVersion;
    public ObservableCollection<string> Warnings { get; } = [];
    public ObservableCollection<string> UnavailablePlugins { get; } = [];

    public string SourceFileName => string.IsNullOrWhiteSpace(SourcePath) ? string.Empty : Path.GetFileName(SourcePath);

    public bool IsStandardMode => !IsUndoMode;
    public bool HasSingleUndoChoice => IsUndoMode && UndoChoices.Count == 1;
    public bool HasMultipleUndoChoices => IsUndoMode && UndoChoices.Count > 1;
    public string SingleUndoLabel => UndoChoices.Count > 0 ? UndoChoices[0].Label : string.Empty;

    public string DialogTitle => IsUndoMode ? Strings.Restore_Undo_Title : Strings.Restore_Title;
    public string LeadText => IsUndoMode ? Strings.Restore_Undo_Lead : Strings.Restore_Lead;
    public string SourceLabel => IsUndoMode ? Strings.Restore_Undo_Source : Strings.Restore_File;
    public string PassphraseLabel => IsUndoMode ? Strings.Restore_Undo_Passphrase : Strings.Restore_Passphrase;
    public string? PassphraseHint => IsUndoMode ? Strings.Restore_Undo_PassphraseHint : null;

    /// <summary>File e passphrase si possono ancora cambiare.</summary>
    public bool CanEdit => !IsRunning && !IsCompleted;

    /// <summary>«Ripristina» compare solo dopo aver visto che cosa c'è dentro, e sparisce quando è fatto.</summary>
    public bool ShowsRun => IsPreviewLoaded && !IsCompleted;

    /// <summary>Prepara la schermata per «Torna a prima del ripristino» (TEL5-38): il file è già scelto (o si sceglie fra le copie
    /// recenti se ce n'è più d'una) e si chiede solo la passphrase di quel ripristino.</summary>
    public void UseUndoSnapshots(IReadOnlyList<PreRestoreSnapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        var culture = CultureInfo.CurrentCulture;
        var choices = new List<UndoSnapshotChoice>(snapshots.Count);
        foreach (var s in snapshots)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(s.CreatedAtUtc, DateTimeKind.Utc), clock.LocalTimeZone);
#pragma warning disable CA1863
            var label = string.Format(culture, Strings.Restore_Undo_When, local.ToString("d", culture), local.ToString("t", culture));
#pragma warning restore CA1863
            choices.Add(new UndoSnapshotChoice(s.Path, label));
        }

        UndoChoices = choices;
        IsUndoMode = true;
        SourcePath = choices.Count > 0 ? choices[0].Path : string.Empty;
        BrowseCommand.NotifyCanExecuteChanged();
    }

    partial void OnSourcePathChanged(string value) { ResetPreview(); }
    partial void OnPassphraseChanged(string value) { ResetPreview(); }

    private void ResetPreview()
    {
        _previewVersion++;
        IsPreviewLoaded = false;
        Manifest = null;
        PreviewTitle = null;
        PreviewRows = [];
        ErrorMessage = null;
        Warnings.Clear();
        UnavailablePlugins.Clear();
        PreviewCommand.NotifyCanExecuteChanged();
        RunCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private async Task BrowseAsync()
    {
        if (!CanBrowse()) return;   // ExecuteAsync non consulta CanExecute
        var p = await openDialog.PromptAsync(Strings.Backup_FileFilter);
        if (CanBrowse() && !string.IsNullOrWhiteSpace(p)) SourcePath = p;
    }

    private bool CanBrowse() => CanEdit && !IsUndoMode;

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
            Describe(p.Manifest, source);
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
#pragma warning disable CA1031 // un guasto qualunque diventa una frase: uscire dal comando chiuderebbe l'app
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (IsCurrentPreviewInputs(version, source, passphrase))
                ErrorMessage = Readable(ex);
        }
    }

    // Niente versione dell'app: i backup fatti prima della 1.0 portano un numero che non è mai esistito.
    private void Describe(BackupManifest manifest, string source)
    {
        var made = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(manifest.CreatedAtUtc, DateTimeKind.Utc), clock.LocalTimeZone);
#pragma warning disable CA1863 // CompositeFormat caching not worth it for a once-per-dialog UI string
        PreviewTitle = string.Format(CultureInfo.CurrentCulture, Strings.Restore_Preview_Made, made.ToString("g", CultureInfo.CurrentCulture));
#pragma warning restore CA1863
        List<RestorePreviewRow> rows =
        [
            new(Strings.Restore_Preview_Habits, Number(manifest.Counts.Habits)),
            new(Strings.Restore_Preview_Records, Number(manifest.Counts.Completions)),
            new(Strings.Restore_Preview_Notes, Number(manifest.Counts.Notes)),
            new(Strings.Restore_Preview_Photos, Number(manifest.Counts.Attachments)),
        ];
        var file = new FileInfo(source);
        if (file.Exists) rows.Add(new(Strings.Restore_Preview_Size, FileSize.Display(file.Length)));
        PreviewRows = rows;

        static string Number(int n) => n.ToString("N0", CultureInfo.CurrentCulture);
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
        if (!CanRun()) return;   // ExecuteAsync non consulta CanExecute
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
#pragma warning disable CA1031 // un guasto qualunque diventa una frase: uscire dal comando chiuderebbe l'app
        catch (Exception ex) { ErrorMessage = Readable(ex); }
#pragma warning restore CA1031
        finally
        {
            IsRunning = false;
            PreviewCommand.NotifyCanExecuteChanged();
            RunCommand.NotifyCanExecuteChanged();
            BrowseCommand.NotifyCanExecuteChanged();
        }
    }

    private static string Readable(Exception ex) => ex switch
    {
        RestoreException known => Readable(known.Code),
        FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException => Strings.Restore_Errors_Unreadable,
        _ => Readable(ex.Message),
    };

    private static string Readable(string code) => code switch
    {
        "unreadable" => Strings.Restore_Errors_Unreadable,
        "invalid_format" => Strings.Restore_Errors_InvalidFormat,
        "invalid_passphrase" => Strings.Restore_Errors_InvalidPassphrase,
        "damaged" => Strings.Restore_Errors_Damaged,
        "no_space" => Strings.Restore_Errors_NoSpace,
        "incompatible_schema" => Strings.Restore_Errors_IncompatibleSchema,
        "trial_schema" => Strings.Restore_Errors_TrialSchema,
        "safety_snapshot_failed" => Strings.Restore_Errors_SafetySnapshotFailed,
        "busy" => Strings.Restore_Errors_Busy,
        "swap_failed" => Strings.Restore_Errors_SwapFailed,
#pragma warning disable CA1863 // CompositeFormat caching not worth it for a once-per-dialog UI string
        _ => string.Format(CultureInfo.CurrentCulture, Strings.Restore_Errors_Failed, code),
#pragma warning restore CA1863
    };

    private bool CanPreview() =>
        !string.IsNullOrWhiteSpace(SourcePath) && Passphrase.Length > 0 && CanEdit;   // corta è sbagliata, e lo dice la lettura

    private bool CanRun() => IsPreviewLoaded && CanEdit;
}
