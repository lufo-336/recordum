using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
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
