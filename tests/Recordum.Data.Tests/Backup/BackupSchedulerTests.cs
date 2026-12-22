using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Backup;

/// <summary>Lo scheduler chiede la passphrase a un <see cref="IAutoBackupKeyStore"/> invece di aprire il file con
/// DPAPI da sé (Passo 0, task 0.7): con un key store in memoria questi test girano anche su Linux. DPAPI è coperto
/// da <c>DpapiAutoBackupKeyStoreTests</c>.</summary>
public class BackupSchedulerTests
{
    private const string Pass = "passphrase-1234567890";

    private sealed class MemoryKeyStore(string? key) : IAutoBackupKeyStore
    {
        public bool HasKey() => key is not null;
        public void WriteKey(string passphrase) => key = passphrase;
        public void DeleteKey() => key = null;
        public string? ReadKey() => key;
    }

    private sealed class ListLogger : ILogger<BackupScheduler>
    {
        public List<LogLevel> Levels { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Levels.Add(logLevel);
    }

    [Fact]
    public async Task RunDueAsync_runs_when_overdue_and_updates_last_run()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            // last_run = empty (overdue)
            var sched = fixture.NewScheduler(new MemoryKeyStore(Pass));
            (await sched.RunDueAsync()).Should().Be(BackupRunOutcome.Created);

            await using var db = await fixture.DbFactory.CreateDbContextAsync();
            var last = await db.AppSettings.AsNoTracking().FirstAsync(x => x.Key == "backup.auto.last_run_utc");
            last.Value.Should().NotBeEmpty();
            Directory.EnumerateFiles(fixture.Options.BackupsDirectory, "auto-*.recbak").Should().NotBeEmpty();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task RunDueAsync_skips_when_not_due()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await using (var db = await fixture.DbFactory.CreateDbContextAsync())
            {
                var s = await db.AppSettings.FirstAsync(x => x.Key == "backup.auto.last_run_utc");
                s.Value = fixture.Clock.UtcNow.ToString("O");
                await db.SaveChangesAsync();
            }
            var sched = fixture.NewScheduler(new MemoryKeyStore(Pass));
            (await sched.RunDueAsync()).Should().Be(BackupRunOutcome.NotDue);

            Directory.EnumerateFiles(fixture.Options.BackupsDirectory, "auto-*.recbak").Should().BeEmpty();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task Without_a_key_the_auto_backup_switches_itself_off_and_says_so()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var log = new ListLogger();
            var sched = fixture.NewScheduler(new MemoryKeyStore(null), log);
            (await sched.RunDueAsync()).Should().Be(BackupRunOutcome.SwitchedOff);

            await using var db = await fixture.DbFactory.CreateDbContextAsync();
            var enabled = await db.AppSettings.AsNoTracking().FirstAsync(x => x.Key == "backup.auto.enabled");
            enabled.Value.Should().Be("false");
            sched.IsEnabled.Should().BeFalse();
            (await db.AppSettings.AsNoTracking().SingleAsync(x => x.Key == BackupScheduler.DisabledReasonKey))
                .Value.Should().Be("no_passphrase", "la pagina Impostazioni deve poter dire che e' stato lo scheduler");
            log.Levels.Should().ContainSingle().Which.Should().Be(LogLevel.Warning, "prima si spegneva in silenzio (RV-5)");
            Directory.EnumerateFiles(fixture.Options.BackupsDirectory, "auto-*.recbak").Should().BeEmpty();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task A_switched_off_auto_backup_says_so()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await using (var db = await fixture.DbFactory.CreateDbContextAsync())
            {
                var s = await db.AppSettings.AsTracking().FirstAsync(x => x.Key == "backup.auto.enabled");
                s.Value = "false";
                await db.SaveChangesAsync();
            }

            (await fixture.NewScheduler(new MemoryKeyStore(Pass)).RunDueAsync()).Should().Be(BackupRunOutcome.Disabled);
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task A_run_with_a_passphrase_leaves_no_disabled_reason()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await fixture.NewScheduler(new MemoryKeyStore(Pass)).RunDueAsync();

            await using var db = await fixture.DbFactory.CreateDbContextAsync();
            (await db.AppSettings.AsNoTracking().AnyAsync(x => x.Key == BackupScheduler.DisabledReasonKey)).Should().BeFalse();
        }
        finally { await fixture.DisposeAsync(); }
    }

    private sealed class CountingKeyStore(Func<string?> read) : IAutoBackupKeyStore
    {
        public int Reads;
        public bool HasKey() => true;
        public void WriteKey(string passphrase) { }
        public void DeleteKey() { }
        public string? ReadKey() { Reads++; return read(); }
    }

    [Fact]
    public async Task An_unavailable_keyring_skips_the_tick_and_leaves_auto_backup_on()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var log = new ListLogger();
            var store = new CountingKeyStore(() => throw new SecretStoreUnavailableException("keyring down"));
            var sched = fixture.NewScheduler(store, log);
            (await sched.RunDueAsync()).Should().Be(BackupRunOutcome.KeyringUnavailable, "F2c-8: \"Prova\" deve poterlo dire");

            store.Reads.Should().Be(1);
            await using var db = await fixture.DbFactory.CreateDbContextAsync();
            (await db.AppSettings.AsNoTracking().FirstAsync(x => x.Key == "backup.auto.enabled")).Value.Should().Be("true");
            (await db.AppSettings.AsNoTracking().AnyAsync(x => x.Key == BackupScheduler.DisabledReasonKey)).Should().BeFalse();
            sched.IsEnabled.Should().BeTrue();
            log.Levels.Should().ContainSingle();
            Directory.EnumerateFiles(fixture.Options.BackupsDirectory, "auto-*.recbak").Should().BeEmpty();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task The_passphrase_is_not_read_when_no_backup_is_due()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await using (var db = await fixture.DbFactory.CreateDbContextAsync())
            {
                var s = await db.AppSettings.FirstAsync(x => x.Key == "backup.auto.last_run_utc");
                s.Value = fixture.Clock.UtcNow.ToString("O");
                await db.SaveChangesAsync();
            }
            var store = new CountingKeyStore(() => Pass);
            await fixture.NewScheduler(store).RunDueAsync();

            store.Reads.Should().Be(0);
        }
        finally { await fixture.DisposeAsync(); }
    }

    private static async Task SetAsync(EncryptedDbFixture fixture, string key, string value)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        (await db.AppSettings.AsTracking().FirstAsync(x => x.Key == key)).Value = value;
        await db.SaveChangesAsync();
    }

    private static async Task<string?> GetAsync(EncryptedDbFixture fixture, string key)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        return (await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key))?.Value;
    }

    [Fact]
    public async Task Asked_by_hand_it_runs_even_when_it_is_not_due()
    {
        // «Prova adesso» con risposta «non è ancora il momento» non prova niente.
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await SetAsync(fixture, "backup.auto.last_run_utc", fixture.Clock.UtcNow.ToString("O"));

            (await fixture.NewScheduler(new MemoryKeyStore(Pass)).RunNowAsync()).Should().Be(BackupRunOutcome.Created);

            Directory.EnumerateFiles(fixture.Options.BackupsDirectory, "auto-*.recbak").Should().ContainSingle();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task Asked_by_hand_it_still_respects_the_switch()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await SetAsync(fixture, "backup.auto.enabled", "false");
            (await fixture.NewScheduler(new MemoryKeyStore(Pass)).RunNowAsync()).Should().Be(BackupRunOutcome.Disabled);
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task A_backup_that_does_not_work_leaves_a_sign_until_one_works()
    {
        // La cartella dei backup su un disco staccato: ogni giro falliva solo nel log, e l'utente credeva di avere copie.
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var notAFolder = Path.Combine(fixture.RootDir, "staccato");
            await File.WriteAllTextAsync(notAFolder, "qui non si può creare una cartella");
            await SetAsync(fixture, "backup.auto.path", Path.Combine(notAFolder, "Backups"));
            var sched = fixture.NewScheduler(new MemoryKeyStore(Pass));

            await sched.Invoking(s => s.RunDueAsync()).Should().ThrowAsync<IOException>("il giro lo scrive anche nel log");

            (await GetAsync(fixture, BackupScheduler.LastErrorKey)).Should().Be(BackupScheduler.FolderError);
            (await GetAsync(fixture, "backup.auto.last_run_utc")).Should().BeEmpty("un tentativo fallito non conta come fatto: al prossimo giro si riprova");

            await SetAsync(fixture, "backup.auto.path", "");
            (await sched.RunDueAsync()).Should().Be(BackupRunOutcome.Created);
            (await GetAsync(fixture, BackupScheduler.LastErrorKey)).Should().BeNullOrEmpty();
        }
        finally { await fixture.DisposeAsync(); }
    }
}
