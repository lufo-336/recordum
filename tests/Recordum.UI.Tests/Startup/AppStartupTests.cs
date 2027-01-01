using System.Globalization;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Data;
using Recordum.Data.Maintenance;
using Recordum.Data.Security;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Startup;
using Recordum.TestKit;
using Recordum.UI.Bootstrap;
using Recordum.UI.Diagnostics;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Startup;

public class AppStartupTests
{
    private static string NewDir() => Path.Combine(Path.GetTempPath(), $"appstartup-{Guid.NewGuid():N}");

    private static RecordumOptions ResolveTempOptions(string dir) =>
        RecordumOptions.Resolve([RecordumOptions.DataDirectoryArgument, dir], _ => null);

    [AvaloniaFact]
    public async Task Steps_run_in_the_documented_order()
    {
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        var head = new FakeAppHead { Options = options };
        var host = new FakeStartupHost(options);
        var startup = new AppStartup(head, host);
        try
        {
            var sp = await startup.RunAsync();

            sp.Should().NotBeNull();
            startup.Timeline.Marks.Select(m => m.Step).Should().Equal(
                "options",
                "lock",
                "seed-refusal",
                "reconcile",
                "detect",
                "unlock",
                "container",
                "core-init",
                "culture-theme-rows",
                "home",
                "backup-scheduler",
                "sync-scheduler");
            head.Reported.Should().ContainSingle(line =>
                line.StartsWith("startup options=", StringComparison.Ordinal) && line.Contains("home=", StringComparison.Ordinal));
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sync_scheduler_does_not_start_when_the_head_does_not_run_sync(bool runsSync)
    {
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        var head = new FakeAppHead { Options = options, RunsSync = runsSync };
        var host = new FakeStartupHost(options);
        var startup = new AppStartup(head, host);
        try
        {
            var sp = await startup.RunAsync();

            sp.Should().NotBeNull();
            var steps = startup.Timeline.Marks.Select(m => m.Step).ToList();
            if (runsSync) steps.Should().Contain("sync-scheduler");
            else steps.Should().NotContain("sync-scheduler");
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Core_initialization_does_not_run_on_the_UI_thread()
    {
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        var head = new FakeAppHead { Options = options };
        var host = new FakeStartupHost(options);
        var step = new ThreadRecordingStep();
        var startup = new AppStartup(head, host, services => services.AddSingleton<IStartupStep>(step));
        try
        {
            var sp = await startup.RunAsync();

            sp.Should().NotBeNull();
            step.Called.Should().BeTrue();
            step.OnUiThread.Should().BeFalse();
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task What_a_dead_run_left_behind_is_destroyed_and_what_this_one_writes_is_not()
    {
        // L'unione parte appena la finestra è davanti e le sue copie si chiamano come i resti di ieri. Le date non bastano: un computer
        // lento ci mette secondi, e l'orologio si può spostare.
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        var dead = Path.Combine(options.TempDirectory, "recordum-rs-1.zip");
        var mine = Path.Combine(options.TempDirectory, "recordum-sync-1.zip");
        await File.WriteAllTextAsync(dead, "x", TestContext.Current.CancellationToken);
        File.SetCreationTimeUtc(dead, DateTime.UtcNow.AddDays(-1));
        var host = new FakeStartupHost(options)
        {
            OnMain = () =>
            {
                File.WriteAllText(mine, "x");
                File.SetCreationTimeUtc(mine, DateTime.UtcNow.AddMinutes(-1));
            },
        };
        var firstCheck = new FirstCheck();   // il primo giro dei backup viene dopo la pulizia
        var startup = new AppStartup(new FakeAppHead { Options = options }, host, services => services
            .AddSingleton(new BackupSchedulerOptions { InitialDelay = TimeSpan.Zero, Interval = TimeSpan.FromHours(1) })
            .AddScoped<IBackupScheduler>(_ => firstCheck));
        try
        {
            await startup.RunAsync();
            await firstCheck.Asked.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

            File.Exists(dead).Should().BeFalse("è di un processo morto, e può contenere i dati in chiaro");
            File.Exists(mine).Should().BeTrue("lo sta usando questa app");
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task RunAsync_twice_returns_the_same_task_and_takes_the_lock_once()
    {
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        var head = new FakeAppHead { Options = options };
        var host = new FakeStartupHost(options);
        var startup = new AppStartup(head, host);
        try
        {
            var a = startup.RunAsync();
            var b = startup.RunAsync();
            b.Should().BeSameAs(a);

            var sp = await a;
            sp.Should().NotBeNull();
            startup.Timeline.Marks.Count(m => m.Step == "lock").Should().Be(1);
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_failing_core_initialization_shows_the_fatal_page_with_the_log_path()
    {
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        var head = new FakeAppHead { Options = options };
        var host = new FakeStartupHost(options);
        var startup = new AppStartup(head, host, services => services.AddSingleton<IStartupStep>(new FailingStep()));
        try
        {
            var sp = await startup.RunAsync();

            sp.Should().BeNull();
            host.Calls.Should().Contain("fatal");
            host.Calls.Should().NotContain("main");
            host.FatalLogPath.Should().NotBeNullOrWhiteSpace();
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>«Non chiudere l'app» lo legge solo chi ha già dei dati da aggiornare, non chi la apre per la prima volta o tutti i giorni.</summary>
    [AvaloniaTheory]
    [InlineData("nuovo", false)]
    [InlineData("aggiornato", false)]
    [InlineData("vecchio", true)]
    public async Task The_wait_asks_to_keep_the_app_open_only_while_old_data_are_updated(string database, bool asks)
    {
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        if (database != "nuovo")
            await CreateDatabaseAsync(options, _ => Task.CompletedTask);
        var host = new FakeStartupHost(options);
        var head = new FakeAppHead { Options = options };
        var startup = new AppStartup(head, host, services => { if (database == "vecchio") TheVersionAfter(services); });
        try
        {
            var sp = await startup.RunAsync();

            sp.Should().NotBeNull();
            host.Calls.Contains($"waiting:{Strings.Startup_Waiting_Updating}").Should().Be(asks);
            head.Reported.Count(line => line.StartsWith("DatabaseUpdater [Information]: Updating", StringComparison.Ordinal))
                .Should().Be(asks ? 1 : 0, "di un aggiornamento interrotto nel registro resta almeno l'inizio");
            host.Calls.Should().EndWith("main");
            host.TrialArchive.Should().BeNull("è di questa versione");
            Directory.GetFiles(options.BackupsDirectory, "pre-update-*.db").Should().HaveCount(asks ? 1 : 0);
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData("manca lo spazio")]
    [InlineData("si ferma a metà")]
    [InlineData("dati più recenti dell'app")]
    [InlineData("non si riescono a mettere da parte")]
    public async Task An_update_that_cannot_be_done_says_what_to_do_and_leaves_the_data_alone(string why)
    {
        using var _ = TestCulture.Pin();
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        var (noRoom, newer, trial) = (why == "manca lo spazio", why == "dati più recenti dell'app", why == "non si riescono a mettere da parte");
        await CreateDatabaseAsync(options, async db =>
        {
            if (newer)
            {
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO \"__EFMigrationsHistory\" VALUES ('29991231000000_Future', '99.0.0'); UPDATE app_settings SET value = '99.0' WHERE key = 'schema_version'",
                    TestContext.Current.CancellationToken);
                return;
            }
            if (trial)
                await db.Database.ExecuteSqlRawAsync("UPDATE app_settings SET value = '2.23' WHERE key = 'schema_version'", TestContext.Current.CancellationToken);
            // Il secondo passo della versione dopo crea questa tabella: trovandola già, si ferma.
            else if (!noRoom)
                await db.Database.ExecuteSqlAsync($"CREATE TABLE step_ahead_two (x INTEGER)", TestContext.Current.CancellationToken);
        });
        var before = await File.ReadAllBytesAsync(options.DatabasePath, TestContext.Current.CancellationToken);
        var host = new FakeStartupHost(options) { SetsTheTrialArchiveAside = true };
        var startup = new AppStartup(new FakeAppHead { Options = options }, host,
            services =>
            {
                TheVersionAfter(services);
                if (trial)
                    services.AddSingleton(sp => new ArchiveSetAside(
                        sp.GetRequiredService<IBackupStoragePaths>(), sp.GetRequiredService<IClock>(), NullLogger<ArchiveSetAside>.Instance,
                        after: _ => throw new IOException("la cartella non si scrive")));
                if (!noRoom) return;
                services.AddSingleton(sp => new DatabaseUpdater(
                    sp.GetRequiredService<IDbContextFactory<RecordumDbContext>>(), sp.GetRequiredService<IBackupStoragePaths>(),
                    sp.GetRequiredService<IClock>(), NullLogger<DatabaseUpdater>.Instance, freeSpace: _ => 0));
            });
        try
        {
            var sp = await startup.RunAsync();

            sp.Should().BeNull();
            host.Calls.Should().EndWith("fatal").And.NotContain("main");
            host.FatalMessage.Should().Be(noRoom
                ? string.Format(CultureInfo.CurrentCulture, Strings.Startup_Update_NoSpace, $"{3 * before.Length / 1048576.0:F1}\u00A0MB")
                : newer ? Strings.Startup_Update_DataIsNewer : trial ? Strings.Startup_Trial_Failed : Strings.Startup_Update_Failed);
            host.FatalLogPath.Should().NotBeNullOrWhiteSpace("la causa vera sta lì");
            SqliteConnection.ClearAllPools();
            (await File.ReadAllBytesAsync(options.DatabasePath, TestContext.Current.CancellationToken)).Should().Equal(before);
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>Chi ha provato l'app prima della 1.0 sceglie che cosa fare dei dati di allora: chiudere non tocca niente, metterli da parte porta a una Home vuota.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Data_from_a_trial_version_are_set_aside_only_if_the_user_says_so(bool setAside)
    {
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        await CreateDatabaseAsync(options, async db =>
        {
            HabitRecipe.Done("Corsa").AddTo(db);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            await db.Database.ExecuteSqlRawAsync("UPDATE app_settings SET value = '2.23' WHERE key = 'schema_version'", TestContext.Current.CancellationToken);
        });
        string[] Files() => [.. Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.Combine(dir, "logs"), StringComparison.Ordinal) && Path.GetFileName(f) != "recordum.lock").Order(StringComparer.Ordinal)];
        var (before, files) = (await File.ReadAllBytesAsync(options.DatabasePath, TestContext.Current.CancellationToken), Files());
        var host = new FakeStartupHost(options) { SetsTheTrialArchiveAside = setAside };
        var startup = new AppStartup(new FakeAppHead { Options = options }, host);
        try
        {
            var sp = await startup.RunAsync();

            host.TrialArchive.Should().NotBeNull();
            host.Calls.Should().NotContain("fatal");
            if (setAside)
            {
                host.Calls.Should().EndWith("main");
                await using var db = await sp!.GetRequiredService<IDbContextFactory<RecordumDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
                (await db.HabitNodes.CountAsync(TestContext.Current.CancellationToken)).Should().Be(0);
                var folder = Directory.GetDirectories(options.BackupsDirectory, "archivio-2.23-*").Should().ContainSingle().Subject;
                (await File.ReadAllBytesAsync(Path.Combine(folder, "recordum.db"), TestContext.Current.CancellationToken)).Should().Equal(before);
            }
            else
            {
                sp.Should().BeNull();
                host.Calls.Should().EndWith("trial", "l'ospite ha già chiuso l'app");
                SqliteConnection.ClearAllPools();
                (await File.ReadAllBytesAsync(options.DatabasePath, TestContext.Current.CancellationToken)).Should().Equal(before);
                Files().Should().Equal(files);
            }
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>L'app di domani: il database di oggi, per lei, è da aggiornare.</summary>
    private static void TheVersionAfter(IServiceCollection services) => services.ConfigureDbContext<RecordumDbContext>(b => b.UseMigrationsAhead());

    /// <summary>Un database già usato, con la passphrase che <see cref="FakeStartupHost"/> scrive da sé.</summary>
    private static async Task CreateDatabaseAsync(RecordumOptions options, Func<RecordumDbContext, Task> then)
    {
        var created = await AppComposition.CreateUnlockService(options, new NullSecretStore()).UnlockAsync(
            DbUnlockState.NeedsCreation, "correct horse battery", RememberChoice.LeaveAsIs, TestContext.Current.CancellationToken);
        created.Outcome.Should().Be(UnlockOutcome.Unlocked);
        await using (var services = AppComposition.BuildServices(options, created.Provider!, new NullSecretStore(), new FakeAppHead { Options = options }))
        {
            await AppComposition.InitializeAsync(services);
            await using var db = await services.GetRequiredService<IDbContextFactory<RecordumDbContext>>().CreateDbContextAsync();
            await then(db);
        }
        SqliteConnection.ClearAllPools();
    }

    [AvaloniaFact]
    public async Task A_second_instance_shows_already_running()
    {
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        var head = new FakeAppHead { Options = options };
        var host = new FakeStartupHost(options);
        var startup = new AppStartup(head, host);
        try
        {
            using var held = DataDirectoryLock.TryAcquire(dir);
            held.Should().NotBeNull();

            var sp = await startup.RunAsync();

            sp.Should().BeNull();
            host.Calls.Should().Contain("fatal");
            host.Calls.Should().NotContain("unlock");
            host.Calls.Should().NotContain("main");
            host.FatalMessage.Should().Be(Strings.Startup_AlreadyRunning);
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(DeviceUnlockMode.ScreenLock)]
    [InlineData(null)]
    public async Task Declined_unlock_passes_the_declined_mode_as_proposed_mode_to_UnlockViewModel(DeviceUnlockMode? declinedMode)
    {
        using var _ = TestCulture.Pin();
        var dir = NewDir();
        CrashLogger.ResetForTests();
        var options = ResolveTempOptions(dir);
        var expectedLabel = declinedMode == DeviceUnlockMode.ScreenLock
            ? Strings.Unlock_ScreenLock_Enable
            : Strings.Unlock_Biometric_Enable;
        var head = new FakeAppHead
        {
            Options = options,
            SecretStoreFactory = _ => new DecliningSecretStore(SecretDeclineReason.Cancelled),
            ProposedUnlockMode = DeviceUnlockMode.Biometric,
            DeclinedMode = declinedMode,
        };
        var host = new FakeStartupHost(options);
        var startup = new AppStartup(head, host);
        try
        {
            var setup = AppComposition.CreateUnlockService(options, new NullSecretStore());
            var created = await setup.UnlockAsync(
                DbUnlockState.NeedsCreation,
                "correct horse battery",
                RememberChoice.LeaveAsIs,
                TestContext.Current.CancellationToken);
            created.Outcome.Should().Be(UnlockOutcome.Unlocked);
            // La creazione scrive il salt e un file vuoto: senza le migrazioni lo stato resterebbe NeedsCreation e il
            // portachiavi non verrebbe mai interpellato (il rifiuto non arriverebbe e il test proverebbe solo il default).
            await using (var init = AppComposition.BuildServices(options, created.Provider!, new NullSecretStore(),
                             new FakeAppHead { Options = options }))
            {
                await AppComposition.InitializeAsync(init);
            }
            SqliteConnection.ClearAllPools();
            setup.DetectState().Should().Be(DbUnlockState.NeedsPassphrase);

            var sp = await startup.RunAsync();

            sp.Should().NotBeNull();
            host.CapturedUnlockViewModel.Should().NotBeNull();
            host.CapturedUnlockViewModel!.DeclinedMessage.Should().Be(Strings.Unlock_Declined_Cancelled);
            host.CapturedUnlockViewModel.RememberLabel.Should().Be(expectedLabel);
        }
        finally
        {
            await startup.DisposeAsync();
            SqliteConnection.ClearAllPools();
            CrashLogger.ResetForTests();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private sealed class FakeStartupHost(RecordumOptions options) : IStartupHost
    {
        public List<string> Calls { get; } = [];
        public string? FatalMessage { get; private set; }
        public string? FatalLogPath { get; private set; }
        public UnlockViewModel? CapturedUnlockViewModel { get; private set; }
        public Action? OnMain { get; init; }
        public bool SetsTheTrialArchiveAside { get; init; }
        public TrialArchiveViewModel? TrialArchive { get; private set; }

        public Task<bool> AskAboutTrialArchiveAsync(TrialArchiveViewModel viewModel)
        {
            Calls.Add("trial");
            TrialArchive = viewModel;
            return Task.FromResult(SetsTheTrialArchiveAside);
        }

        public void ShowWaiting(string status) => Calls.Add($"waiting:{status}");

        public async Task<IDbKeyProvider?> UnlockAsync(UnlockViewModel viewModel)
        {
            Calls.Add("unlock");
            CapturedUnlockViewModel = viewModel;
            var unlock = AppComposition.CreateUnlockService(options, new NullSecretStore());
            var state = unlock.DetectState();
            var result = await unlock.UnlockAsync(state, "correct horse battery", RememberChoice.LeaveAsIs);
            return result.Provider;
        }

        public void ShowFatal(string message, string? logPath)
        {
            Calls.Add("fatal");
            FatalMessage = message;
            FatalLogPath = logPath;
        }

        public void ShowMain(IServiceProvider services)
        {
            Calls.Add("main");
            OnMain?.Invoke();
        }
    }

    private sealed class FirstCheck : IBackupScheduler
    {
        private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Asked => _asked.Task;
        public Task<BackupRunOutcome> RunDueAsync(CancellationToken ct = default)
        {
            _asked.TrySetResult();
            return Task.FromResult(BackupRunOutcome.NotDue);
        }
        public Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public DateTime? NextRunUtc => null;
        public bool IsEnabled => true;
    }

    private sealed class ThreadRecordingStep : IStartupStep
    {
        public bool Called { get; private set; }
        public bool? OnUiThread { get; private set; }

        public Task RunAsync(CancellationToken ct = default)
        {
            Called = true;
            OnUiThread = Dispatcher.UIThread.CheckAccess();
            return Task.CompletedTask;
        }
    }

    private sealed class FailingStep : IStartupStep
    {
        public Task RunAsync(CancellationToken ct = default) => throw new InvalidOperationException("boom");
    }

    private sealed class DecliningSecretStore(SecretDeclineReason reason) : ISecretStore
    {
        public bool IsAvailable => true;
        public string? TryRead(SecretKind kind) =>
            kind == SecretKind.DbKey
                ? throw new SecretStoreUnavailableException("declined", reason)
                : null;
        public void Write(SecretKind kind, string value) { }
        public void Delete(SecretKind kind) { }
    }
}
