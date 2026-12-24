using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Recordum.Core.Backup;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.Presentation.Tests.Services;

/// <summary>TEL5-37: «Prova adesso» che non riesce lo diceva solo nella pagina, con parole semplici. Il motivo vero non restava da nessuna
/// parte, perché nel registro lo scrive il giro automatico, e qui non passa.</summary>
public sealed class BackupSchedulerRunnerAdapterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "recordum-runner-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { /* non creata */ }
    }

    [Fact]
    public async Task A_test_backup_that_fails_leaves_its_reason_in_the_log_and_still_reaches_the_page()
    {
        var lines = new Lines();
        await using var provider = Build(lines, () => throw new IOException("il file scelto non c'è più"));
        await using var scope = provider.CreateAsyncScope();

        var act = () => scope.ServiceProvider.GetRequiredService<IBackupSchedulerRunner>().RunNowAsync();

        (await act.Should().ThrowAsync<IOException>("la pagina deve poterlo dire")).WithMessage("il file scelto non c'è più");
        lines.All.Should().ContainSingle(l => l.Error is IOException).Which.Level.Should().Be(LogLevel.Warning);
    }

    [Fact]
    public async Task A_test_backup_that_goes_well_or_is_cancelled_writes_nothing_of_its_own()
    {
        var lines = new Lines();
        await using var good = Build(lines, () => BackupRunOutcome.Created);
        await using (var scope = good.CreateAsyncScope())
            (await scope.ServiceProvider.GetRequiredService<IBackupSchedulerRunner>().RunNowAsync()).Should().Be(BackupRunOutcome.Created);

        await using var cancelled = Build(lines, () => throw new OperationCanceledException());
        await using (var scope = cancelled.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IBackupSchedulerRunner>().Invoking(r => r.RunNowAsync())
                .Should().ThrowAsync<OperationCanceledException>();

        lines.All.Should().BeEmpty();
    }

    private ServiceProvider Build(Lines lines, Func<BackupRunOutcome> run)
    {
        var services = new ServiceCollection();
        services.AddRecordumCore(RecordumOptions.Resolve([RecordumOptions.DataDirectoryArgument, _dir], _ => null));
        services.AddShellDoubles();
        services.AddScoped<IBackupScheduler>(_ => new Scheduler(run));   // dopo il core: vince l'ultima registrazione
        services.AddSingleton<ILoggerProvider>(lines);
        return services.BuildServiceProvider();
    }

    private sealed class Scheduler(Func<BackupRunOutcome> run) : IBackupScheduler
    {
        public Task<BackupRunOutcome> RunDueAsync(CancellationToken ct = default) => RunNowAsync(ct);
        public async Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default)
        {
            await Task.Yield();
            return run();
        }
        public DateTime? NextRunUtc => null;
        public bool IsEnabled => true;
    }

    private sealed class Lines : ILoggerProvider, ILogger
    {
        public List<(LogLevel Level, string Text, Exception? Error)> All { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => All.Add((logLevel, formatter(state, exception), exception));
        public void Dispose() { }
    }
}
