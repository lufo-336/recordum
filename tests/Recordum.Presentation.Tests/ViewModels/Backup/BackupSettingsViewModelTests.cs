using System.Globalization;
using FluentAssertions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Backup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Backup;

/// <summary>Il backup automatico nelle Impostazioni: niente «Salva», ogni scelta si scrive quando si fa.</summary>
public class BackupSettingsViewModelTests
{
    private const string Reason = Recordum.Data.Backup.BackupScheduler.DisabledReasonKey;
    private const string LastError = Recordum.Data.Backup.BackupScheduler.LastErrorKey;

    private sealed record Sut(BackupSettingsViewModel Vm, FakeAppSettingService Settings, FakeBackupDialogLauncher Dialogs, FakeBackupSchedulerRunner Runner)
    {
        public string? Saved(string key) => Settings.Store.GetValueOrDefault(key);
    }

    private static Sut Create(
        IAutoBackupKeyStore? keys = null, IBackupSchedulerRunner? runner = null, IFolderPicker? picker = null, bool enabled = true,
        string? reason = null, string? lastError = null, IAutoBackupDocuments? documents = null, string frequency = "7")
    {
        var settings = new FakeAppSettingService
        {
            Store =
            {
                ["backup.auto.enabled"] = enabled ? "true" : "false", ["backup.auto.frequency_days"] = frequency,
                ["backup.auto.retention_count"] = "8", ["backup.auto.path"] = string.Empty,
            },
        };
        if (reason is not null) settings.Store[Reason] = reason;
        if (lastError is not null) settings.Store[LastError] = lastError;
        var dialogs = new FakeBackupDialogLauncher();
        var fakeRunner = new FakeBackupSchedulerRunner();
        return new Sut(new BackupSettingsViewModel(settings, keys ?? new FakeAutoBackupKeyStore(), runner ?? fakeRunner,
            picker ?? new FakeFolderPicker(), documents ?? new FakeAutoBackupDocuments(), new FakeBackupStoragePaths(), dialogs),
            settings, dialogs, fakeRunner);
    }

    private static async Task<Sut> LoadedAsync(
        IAutoBackupKeyStore? keys = null, IBackupSchedulerRunner? runner = null, IFolderPicker? picker = null, bool enabled = true,
        string? reason = null, string? lastError = null)
    {
        var s = Create(keys, runner, picker, enabled, reason, lastError);
        await s.Vm.LoadAsync();
        return s;
    }

    [Fact]
    public async Task Opening_the_page_shows_what_is_saved_and_writes_nothing()
    {
        var s = await LoadedAsync(new FakeAutoBackupKeyStore { Has = true });

        (s.Vm.IsEnabled, s.Vm.FrequencyDays, s.Vm.RetentionCount, s.Vm.Folder, s.Vm.HasPassphrase).Should().Be((true, "7", "8", "", true));
        s.Vm.Warning.Should().BeNull();
        await s.Vm.PendingWrite;
        s.Settings.SetCount.Should().Be(0);
    }

    [Fact]
    public async Task Every_choice_is_written_when_it_is_made_and_only_once()
    {
        var s = await LoadedAsync(enabled: false);

        s.Vm.IsEnabled = true;
        await s.Vm.PendingWrite;
        s.Saved("backup.auto.enabled").Should().Be("true");
        s.Vm.FrequencyDays = "14";
        await s.Vm.PendingWrite;
        s.Saved("backup.auto.frequency_days").Should().Be("14");
        s.Vm.RetentionCount = " 4 ";
        await s.Vm.PendingWrite;
        s.Saved("backup.auto.retention_count").Should().Be("4");
        s.Vm.RetentionCount.Should().Be("4");

        s.Settings.SetCount.Should().Be(3);
        s.Vm.FrequencyDays = "14";
        await s.Vm.PendingWrite;
        s.Settings.SetCount.Should().Be(3, "riscrivere lo stesso numero non è una scelta");
    }

    [Theory]
    [InlineData("", "7")]
    [InlineData("sette", "7")]
    [InlineData("0", "1")]
    [InlineData("-3", "1")]
    [InlineData("400", "365")]
    [InlineData("99999999999999", "7")]
    public async Task A_number_of_days_that_makes_no_sense_goes_back_or_stops_at_the_limit(string written, string shown)
    {
        var s = await LoadedAsync();

        s.Vm.FrequencyDays = written;
        await s.Vm.PendingWrite;

        s.Vm.FrequencyDays.Should().Be(shown);
        s.Saved("backup.auto.frequency_days").Should().Be(shown);
    }

    [Theory]
    [InlineData("0", "1")]
    [InlineData("100", "99")]
    [InlineData("tanti", "8")]
    public async Task Backups_to_keep_stay_between_1_and_99(string written, string shown)
    {
        var s = await LoadedAsync();

        s.Vm.RetentionCount = written;
        await s.Vm.PendingWrite;

        s.Vm.RetentionCount.Should().Be(shown);
        s.Saved("backup.auto.retention_count").Should().Be(shown, "con zero la pulizia dei vecchi non parte e la cartella cresce per sempre");
    }

    [Fact]
    public async Task A_folder_needs_its_whole_path()
    {
        var s = await LoadedAsync();

        s.Vm.Folder = "Backup";
        await s.Vm.PendingWrite;
        s.Vm.FolderError.Should().Be(Strings.Backup_Settings_Folder_Error);
        s.Settings.SetCount.Should().Be(0);

        var whole = Path.Combine(Path.GetTempPath(), "Backup");
        s.Vm.Folder = $"  {whole} ";
        await s.Vm.PendingWrite;
        s.Vm.FolderError.Should().BeNull();
        s.Vm.Folder.Should().Be(whole);
        s.Saved("backup.auto.path").Should().Be(whole);

        s.Vm.Folder = string.Empty;
        await s.Vm.PendingWrite;
        s.Vm.FolderError.Should().BeNull("vuota vuol dire la cartella predefinita");
        s.Saved("backup.auto.path").Should().BeEmpty();
    }

    [Fact]
    public async Task Browsing_starts_from_the_current_folder_and_saves_the_picked_one()
    {
        var picked = Path.Combine(Path.GetTempPath(), "Backups");
        var picker = new FakeFolderPicker { Result = picked };
        var s = await LoadedAsync(picker: picker);

        await s.Vm.BrowseFolderCommand.ExecuteAsync(null);
        await s.Vm.PendingWrite;
        s.Saved("backup.auto.path").Should().Be(picked);
        picker.AskedInitial.Should().Be(s.Vm.DefaultFolder, "folder vuota: il selettore parte dalla cartella predefinita");
        s.Vm.DefaultFolder.Should().Be(new FakeBackupStoragePaths().BackupsDirectory);

        picker.Result = null;
        await s.Vm.BrowseFolderCommand.ExecuteAsync(null);
        s.Vm.Folder.Should().Be(picked, "annullare non cambia niente");
        picker.AskedInitial.Should().Be(picked);
    }

    [Fact]
    public async Task On_without_a_passphrase_it_says_it_will_not_start_and_setting_one_clears_it()
    {
        var s = await LoadedAsync();
        s.Vm.Warning.Should().Be(Strings.Backup_Settings_InertWarning);
        s.Vm.PassphraseButton.Should().Be(Strings.Backup_Settings_Passphrase_Set);
        s.Vm.CanTry.Should().BeFalse();

        s.Dialogs.PassphraseSet = false;
        await s.Vm.SetPassphraseCommand.ExecuteAsync(null);
        s.Vm.HasPassphrase.Should().BeFalse("ha annullato");

        s.Dialogs.PassphraseSet = true;
        await s.Vm.SetPassphraseCommand.ExecuteAsync(null);
        s.Vm.HasPassphrase.Should().BeTrue();
        s.Vm.Warning.Should().BeNull();
        s.Vm.PassphraseButton.Should().Be(Strings.Backup_Settings_Passphrase_Change);
        s.Vm.CanTry.Should().BeTrue();
        s.Dialogs.AskedWhileOneExists.Should().Equal(false, false);
    }

    [Fact]
    public async Task Off_it_warns_about_nothing_and_hides_its_details()
    {
        var s = await LoadedAsync(enabled: false);
        s.Vm.Warning.Should().BeNull("l'ha spento l'utente");
        s.Vm.ShowsDetails.Should().BeFalse();
        s.Vm.IsEnabled = true;
        s.Vm.ShowsDetails.Should().BeTrue();
    }

    [Fact]
    public async Task Switched_off_by_itself_it_says_why_and_the_passphrase_turns_it_back_on()
    {
        var s = await LoadedAsync(enabled: false, reason: "no_passphrase");
        s.Vm.Warning.Should().Be(Strings.Backup_Settings_SelfDisabledWarning);
        s.Vm.ShowsDetails.Should().BeTrue("la passphrase da impostare sta lì");

        s.Dialogs.PassphraseSet = true;
        await s.Vm.SetPassphraseCommand.ExecuteAsync(null);
        await s.Vm.PendingWrite;

        s.Vm.IsEnabled.Should().BeTrue("l'utente non l'aveva mai spento");
        s.Saved("backup.auto.enabled").Should().Be("true");
        s.Saved(Reason).Should().BeEmpty();
        s.Vm.Warning.Should().BeNull();
    }

    [Fact]
    public async Task Once_the_user_decides_the_old_reason_is_forgotten()
    {
        var s = await LoadedAsync(enabled: false, reason: "no_passphrase");

        s.Vm.IsEnabled = true;
        s.Vm.Warning.Should().Be(Strings.Backup_Settings_InertWarning);
        s.Vm.IsEnabled = false;
        await s.Vm.PendingWrite;

        s.Vm.Warning.Should().BeNull("adesso è spento per scelta");
        s.Saved(Reason).Should().BeEmpty();
        s.Saved("backup.auto.enabled").Should().Be("false");
    }

    [Theory]
    [InlineData("folder")]
    [InlineData("failed")]
    public async Task A_backup_that_did_not_work_is_said_on_the_page(string code)
    {
        var s = await LoadedAsync(new FakeAutoBackupKeyStore { Has = true }, lastError: code);
        s.Vm.Warning.Should().Be(code == "folder" ? Strings.Backup_Settings_LastFailed_Folder : Strings.Backup_Settings_LastFailed_Other);

        (await LoadedAsync(new FakeAutoBackupKeyStore { Has = true }, lastError: string.Empty)).Vm.Warning.Should().BeNull();
    }

    [Theory]
    [InlineData("folder", true)]
    [InlineData("failed", false)]
    public async Task Choosing_another_folder_answers_the_warning_about_the_old_one(string code, bool answered)
    {
        var s = await LoadedAsync(new FakeAutoBackupKeyStore { Has = true }, lastError: code);

        s.Vm.Folder = Path.Combine(Path.GetTempPath(), "Altrove");
        await s.Vm.PendingWrite;

        (s.Vm.Warning is null).Should().Be(answered);
        s.Saved(LastError).Should().Be(answered ? string.Empty : code, "riaprendo la pagina deve dire la stessa cosa");
    }

    private sealed class ThrowingKeyStore : IAutoBackupKeyStore
    {
        public bool HasKey() => throw new SecretStoreUnavailableException("GLib: raw english detail");
        public void WriteKey(string passphrase) => throw new SecretStoreUnavailableException("x");
        public void DeleteKey() { }
        public string? ReadKey() => throw new SecretStoreUnavailableException("x");
    }

    [Fact]
    public async Task With_the_keyring_unreachable_the_page_says_so_and_does_not_claim_the_passphrase_is_missing()
    {
        // F2c-8: prima diceva "nessuna passphrase, non partira'" anche quando il portachiavi semplicemente non rispondeva.
        var s = await LoadedAsync(new ThrowingKeyStore());

        s.Vm.IsEnabled.Should().BeTrue();
        s.Vm.KeyringUnavailable.Should().BeTrue();
        s.Vm.Warning.Should().Be(Strings.Backup_Settings_KeyringUnavailable);

        (await LoadedAsync(new ThrowingKeyStore(), enabled: false)).Vm.Warning.Should().BeNull("da spento il portachiavi non serve");
    }

    private sealed class BlockingKeyStore : IAutoBackupKeyStore
    {
        public readonly ManualResetEventSlim Gate = new(false);
        /// <summary>Il lavoro è cominciato: finché non lo è, dopo l'<c>await</c> il thread del test torna libero e potrebbe toccare a lui.</summary>
        public readonly ManualResetEventSlim Started = new(false);
        public int HasKeyThread;
        public bool HasKey() { HasKeyThread = Environment.CurrentManagedThreadId; Started.Set(); Gate.Wait(TimeSpan.FromSeconds(5)); return true; }
        public void WriteKey(string passphrase) { }
        public void DeleteKey() { }
        public string? ReadKey() => null;
    }

    [Fact]
    public async Task Loading_never_waits_for_the_keyring_on_the_calling_thread()
    {
        var store = new BlockingKeyStore();
        var s = Create(store);
        var me = Environment.CurrentManagedThreadId;

        var load = s.Vm.LoadAsync();   // col codice rotto resta qui 5 s sul thread del chiamante

        Environment.CurrentManagedThreadId.Should().Be(me);
        load.IsCompleted.Should().BeFalse();
        store.Started.Wait(TimeSpan.FromSeconds(30)).Should().BeTrue();
        store.Gate.Set();
        await load;
        store.HasKeyThread.Should().NotBe(me);
        s.Vm.HasPassphrase.Should().BeTrue();
    }

    private sealed class ScriptedRunner : IBackupSchedulerRunner
    {
        public readonly ManualResetEventSlim Gate = new(false);
        public readonly ManualResetEventSlim Started = new(false);
        public int Thread;
        public Exception? Throw;
        public Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default)
        {
            Thread = Environment.CurrentManagedThreadId;
            Started.Set();
            Gate.Wait(TimeSpan.FromSeconds(5));   // come ReadKey() sul portachiavi: sincrono
            if (Throw is not null) throw Throw;
            return Task.FromResult(BackupRunOutcome.Created);
        }
    }

    [Fact]
    public async Task Trying_never_runs_the_scheduler_on_the_calling_thread()
    {
        var runner = new ScriptedRunner();
        var s = await LoadedAsync(new FakeAutoBackupKeyStore { Has = true }, runner);
        var me = Environment.CurrentManagedThreadId;

        var trying = s.Vm.TryNowAsync();

        trying.IsCompleted.Should().BeFalse();
        s.Vm.TryResult.Should().Be(Strings.Backup_Create_Running, "un backup con molte foto dura: si deve vedere che lavora");
        runner.Started.Wait(TimeSpan.FromSeconds(30)).Should().BeTrue();
        runner.Gate.Set();
        await trying;
        runner.Thread.Should().NotBe(me);
        s.Vm.TryResult.Should().Be(Strings.Backup_Settings_TestCreated);
    }

    [Theory]
    [InlineData(BackupRunOutcome.Disabled)]
    [InlineData(BackupRunOutcome.Created)]
    [InlineData(BackupRunOutcome.KeyringUnavailable)]
    [InlineData(BackupRunOutcome.SwitchedOff)]
    public async Task Trying_says_what_the_scheduler_actually_did(BackupRunOutcome outcome)
    {
        var s = await LoadedAsync(new FakeAutoBackupKeyStore { Has = true }, lastError: "folder");
        s.Runner.Outcome = outcome;

        await s.Vm.TryNowAsync();

        s.Vm.TryResult.Should().Be(outcome switch
        {
            BackupRunOutcome.Disabled => Strings.Backup_Settings_TestDisabled,
            BackupRunOutcome.Created => Strings.Backup_Settings_TestCreated,
            BackupRunOutcome.KeyringUnavailable => Strings.Backup_Settings_KeyringUnavailable,
            _ => null,
        });
        var switchedOff = outcome == BackupRunOutcome.SwitchedOff;
        s.Vm.IsEnabled.Should().Be(!switchedOff, "spento dallo scheduler: l'interruttore lo segue");
        s.Vm.SelfDisabled.Should().Be(switchedOff);
        if (switchedOff) s.Vm.Warning.Should().Be(Strings.Backup_Settings_SelfDisabledWarning);
        if (outcome == BackupRunOutcome.Created) s.Vm.Warning.Should().BeNull("è riuscito: l'errore di prima è superato");
        await s.Vm.PendingWrite;
        s.Settings.SetCount.Should().Be(0, "quello che è successo l'ha già scritto lo scheduler");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Trying_with_a_folder_that_cannot_be_written_says_so_and_never_shows_the_raw_error(bool folder)
    {
        var runner = new ScriptedRunner { Throw = folder ? new UnauthorizedAccessException("Access to the path is denied") : new InvalidOperationException("raw") };
        runner.Gate.Set();
        var s = await LoadedAsync(new FakeAutoBackupKeyStore { Has = true }, runner);

        await s.Vm.TryNowAsync();

        s.Vm.TryResult.Should().BeNull();
        s.Vm.Warning.Should().Be(folder ? Strings.Backup_Settings_LastFailed_Folder : Strings.Backup_Settings_LastFailed_Other);
    }

    [Fact]
    public async Task A_choice_that_could_not_be_saved_is_said_and_does_not_block_the_next_one()
    {
        var s = await LoadedAsync();
        s.Settings.ThrowOnSet = new InvalidOperationException("database is locked");
        s.Vm.FrequencyDays = "10";
        await s.Vm.PendingWrite;
        s.Vm.SaveFailed.Should().BeTrue();

        s.Settings.ThrowOnSet = null;
        s.Vm.FrequencyDays = "11";
        await s.Vm.PendingWrite;
        s.Vm.SaveFailed.Should().BeFalse();
        s.Saved("backup.auto.frequency_days").Should().Be("11");
    }

    // --- Il telefono: due file scelti al posto della cartella. ---

    private static readonly AutoBackupFiles OnDrive = new("Recordum 1.recbak", "Recordum 2.recbak", AutoBackupFilesPlace.GoogleDrive);

    private static async Task<(Sut Sut, FakeAutoBackupDocuments Documents)> PhoneAsync(
        AutoBackupFiles? files = null, bool passphrase = false, string frequency = "7", string? lastError = null, IBackupSchedulerRunner? runner = null)
    {
        var documents = new FakeAutoBackupDocuments { IsAvailable = true, Files = files };
        var s = Create(new FakeAutoBackupKeyStore { Has = passphrase }, runner, new FakeFolderPicker { IsAvailable = false },
            lastError: lastError, documents: documents, frequency: frequency);
        await s.Vm.LoadAsync();
        return (s, documents);
    }

    private static string Format(string text, params object[] args) => string.Format(CultureInfo.CurrentCulture, text, args);

    [Fact]
    public async Task Each_head_shows_its_own_way_to_choose_a_place()
    {
        var computer = (await LoadedAsync()).Vm;
        (computer.IsAvailable, computer.CanPickFolder, computer.UsesFiles).Should().Be((true, true, false));

        var phone = (await PhoneAsync()).Sut.Vm;
        (phone.IsAvailable, phone.CanPickFolder, phone.UsesFiles).Should().Be((true, false, true));

        var neither = Create(picker: new FakeFolderPicker { IsAvailable = false }).Vm;
        neither.IsAvailable.Should().BeFalse("senza un posto dove salvarli il backup automatico non c'e'");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task On_the_phone_it_needs_a_place_and_a_passphrase_and_says_which_one_is_missing(bool place, bool passphrase)
    {
        var (s, _) = await PhoneAsync(place ? OnDrive : null, passphrase);

        s.Vm.Warning.Should().Be((place, passphrase) switch
        {
            (false, false) => Strings.Backup_Settings_InertWarning_Both,
            (false, true) => Strings.Backup_Settings_InertWarning_Place,
            (true, false) => Strings.Backup_Settings_InertWarning,
            _ => null,
        });
        s.Vm.CanTry.Should().Be(place && passphrase);
    }

    [Fact]
    public async Task Choosing_the_two_files_and_the_passphrase_makes_it_ready()
    {
        var (s, documents) = await PhoneAsync();
        s.Vm.FilesHint.Should().Be(Strings.Backup_Settings_Files_Hint);
        s.Vm.FilesButton.Should().Be(Strings.Backup_Settings_Files_Choose);
        var changed = new List<string?>();
        s.Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await s.Vm.PickFilesCommand.ExecuteAsync(null);
        s.Dialogs.PassphraseSet = true;
        await s.Vm.SetPassphraseCommand.ExecuteAsync(null);

        documents.Asked.Should().Be(1);
        s.Vm.FilesHint.Should().Be(Format(Strings.Backup_Settings_Files_OnDrive, "Phone 1", "Phone 2"), "l'estensione non dice niente a nessuno");
        s.Vm.FilesButton.Should().Be(Strings.Backup_Settings_Files_Change);
        s.Vm.Warning.Should().BeNull();
        s.Vm.CanTry.Should().BeTrue();
        changed.Should().Contain([nameof(s.Vm.FilesHint), nameof(s.Vm.FilesButton), nameof(s.Vm.Warning), nameof(s.Vm.CanTry)]);
    }

    [Theory]
    [InlineData(AutoBackupFilesPlace.GoogleDrive)]
    [InlineData(AutoBackupFilesPlace.ThisPhone)]
    [InlineData(AutoBackupFilesPlace.Elsewhere)]
    public async Task The_row_says_where_they_go_and_what_that_means(AutoBackupFilesPlace place)
    {
        var (s, _) = await PhoneAsync(new AutoBackupFiles("Mio 1.recbak", "Mio.2", place));

        s.Vm.FilesHint.Should().Be(Format(place switch
        {
            AutoBackupFilesPlace.GoogleDrive => Strings.Backup_Settings_Files_OnDrive,
            AutoBackupFilesPlace.ThisPhone => Strings.Backup_Settings_Files_OnPhone,
            _ => Strings.Backup_Settings_Files_Elsewhere,
        }, "Mio 1", "Mio.2"));
    }

    [Fact]
    public async Task On_the_phone_it_is_daily_unless_the_user_wrote_another_number()
    {
        var (s, _) = await PhoneAsync();
        s.Vm.FrequencyDays.Should().Be("1", "e' il numero che varra' appena si sceglie il posto");
        await s.Vm.PendingWrite;
        s.Settings.SetCount.Should().Be(0, "aprire la pagina non scrive niente");

        await s.Vm.PickFilesCommand.ExecuteAsync(null);
        await s.Vm.PendingWrite;
        s.Saved("backup.auto.frequency_days").Should().Be("1");

        s.Vm.FrequencyDays = "7";
        await s.Vm.PickFilesCommand.ExecuteAsync(null);
        await s.Vm.PendingWrite;
        s.Saved("backup.auto.frequency_days").Should().Be("7", "cambiare i file non tocca il numero scelto dall'utente");
        await s.Vm.LoadAsync();
        s.Vm.FrequencyDays.Should().Be("7");
    }

    [Theory]
    [InlineData("7", "3")]
    [InlineData("7", "7")]
    [InlineData("14", null)]
    public async Task A_number_written_before_choosing_the_place_stays(string saved, string? written)
    {
        var (s, _) = await PhoneAsync(frequency: saved);
        if (written is not null) s.Vm.FrequencyDays = written;

        await s.Vm.PickFilesCommand.ExecuteAsync(null);
        await s.Vm.PendingWrite;

        s.Vm.FrequencyDays.Should().Be(written ?? saved);
        s.Saved("backup.auto.frequency_days").Should().Be(written ?? saved);
    }

    [Theory]
    [InlineData(AutoBackupFilesPick.Cancelled)]
    [InlineData(AutoBackupFilesPick.SameFile)]
    [InlineData(AutoBackupFilesPick.NotReusable)]
    public async Task A_choice_that_did_not_go_through_says_why_and_keeps_the_files_of_before(AutoBackupFilesPick answer)
    {
        var (s, documents) = await PhoneAsync(OnDrive, passphrase: true, lastError: "folder");
        documents.Answer = answer;

        await s.Vm.PickFilesCommand.ExecuteAsync(null);
        await s.Vm.PendingWrite;

        s.Vm.FilesError.Should().Be(answer switch
        {
            AutoBackupFilesPick.SameFile => Strings.Backup_Settings_Files_Same,
            AutoBackupFilesPick.NotReusable => Strings.Backup_Settings_Files_NotReusable,
            _ => null,
        });
        s.Vm.FilesHint.Should().Be(Format(Strings.Backup_Settings_Files_OnDrive, "Recordum 1", "Recordum 2"));
        s.Vm.Warning.Should().Be(Strings.Backup_Settings_LastFailed_File, "il guasto di prima c'e' ancora");
        s.Settings.SetCount.Should().Be(0);

        documents.Answer = AutoBackupFilesPick.Chosen;
        await s.Vm.PickFilesCommand.ExecuteAsync(null);
        s.Vm.FilesError.Should().BeNull();
    }

    [Theory]
    [InlineData("folder", true)]
    [InlineData("failed", false)]
    public async Task Choosing_two_other_files_answers_the_warning_about_the_old_ones(string code, bool answered)
    {
        var (s, _) = await PhoneAsync(OnDrive, passphrase: true, lastError: code);
        s.Vm.Warning.Should().Be(answered ? Strings.Backup_Settings_LastFailed_File : Strings.Backup_Settings_LastFailed_Other);

        await s.Vm.PickFilesCommand.ExecuteAsync(null);
        await s.Vm.PendingWrite;

        (s.Vm.Warning is null).Should().Be(answered);
        s.Saved(LastError).Should().Be(answered ? string.Empty : code);
    }

    [Theory]
    [InlineData("folder", "")]
    [InlineData("failed", "failed")]
    public async Task A_new_choice_also_answers_a_failure_that_came_while_the_page_was_open(string code, string left)
    {
        // Al ritorno dal primo selettore parte un controllo sui file di prima, e può non riuscire.
        var (s, _) = await PhoneAsync(OnDrive, passphrase: true);
        s.Settings.Store[LastError] = code;

        await s.Vm.PickFilesCommand.ExecuteAsync(null);
        await s.Vm.PendingWrite;

        s.Saved(LastError).Should().Be(left);
    }

    [Fact]
    public async Task A_choice_that_could_not_be_remembered_is_said()
    {
        var (s, documents) = await PhoneAsync();
        documents.Throw = new InvalidOperationException("database is locked");

        await s.Vm.PickFilesCommand.ExecuteAsync(null);

        s.Vm.SaveFailed.Should().BeTrue();
        s.Vm.CanTry.Should().BeFalse();

        documents.Throw = null;
        await s.Vm.PickFilesCommand.ExecuteAsync(null);
        await s.Vm.PendingWrite;
        s.Vm.SaveFailed.Should().BeFalse();
    }

    [Fact]
    public async Task Trying_on_the_phone_names_the_file_and_not_a_folder()
    {
        var runner = new ScriptedRunner { Throw = new IOException("java.io.FileNotFoundException") };
        runner.Gate.Set();
        var (s, _) = await PhoneAsync(OnDrive, passphrase: true, runner: runner);

        await s.Vm.TryNowAsync();

        s.Vm.Warning.Should().Be(Strings.Backup_Settings_LastFailed_File);
    }

    [Fact]
    public async Task If_the_place_turns_out_to_be_missing_the_page_goes_back_to_asking_for_it()
    {
        var (s, _) = await PhoneAsync(OnDrive, passphrase: true);
        s.Runner.Outcome = BackupRunOutcome.NoPlace;

        await s.Vm.TryNowAsync();

        s.Vm.TryResult.Should().BeNull("lo dice l'avviso");
        s.Vm.Warning.Should().Be(Strings.Backup_Settings_InertWarning_Place);
        s.Vm.IsEnabled.Should().BeTrue();
    }
}
