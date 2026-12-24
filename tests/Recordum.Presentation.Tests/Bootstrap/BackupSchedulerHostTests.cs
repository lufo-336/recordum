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
        public int RunDueCount => Volatile.Read(ref _runDueCount);
        public Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default) => throw new NotSupportedException("il giro a tempo guarda se è dovuto");
        public Task<BackupRunOutcome> RunDueAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref _runDueCount);
            return Task.FromResult(BackupRunOutcome.NotDue);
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

    private static (BackupSchedulerHost Host, FakeScheduler Scheduler) Idle()
    {
        var sched = new FakeScheduler();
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
            using var host = new BackupSchedulerHost(
                new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<BackupSchedulerHost>.Instance,
                new BackupSchedulerOptions(), paths, new FakeClock(DateTimeOffset.UnixEpoch));

            host.CleanupLeftovers(DateTime.UtcNow.AddMinutes(-30));
            left.Should().OnlyContain(f => File.Exists(f), "sono nati dopo l'avvio: possono essere di un ripristino in corso");

            // Chi riapre l'app subito dopo un ripristino interrotto riprova: quei file occupano lo spazio che gli serve.
            host.CleanupLeftovers(DateTime.UtcNow.AddSeconds(1));
            left.Should().OnlyContain(f => !File.Exists(f));
            Directory.Exists(Path.Combine(root, ".restore-new-attach-1")).Should().BeFalse();
            data.Should().OnlyContain(f => File.Exists(f), "i dati dell'utente non si toccano");
            File.Exists(other).Should().BeTrue("non è di un backup: può essere una foto in arrivo");

            host.CleanupLeftovers(DateTime.UtcNow.AddMinutes(61));
            File.Exists(other).Should().BeFalse("dopo un'ora non arriva più nessuno");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task A_cleanup_that_fails_does_not_stop_the_automatic_backups()
    {
        var sched = new FakeScheduler();
        using var provider = new ServiceCollection().AddScoped<IBackupScheduler>(_ => sched).BuildServiceProvider();
        using var host = new BackupSchedulerHost(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<BackupSchedulerHost>.Instance,
            new BackupSchedulerOptions { InitialDelay = TimeSpan.FromMilliseconds(20), Interval = TimeSpan.FromHours(1) },
            new BrokenPaths(), new FakeClock(DateTimeOffset.UnixEpoch));

        host.Initialize();

        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (sched.RunDueCount == 0 && waited.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(20);
        sched.RunDueCount.Should().Be(1);
    }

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
}
