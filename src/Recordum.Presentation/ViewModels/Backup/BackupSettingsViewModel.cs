using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Backup;

public interface IBackupSchedulerRunner
{
    /// <summary>Un backup automatico adesso, anche se non è ancora il momento.</summary>
    Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default);
}

/// <summary>Il backup automatico nelle Impostazioni. Niente «Salva»: ogni scelta si scrive quando si fa. La passphrase si
/// imposta nella sua finestrella (<see cref="IBackupDialogLauncher.ShowAutoBackupPassphraseAsync"/>).</summary>
public sealed partial class BackupSettingsViewModel : ObservableObject
{
    private const string EnabledKey = "backup.auto.enabled";
    private const string FrequencyKey = "backup.auto.frequency_days";
    private const string RetentionKey = "backup.auto.retention_count";
    private const string FolderKey = "backup.auto.path";
    private const string DisabledReasonKey = BackupScheduler.DisabledReasonKey;
    private const string LastErrorKey = BackupScheduler.LastErrorKey;

    /// <summary>Il numero con cui nasce il database: finché c'è questo, sul telefono nessuno ha ancora scelto ogni quanto.</summary>
    private const string SeededFrequency = "7";
    private const string PhoneFrequency = "1";

    private readonly IAppSettingService _settings;
    private readonly IAutoBackupKeyStore _keyStore;
    private readonly IBackupSchedulerRunner _runner;
    private readonly IFolderPicker _folderPicker;
    private readonly IAutoBackupDocuments _documents;
    private readonly IBackupStoragePaths _paths;
    private readonly IBackupDialogLauncher _dialogs;
    private readonly SequentialWrites _writes;
    private bool _loading;
    private string _savedFrequency = SeededFrequency;
    private string _savedRetention = "8";
    private string _savedFolder = string.Empty;

    public BackupSettingsViewModel(
        IAppSettingService settings, IAutoBackupKeyStore keyStore, IBackupSchedulerRunner runner,
        IFolderPicker folderPicker, IAutoBackupDocuments documents, IBackupStoragePaths paths, IBackupDialogLauncher dialogs)
    {
        _settings = settings;
        _keyStore = keyStore;
        _runner = runner;
        _folderPicker = folderPicker;
        _documents = documents;
        _paths = paths;
        _dialogs = dialogs;
        _writes = new SequentialWrites(failed => SaveFailed = failed);
    }

    /// <summary>La cartella che lo scheduler usa quando quella dell'utente e' vuota: la pagina la mostra come suggerimento.</summary>
    public string DefaultFolder => _paths.BackupsDirectory;

    /// <summary>Questa testa sa dove mettere i backup automatici: in una cartella (computer) o in due file scelti (telefono).</summary>
    public bool IsAvailable => CanPickFolder || UsesFiles;

    public bool CanPickFolder => _folderPicker.IsAvailable;

    /// <summary>I backup automatici vanno in due file che si alternano, scelti una volta dall'utente.</summary>
    public bool UsesFiles => _documents.IsAvailable;

    /// <summary>L'ultima scrittura partita da una scelta: le proprietà non si possono attendere.</summary>
    public Task PendingWrite => _writes.Pending;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Warning), nameof(ShowsDetails), nameof(CanTry))]
    private bool _isEnabled;

    // Testo, non numeri: un campo svuotato o scritto male torna al valore di prima, senza un errore di conversione in inglese.
    [ObservableProperty] private string _frequencyDays = SeededFrequency;
    [ObservableProperty] private string _retentionCount = "8";

    [ObservableProperty] private string _folder = string.Empty;
    [ObservableProperty] private string? _folderError;

    /// <summary>I due file scelti; null finché non sono stati scelti, e sempre sul computer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Warning), nameof(CanTry), nameof(FilesHint), nameof(FilesButton))]
    private AutoBackupFiles? _files;

    /// <summary>Perché l'ultima scelta dei due file non è valsa.</summary>
    [ObservableProperty] private string? _filesError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Warning), nameof(CanTry), nameof(PassphraseButton))]
    private bool _hasPassphrase;

    /// <summary>Lo scheduler ha spento il backup automatico da solo (passphrase mancante): vale finché l'utente non decide.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Warning), nameof(ShowsDetails))]
    private bool _selfDisabled;

    /// <summary>Il portachiavi non ha risposto: della passphrase non si sa niente, quindi niente avviso "manca" (F2c-8).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Warning))]
    private bool _keyringUnavailable;

    /// <summary>Perché l'ultimo backup automatico non è riuscito (<see cref="BackupScheduler.LastErrorKey"/>); vuoto se è riuscito.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Warning))]
    private string? _lastError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TryHint))]
    private string? _tryResult;

    /// <summary>L'ultima scelta non è stata salvata.</summary>
    [ObservableProperty] private bool _saveFailed;

    /// <summary>Che cosa impedisce ai backup automatici di partire o di riuscire; null se non c'è niente da sistemare.</summary>
    public string? Warning
    {
        get
        {
            if (SelfDisabled) return Strings.Backup_Settings_SelfDisabledWarning;
            if (!IsEnabled) return null;
            if (KeyringUnavailable) return Strings.Backup_Settings_KeyringUnavailable;
            if (!HasPlace) return HasPassphrase ? Strings.Backup_Settings_InertWarning_Place : Strings.Backup_Settings_InertWarning_Both;
            if (!HasPassphrase) return Strings.Backup_Settings_InertWarning;
            return LastError switch
            {
                null or "" => null,
                BackupScheduler.FolderError => UsesFiles ? Strings.Backup_Settings_LastFailed_File : Strings.Backup_Settings_LastFailed_Folder,
                _ => Strings.Backup_Settings_LastFailed_Other,
            };
        }
    }

    /// <summary>Spento per scelta, il resto non serve; spento da solo, la passphrase che lo riaccende sta lì.</summary>
    public bool ShowsDetails => IsEnabled || SelfDisabled;

    /// <summary>Sul computer una cartella c'è sempre, quella di serie; sul telefono i due file li sceglie l'utente.</summary>
    private bool HasPlace => !UsesFiles || Files is not null;

    public bool CanTry => IsEnabled && HasPassphrase && HasPlace;

    /// <summary>A che cosa servono i due file; dopo averli scelti, quali sono e che cosa vuol dire dove stanno.</summary>
    public string FilesHint => Files is not { } files
        ? Strings.Backup_Settings_Files_Hint
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
        : string.Format(CultureInfo.CurrentCulture, files.Place switch
#pragma warning restore CA1863
        {
            AutoBackupFilesPlace.GoogleDrive => Strings.Backup_Settings_Files_OnDrive,
            AutoBackupFilesPlace.ThisPhone => Strings.Backup_Settings_Files_OnPhone,
            _ => Strings.Backup_Settings_Files_Elsewhere,
        }, WithoutExtension(files.First), WithoutExtension(files.Second));

    public string FilesButton => Files is null ? Strings.Backup_Settings_Files_Choose : Strings.Backup_Settings_Files_Change;

    private static string WithoutExtension(string name) =>
        name.EndsWith(".recbak", StringComparison.OrdinalIgnoreCase) ? name[..^".recbak".Length] : name;

    /// <summary>Che cosa fa la prova; dopo averla fatta, com'è andata.</summary>
    public string TryHint => TryResult ?? Strings.Backup_Settings_Try_Hint;

    public string PassphraseButton => HasPassphrase ? Strings.Backup_Settings_Passphrase_Change : Strings.Backup_Settings_Passphrase_Set;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var enabled = await _settings.GetAsync(EnabledKey, ct).ConfigureAwait(true) == "true";
        var frequency = await _settings.GetAsync(FrequencyKey, ct).ConfigureAwait(true);
        var retention = await _settings.GetAsync(RetentionKey, ct).ConfigureAwait(true);
        var folder = await _settings.GetAsync(FolderKey, ct).ConfigureAwait(true) ?? string.Empty;
        var reason = await _settings.GetAsync(DisabledReasonKey, ct).ConfigureAwait(true);
        var lastError = await _settings.GetAsync(LastErrorKey, ct).ConfigureAwait(true);
        var files = UsesFiles ? await _documents.GetAsync(ct).ConfigureAwait(true) : null;
        // Sul telefono si vede da subito il numero che varrà alla prima scelta del posto; prima di allora non parte niente.
        if (UsesFiles && files is null && frequency == SeededFrequency) frequency = PhoneFrequency;

        // Il portachiavi di Linux e' una chiamata sincrona che puo' attendere un prompt di sblocco: mai sul thread dell'interfaccia (R6).
        // Portachiavi irraggiungibile: la pagina si apre lo stesso e lo dice; non afferma che la passphrase manca (F2c-8).
        bool hasPassphrase, unreachable;
        try { (hasPassphrase, unreachable) = (await Task.Run(_keyStore.HasKey, ct).ConfigureAwait(true), false); }
        catch (SecretStoreUnavailableException) { (hasPassphrase, unreachable) = (false, true); }

        Quietly(() =>
        {
            if (int.TryParse(frequency, NumberStyles.None, CultureInfo.InvariantCulture, out _)) _savedFrequency = frequency!;
            if (int.TryParse(retention, NumberStyles.None, CultureInfo.InvariantCulture, out _)) _savedRetention = retention!;
            _savedFolder = folder;
            (IsEnabled, FrequencyDays, RetentionCount, Folder) = (enabled, _savedFrequency, _savedRetention, folder);
        });
        FolderError = null;
        (Files, FilesError) = (files, null);
        (HasPassphrase, KeyringUnavailable) = (hasPassphrase, unreachable);
        SelfDisabled = !enabled && !string.IsNullOrEmpty(reason);
        LastError = lastError;
    }

    partial void OnIsEnabledChanged(bool value)
    {
        if (_loading) return;
        Write(EnabledKey, value ? "true" : "false");
        if (!SelfDisabled) return;
        // Da adesso è una scelta dell'utente: il motivo per cui si era spento da solo non c'entra più.
        SelfDisabled = false;
        Write(DisabledReasonKey, string.Empty);
    }

    partial void OnFrequencyDaysChanged(string value) =>
        AcceptNumber(FrequencyKey, value, _savedFrequency, 1, 365, number => FrequencyDays = _savedFrequency = number);

    // Almeno uno: con zero la pulizia dei vecchi non parte e la cartella cresce per sempre.
    partial void OnRetentionCountChanged(string value) =>
        AcceptNumber(RetentionKey, value, _savedRetention, 1, 99, number => RetentionCount = _savedRetention = number);

    private void AcceptNumber(string key, string written, string saved, int min, int max, Action<string> show)
    {
        if (_loading) return;
        var number = int.TryParse(written.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)
            ? Math.Clamp(n, min, max).ToString(CultureInfo.InvariantCulture)
            : saved;
        Quietly(() => show(number));
        if (number != saved) Write(key, number);
    }

    partial void OnFolderChanged(string value)
    {
        if (_loading) return;
        var folder = value.Trim();
        if (folder.Length > 0 && !Path.IsPathFullyQualified(folder))
        {
            FolderError = Strings.Backup_Settings_Folder_Error;
            return;
        }

        FolderError = null;
        Quietly(() => Folder = folder);
        if (folder == _savedFolder) return;
        _savedFolder = folder;
        Write(FolderKey, folder);
        ForgetPlaceError();
    }

    /// <summary>L'errore era del posto di prima; se anche quello nuovo non va, il prossimo giro lo riscrive. Conta quello salvato, non
    /// solo quello sulla pagina: un giro può non essere riuscito mentre era aperta.</summary>
    private void ForgetPlaceError()
    {
        if (LastError == BackupScheduler.FolderError) LastError = null;
        _writes.Enqueue(async () =>
        {
            if (await _settings.GetAsync(LastErrorKey).ConfigureAwait(false) == BackupScheduler.FolderError)
                await _settings.SetAsync(LastErrorKey, string.Empty).ConfigureAwait(false);
        });
    }

    [RelayCommand]
    private async Task PickFilesAsync()
    {
        (FilesError, SaveFailed) = (null, false);   // da qui parla solo la scelta di adesso
        try
        {
            var answer = await _documents.PickAsync().ConfigureAwait(true);
            FilesError = answer switch
            {
                AutoBackupFilesPick.SameFile => Strings.Backup_Settings_Files_Same,
                AutoBackupFilesPick.NotReusable => Strings.Backup_Settings_Files_NotReusable,
                _ => null,
            };
            if (answer != AutoBackupFilesPick.Chosen) return;
            var firstTime = Files is null;
            Files = await _documents.GetAsync().ConfigureAwait(true);
            if (firstTime) Write(FrequencyKey, FrequencyDays);
            ForgetPlaceError();
        }
#pragma warning disable CA1031 // il selettore di sistema o il database: la pagina dice che la scelta non è stata salvata, l'app resta aperta
        catch (Exception)
#pragma warning restore CA1031
        {
            SaveFailed = true;
        }
    }

    [RelayCommand]
    private async Task BrowseFolderAsync()
    {
        if (await _folderPicker.PickFolderAsync(string.IsNullOrWhiteSpace(Folder) ? DefaultFolder : Folder).ConfigureAwait(true) is { } picked)
            Folder = picked;
    }

    [RelayCommand]
    private async Task SetPassphraseAsync()
    {
        if (!await _dialogs.ShowAutoBackupPassphraseAsync(HasPassphrase).ConfigureAwait(true)) return;
        HasPassphrase = true;
        KeyringUnavailable = false;
        if (SelfDisabled) IsEnabled = true;   // si era spento da solo: l'utente lo voleva acceso
    }

    public async Task TryNowAsync()
    {
        TryResult = Strings.Backup_Create_Running;
        await PendingWrite.ConfigureAwait(true);   // la cartella appena scelta vale anche per la prova
        // Lo scheduler legge la passphrase dal portachiavi, una chiamata sincrona: fuori dal thread dell'interfaccia.
        try
        {
            var outcome = await Task.Run(() => _runner.RunNowAsync()).ConfigureAwait(true);
            TryResult = outcome switch
            {
                BackupRunOutcome.Created => Strings.Backup_Settings_TestCreated,
                BackupRunOutcome.Disabled => Strings.Backup_Settings_TestDisabled,
                BackupRunOutcome.KeyringUnavailable => Strings.Backup_Settings_KeyringUnavailable,
                _ => null,   // manca il posto o si è spento da solo: lo dice l'avviso
            };
            if (outcome == BackupRunOutcome.Created) LastError = null;
            if (outcome == BackupRunOutcome.NoPlace) Files = null;
            if (outcome == BackupRunOutcome.SwitchedOff) ShowSwitchedOff();
        }
        catch (SecretStoreUnavailableException) { TryResult = Strings.Backup_Settings_KeyringUnavailable; }
#pragma warning disable CA1031 // qualunque guasto si dice nella pagina, con parole leggibili; il dettaglio lo scrive nel registro chi fa il giro
        catch (Exception ex)
#pragma warning restore CA1031
        {
            TryResult = null;
            LastError = ex is IOException or UnauthorizedAccessException ? BackupScheduler.FolderError : BackupScheduler.OtherError;
        }
    }

    /// <summary>Un backup è partito da solo a pagina aperta: si rilegge quello che scrive lui, non quello che sta scegliendo l'utente.
    /// Il portachiavi non si interroga: può voler dire una domanda a schermo.</summary>
    internal async Task FollowRunAsync()
    {
        LastError = await _settings.GetAsync(LastErrorKey).ConfigureAwait(true);
        if (IsEnabled && await _settings.GetAsync(EnabledKey).ConfigureAwait(true) != "true"
            && !string.IsNullOrEmpty(await _settings.GetAsync(DisabledReasonKey).ConfigureAwait(true)))
            ShowSwitchedOff();
    }

    private void ShowSwitchedOff()
    {
        Quietly(() => IsEnabled = false);   // l'ha già scritto lo scheduler
        HasPassphrase = false;
        SelfDisabled = true;
    }

    private void Write(string key, string value) => _writes.Enqueue(() => _settings.SetAsync(key, value).AsTask());

    /// <summary>Cambia una proprietà senza che valga come una scelta dell'utente.</summary>
    private void Quietly(Action change)
    {
        var before = _loading;
        _loading = true;
        try { change(); }
        finally { _loading = before; }
    }
}
