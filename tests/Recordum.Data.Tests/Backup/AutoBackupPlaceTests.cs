using System.Globalization;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Backup;

/// <summary>Il posto del backup automatico lo decide la testa: sul telefono sono due file scelti dall'utente, che possono non
/// esserci ancora, non rispondere, o non prendere il backup fino in fondo.</summary>
public class AutoBackupPlaceTests
{
    private const string Pass = "passphrase-1234567890";
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(30);

    private sealed class Keys(string? key = Pass, List<string>? asked = null) : IAutoBackupKeyStore
    {
        public int Reads;
        public bool HasKey() => key is not null;
        public void WriteKey(string passphrase) => key = passphrase;
        public void DeleteKey() => key = null;
        public string? ReadKey() { Reads++; asked?.Add("passphrase"); return key; }
    }

    private sealed class Place(Func<Task<AutoBackupPlace?>> next, List<string>? asked = null) : IAutoBackupDestination
    {
        public int Asked;
        public async Task<AutoBackupPlace?> NextAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref Asked);
            asked?.Add("place");
            return await next();
        }
    }

    private static AutoBackupPlace Document(EncryptedDbFixture fixture, string name, Func<string, Task>? deliver = null)
    {
        var copy = Path.Combine(fixture.Options.TempDirectory, $"copy-{Guid.NewGuid():N}.recbak");
        return new AutoBackupPlace(copy, new BackupOptions(BackupKind.Auto, name, async _ =>
        {
            if (deliver is not null) await deliver(copy);
            File.Delete(copy);
        }));
    }

    private static async Task<string?> GetAsync(EncryptedDbFixture fixture, string key)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        return (await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key))?.Value;
    }

    private static async Task SetAsync(EncryptedDbFixture fixture, string key, string value)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        (await db.AppSettings.AsTracking().FirstAsync(x => x.Key == key)).Value = value;
        await db.SaveChangesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task With_no_place_chosen_yet_nothing_happens_and_nothing_is_switched_off(bool byHand)
    {
        // Un telefono mai configurato: prima si spegneva da solo al primo giro, perche' la passphrase non c'era.
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var keys = new Keys(null);
            var sched = fixture.NewScheduler(keys, destination: new Place(() => Task.FromResult<AutoBackupPlace?>(null)));

            (byHand ? await sched.RunNowAsync() : await sched.RunDueAsync()).Should().Be(BackupRunOutcome.NoPlace);

            keys.Reads.Should().Be(0);
            sched.IsEnabled.Should().BeTrue();
            (await GetAsync(fixture, "backup.auto.enabled")).Should().Be("true");
            (await GetAsync(fixture, BackupScheduler.DisabledReasonKey)).Should().BeNull();
            (await GetAsync(fixture, BackupScheduler.LastErrorKey)).Should().BeNull("non e' un errore");
            (await GetAsync(fixture, "backup.auto.last_run_utc")).Should().BeEmpty("al prossimo giro si richiede");
            (await fixture.LogService.ListAsync(10)).Should().BeEmpty();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task The_place_is_asked_only_when_a_backup_is_due_and_before_the_passphrase()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var asked = new List<string>();
            var place = new Place(() => Task.FromResult<AutoBackupPlace?>(Document(fixture, "1.recbak")), asked);
            var sched = fixture.NewScheduler(new Keys(asked: asked), destination: place);

            await SetAsync(fixture, "backup.auto.enabled", "false");
            (await sched.RunNowAsync()).Should().Be(BackupRunOutcome.Disabled);
            await SetAsync(fixture, "backup.auto.enabled", "true");
            await SetAsync(fixture, "backup.auto.last_run_utc", fixture.Clock.UtcNow.ToString("O"));
            (await sched.RunDueAsync()).Should().Be(BackupRunOutcome.NotDue);
            asked.Should().BeEmpty();

            (await sched.RunNowAsync()).Should().Be(BackupRunOutcome.Created);
            asked.Should().Equal("place", "passphrase");
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task A_place_that_does_not_answer_is_a_folder_error()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var keys = new Keys();
            var sched = fixture.NewScheduler(keys, destination: new Place(() => throw new InvalidOperationException("java: no such document")));

            await sched.Invoking(s => s.RunDueAsync()).Should().ThrowAsync<InvalidOperationException>("il giro lo scrive nel log");

            (await GetAsync(fixture, BackupScheduler.LastErrorKey)).Should().Be(BackupScheduler.FolderError, "e' il posto che va sistemato");
            (await GetAsync(fixture, "backup.auto.last_run_utc")).Should().BeEmpty();
            keys.Reads.Should().Be(0);
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task Closing_the_app_while_the_place_is_asked_is_not_an_error()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var sched = fixture.NewScheduler(new Keys(), destination: new Place(() => throw new OperationCanceledException()));

            await sched.Invoking(s => s.RunDueAsync()).Should().ThrowAsync<OperationCanceledException>();

            (await GetAsync(fixture, BackupScheduler.LastErrorKey)).Should().BeNull();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task A_backup_that_could_not_be_delivered_leaves_no_row_and_the_next_run_tries_again()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var broken = true;
            var sched = fixture.NewScheduler(new Keys(), destination: new Place(() => Task.FromResult<AutoBackupPlace?>(
                Document(fixture, "Recordum telefono 1.recbak", _ => broken ? throw new IOException("drive") : Task.CompletedTask))));

            await sched.Invoking(s => s.RunDueAsync()).Should().ThrowAsync<IOException>();

            (await fixture.LogService.ListAsync(10)).Should().BeEmpty();
            (await GetAsync(fixture, "backup.auto.last_run_utc")).Should().BeEmpty("un backup non arrivato non conta come fatto");
            (await GetAsync(fixture, BackupScheduler.LastErrorKey)).Should().Be(BackupScheduler.FolderError);
            Directory.EnumerateFileSystemEntries(fixture.Options.TempDirectory).Should().BeEmpty();

            broken = false;
            (await sched.RunDueAsync().WaitAsync(Soon)).Should().Be(BackupRunOutcome.Created, "un giro fallito non chiude il cancello");
            (await fixture.LogService.ListAsync(10)).Should().ContainSingle().Which.Path.Should().Be("Recordum telefono 1.recbak");
            (await GetAsync(fixture, BackupScheduler.LastErrorKey)).Should().BeEmpty();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task Two_runs_at_the_same_time_make_one_backup()
    {
        // Il giro a tempo e quello al ritorno nell'app: il secondo aspetta e rilegge se e' ancora dovuto.
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var slow = new Place(async () => { inside.TrySetResult(); await go.Task; return Document(fixture, "1.recbak"); });

            var first = fixture.NewScheduler(new Keys(), destination: slow).RunDueAsync();
            await inside.Task.WaitAsync(Soon);
            var second = fixture.NewScheduler(new Keys(), destination: slow).RunDueAsync();
            await Task.Delay(200);
            (second.IsCompleted, slow.Asked).Should().Be((false, 1), "aspetta il suo turno");
            go.SetResult();

            (await first.WaitAsync(Soon)).Should().Be(BackupRunOutcome.Created);
            (await second.WaitAsync(Soon)).Should().Be(BackupRunOutcome.NotDue);
            slow.Asked.Should().Be(1);
            (await fixture.LogService.ListAsync(10)).Should().ContainSingle();
        }
        finally { await fixture.DisposeAsync(); }
    }

    private sealed class Lines : ILogger<BackupScheduler>
    {
        public List<(LogLevel Level, string Text)> All { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => All.Add((logLevel, formatter(state, exception)));
    }

    [Fact]
    public async Task A_backup_writes_in_the_log_how_big_it_is_and_how_long_it_took_delivery_included()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var log = new Lines();
            var sched = fixture.NewScheduler(new Keys(), log, new Place(() => Task.FromResult<AutoBackupPlace?>(
                Document(fixture, "1.recbak", _ => Task.Delay(1100)))));

            await sched.RunDueAsync();

            var size = (await fixture.LogService.ListAsync(10)).Single().SizeBytes;
            var (level, text) = log.All.Should().ContainSingle().Subject;
            level.Should().Be(LogLevel.Information);
            var said = Regex.Match(text, @"(?<bytes>\d+) bytes in (?<seconds>\d+\.\d) s");
            said.Groups["bytes"].Value.Should().Be(size.ToString(CultureInfo.InvariantCulture), text);
            double.Parse(said.Groups["seconds"].Value, CultureInfo.InvariantCulture).Should().BeGreaterThan(1, text);
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task On_the_computer_the_place_is_a_dated_file_in_the_chosen_folder_or_in_the_default_one()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var folder = new FolderBackupDestination(fixture.DbFactory, fixture.Options, fixture.Clock);

            (await folder.NextAsync()).Should().Be(new AutoBackupPlace(
                Path.Combine(fixture.Options.BackupsDirectory, "auto-20260501-000000.recbak"), new BackupOptions(BackupKind.Auto)));

            var chosen = Path.Combine(fixture.RootDir, "altrove");
            await SetAsync(fixture, FolderBackupDestination.FolderKey, chosen);
            (await folder.NextAsync())!.Path.Should().Be(Path.Combine(chosen, "auto-20260501-000000.recbak"));
        }
        finally { await fixture.DisposeAsync(); }
    }
}
