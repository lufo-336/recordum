using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Tests.Fixtures;
using Xunit;

namespace Recordum.Presentation.Tests.Bootstrap;

public class BackupSchedulerHostTests
{
    private sealed class FakeScheduler : IBackupScheduler
    {
        private int _runDueCount;
        public Func<BackupRunOutcome> Answer { get; init; } = () => BackupRunOutcome.NotDue;
        public int RunDueCount => Volatile.Read(ref _runDueCount);
        public Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default) => throw new NotSupportedException("il giro a tempo guarda se è dovuto");
        public Task<BackupRunOutcome> RunDueAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref _runDueCount);
            return Task.FromResult(Answer());
        }
        public DateTime? NextRunUtc => null;
        public bool IsEnabled => true;
    }

    [Fact]
    public async Task Initialize_runs_first_due_check_after_initial_delay()
    {
        var sched = new FakeScheduler();
        var services = new ServiceCollection();
        services.AddScoped<IBackupScheduler>(_ => sched);
        using var provider = services.BuildServiceProvider();
        var options = new BackupSchedulerOptions
        {
            InitialDelay = TimeSpan.FromMilliseconds(50),
            Interval = TimeSpan.FromMilliseconds(50),
        };
        using var host = new BackupSchedulerHost(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<BackupSchedulerHost>.Instance,
            options,
            new FakeBackupStoragePaths(),
            new FakeClock(DateTimeOffset.UnixEpoch));

        host.Initialize();
        await Task.Delay(400);

        sched.RunDueCount.Should().BeGreaterThan(0);
    }

    private static (BackupSchedulerHost Host, FakeScheduler Scheduler) Idle(Func<BackupRunOutcome>? answer = null)
    {
        var sched = answer is null ? new FakeScheduler() : new FakeScheduler { Answer = answer };
        var provider = new ServiceCollection().AddScoped<IBackupScheduler>(_ => sched).BuildServiceProvider();
        // I giri a tempo sono lontani: nel test contano solo quelli chiesti.
        return (new BackupSchedulerHost(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<BackupSchedulerHost>.Instance,
            new BackupSchedulerOptions { InitialDelay = TimeSpan.FromHours(1), Interval = TimeSpan.FromHours(1) },
            new FakeBackupStoragePaths(), new FakeClock(DateTimeOffset.UnixEpoch)), sched);
    }

    [Fact]
    public async Task A_check_can_be_asked_at_any_time_while_it_is_running()
    {
        var (host, sched) = Idle();
        using (host)
        {
            await host.CheckNowAsync();
            sched.RunDueCount.Should().Be(0, "prima dell'avvio il database puo' non essere pronto");

            host.Initialize();
            await host.CheckNowAsync();
            await host.CheckNowAsync();
            sched.RunDueCount.Should().Be(2);
        }
    }

    [Theory]
    [InlineData(BackupRunOutcome.Created, 1)]
    [InlineData(BackupRunOutcome.SwitchedOff, 1)]
    [InlineData(null, 1)]   // non riuscito
    [InlineData(BackupRunOutcome.NotDue, 0)]
    [InlineData(BackupRunOutcome.Disabled, 0)]
    [InlineData(BackupRunOutcome.NoPlace, 0)]
    [InlineData(BackupRunOutcome.KeyringUnavailable, 0)]
    public async Task It_says_when_a_run_left_something_to_see(BackupRunOutcome? outcome, int times)
    {
        var (host, _) = Idle(() => outcome ?? throw new IOException("disco pieno"));
        using (host)
        {
            var said = 0;
            host.Ran += (_, _) => said++;
            host.Initialize();

            await host.CheckNowAsync();

            said.Should().Be(times);
        }
    }

    [Fact]
    public async Task Once_stopped_no_check_touches_the_database()
    {
        // Un ripristino ferma l'host e sostituisce il database; tornare nell'app in quel momento non deve riaprirlo.
        var (host, sched) = Idle();
        host.Initialize();
        host.Dispose();

        await host.CheckNowAsync();

        sched.RunDueCount.Should().Be(0);
    }

    [Fact]
    public async Task What_an_interrupted_backup_or_restore_left_behind_is_destroyed()
    {
        // Un ripristino ucciso a metà lascia accanto ai dati una copia intera del database e delle foto: con archivi grandi sono giga
        // che nessuno toglierebbe più.
        var root = Directory.CreateTempSubdirectory("recordum-host-").FullName;
        try
        {
            var paths = new FakeBackupStoragePaths { Root = root };
            Directory.CreateDirectory(Path.Combine(paths.TempDirectory, "recordum-bk-1"));
            Directory.CreateDirectory(Path.Combine(root, ".restore-new-attach-1", "nota"));
            string[] left = [Path.Combine(paths.TempDirectory, "recordum-bk-1", "recordum.db"), Path.Combine(paths.TempDirectory, "recordum-rs-1.zip"),
                Path.Combine(root, ".restore-new-1.db"), Path.Combine(root, ".restore-new-attach-1", "nota", "foto.jpg")];
            string[] data = [paths.DatabasePath, paths.DatabasePath + ".old", paths.SaltFilePath, Path.Combine(root, "restore-new-mio.txt")];
            var other = Path.Combine(paths.TempDirectory, "cam-1.jpg");
            foreach (var file in left.Concat(data).Append(other)) await File.WriteAllTextAsync(file, "x");

            // Anche se sono di un attimo fa: chi riapre l'app dopo un ripristino interrotto riprova, e quei file occupano lo spazio che gli serve.
            await OpenTheAppAsync(paths, DateTimeOffset.UtcNow);
            left.Should().OnlyContain(f => !File.Exists(f));
            Directory.Exists(Path.Combine(root, ".restore-new-attach-1")).Should().BeFalse();
            data.Should().OnlyContain(f => File.Exists(f), "i dati dell'utente non si toccano");
            File.Exists(other).Should().BeTrue("non è di un backup: può essere una foto in arrivo");

            await OpenTheAppAsync(paths, DateTimeOffset.UtcNow.AddMinutes(61));
            File.Exists(other).Should().BeFalse("dopo un'ora non arriva più nessuno");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static async Task OpenTheAppAsync(IBackupStoragePaths paths, DateTimeOffset now)
    {
        var sched = new FakeScheduler();
        using var provider = new ServiceCollection().AddScoped<IBackupScheduler>(_ => sched).BuildServiceProvider();
        using var host = new BackupSchedulerHost(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<BackupSchedulerHost>.Instance,
            new BackupSchedulerOptions { InitialDelay = TimeSpan.FromMilliseconds(20), Interval = TimeSpan.FromHours(1) }, paths, new FakeClock(now));

        host.FindLeftovers();
        host.Initialize();

        var waited = System.Diagnostics.Stopwatch.StartNew();   // il primo giro dei backup viene dopo la pulizia
        while (sched.RunDueCount == 0 && waited.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(20);
        sched.RunDueCount.Should().Be(1);
    }

    [Fact]
    public Task A_cleanup_that_fails_stops_neither_the_app_nor_the_automatic_backups() =>
        OpenTheAppAsync(new BrokenPaths(), DateTimeOffset.UnixEpoch);

    private sealed class BrokenPaths : IBackupStoragePaths
    {
        public string DatabasePath => throw Broken();
        public string KeyFilePath => throw Broken();
        public string SaltFilePath => throw Broken();
        public string AttachmentsDirectory => throw Broken();
        public string BackupsDirectory => throw Broken();
        public string AutoBackupKeyPath => throw Broken();
        public string TempDirectory => throw Broken();
        private static InvalidOperationException Broken() => new("un guasto che nessuno aveva previsto");
    }

    [Fact]
    public void Initialize_is_idempotent()
    {
        var services = new ServiceCollection();
        services.AddScoped<IBackupScheduler>(_ => new FakeScheduler());
        using var provider = services.BuildServiceProvider();
        using var host = new BackupSchedulerHost(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<BackupSchedulerHost>.Instance,
            new BackupSchedulerOptions { InitialDelay = TimeSpan.FromMinutes(5), Interval = TimeSpan.FromMinutes(5) },
            new FakeBackupStoragePaths(),
            new FakeClock(DateTimeOffset.UnixEpoch));

        host.Initialize();
        var second = () => host.Initialize();

        second.Should().NotThrow();
    }

    [Fact]
    public async Task Attachments_moved_aside_by_a_restore_killed_mid_swap_are_recovered_or_shredded()
    {
        var root = Directory.CreateTempSubdirectory("recordum-swap-crash-").FullName;
        try
        {
            var paths = new FakeBackupStoragePaths { Root = root };
            var attachDir = paths.AttachmentsDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var attachOld = attachDir + ".old";

            // Caso A: morto prima di sostituire recordum.db (.restore-new-1.db è ancora lì) → attachments.old torna al suo posto subito.
            await File.WriteAllTextAsync(paths.DatabasePath, "db vecchio");
            await File.WriteAllTextAsync(Path.Combine(root, ".restore-new-1.db"), "db nuovo non ancora scambiato");
            Directory.CreateDirectory(attachOld);
            await File.WriteAllTextAsync(Path.Combine(attachOld, "mia.jpg"), "foto del db vecchio");
            Directory.CreateDirectory(attachDir);
            await File.WriteAllTextAsync(Path.Combine(attachDir, "del-backup.jpg"), "foto del backup interrotto");

            await OpenTheAppAsync(paths, DateTimeOffset.UtcNow);

            Directory.Exists(attachOld).Should().BeFalse();
            File.Exists(Path.Combine(attachDir, "mia.jpg")).Should().BeTrue("il database è ancora quello di prima: ritrova le sue foto");
            File.Exists(Path.Combine(attachDir, "del-backup.jpg")).Should().BeFalse("le foto del backup interrotto vengono distrutte");
            Directory.EnumerateFileSystemEntries(root, ".restore-new-*").Should().BeEmpty();

            // Caso B: morto dopo aver sostituito recordum.db (niente .restore-new-*.db) → attachments.old viene distrutta.
            Directory.CreateDirectory(attachOld);
            await File.WriteAllTextAsync(Path.Combine(attachOld, "vecchia-in-chiaro.jpg"), "da distruggere");

            await OpenTheAppAsync(paths, DateTimeOffset.UtcNow);

            Directory.Exists(attachOld).Should().BeFalse("dopo lo scambio riuscito non restano foto vecchie in chiaro");
            Directory.EnumerateFileSystemEntries(root, ".restore-new-*").Should().BeEmpty();
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task A_listener_that_throws_on_Ran_does_not_stop_the_periodic_loop()
    {
        var sched = new FakeScheduler { Answer = () => BackupRunOutcome.Created };
        using var provider = new ServiceCollection().AddScoped<IBackupScheduler>(_ => sched).BuildServiceProvider();
        using var host = new BackupSchedulerHost(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<BackupSchedulerHost>.Instance,
            new BackupSchedulerOptions { InitialDelay = TimeSpan.FromMilliseconds(15), Interval = TimeSpan.FromMilliseconds(20) },
            new FakeBackupStoragePaths(),
            new FakeClock(DateTimeOffset.UnixEpoch));
        host.Ran += (_, _) => throw new InvalidOperationException("listener rotto");

        host.Initialize();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sched.RunDueCount < 3 && sw.Elapsed < TimeSpan.FromSeconds(5))
            await Task.Delay(20);

        sched.RunDueCount.Should().BeGreaterThanOrEqualTo(3, "un iscritto che lancia non deve spegnere i backup automatici");
    }
}
