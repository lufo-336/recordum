using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Recordum.Data.Security;
using Recordum.Data.Tests.Fixtures;
using Recordum.Data.Tests.Security;
using Xunit;

namespace Recordum.Data.Tests.Backup;

[Collection(SqlCipherPoolCollection.Name)]
public class RestoreServiceRestoreTests
{
    private const string Pass = "passphrase-1234567890";

    [Fact]
    public async Task Restore_round_trip_recovers_counts_and_writes_pre_restore_snapshot()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            int habitsBefore;
            await using (var db = await fixture.DbFactory.CreateDbContextAsync())
                habitsBefore = await db.HabitNodes.IgnoreQueryFilters().CountAsync();

            var bk = await fixture.CreateBackupAsync(Pass);

            // Wipe a few rows to make restore observable
            await using (var db = await fixture.DbFactory.CreateDbContextAsync())
            {
                await db.HabitNodes.IgnoreQueryFilters().Take(2).ExecuteDeleteAsync();
            }

            var restore = fixture.NewRestoreService();
            var result = await restore.RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: false));

            result.UnavailablePlugins.Should().BeEmpty();

            await using (var db = await fixture.DbFactory.CreateDbContextAsync())
            {
                var habitsAfter = await db.HabitNodes.IgnoreQueryFilters().CountAsync();
                habitsAfter.Should().Be(habitsBefore);
            }

            // Safety snapshot exists
            Directory.EnumerateFiles(fixture.Options.BackupsDirectory, "pre-restore-*.recbak")
                     .Should().NotBeEmpty();
        }
        finally { await fixture.DisposeAsync(); }
    }

    /// <summary>Il manifest può dire una cosa e il database un'altra: senza questo controllo i dati di adesso se ne andrebbero, e al loro posto ce ne
    /// sarebbero che l'app non apre.</summary>
    [Theory]
    [InlineData("2.23", "trial_schema")]
    [InlineData("", "trial_schema")]
    [InlineData("4.0", "incompatible_schema")]
    public async Task What_the_database_inside_says_counts_more_than_the_manifest(string inDatabase, string code)
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var source = await fixture.CreateBackupWithSchemaAsync(Pass, "3.0", inDatabase);
            var before = await fixture.DatabaseBytesAsync();

            var ex = await Assert.ThrowsAsync<RestoreException>(
                () => fixture.NewRestoreService().RestoreAsync(source, Pass, new RestoreOptions(SkipSafetySnapshot: true)));

            ex.Code.Should().Be(code);
            (await fixture.DatabaseBytesAsync()).Should().Equal(before);
            Directory.EnumerateFileSystemEntries(fixture.Options.TempDirectory).Should().BeEmpty("il database in chiaro non resta in giro");
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task Encrypting_the_plaintext_dump_writes_no_journal_to_disk()
    {
        // The rekey of a plaintext file rewrites every page, and a rollback journal on disk would hold the originals in the
        // clear, deleted without SecureWipe (D9 review, measured: all of them).
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var bk = await fixture.CreateBackupAsync(Pass);
            var journals = new List<string>();
            using var watcher = new FileSystemWatcher(fixture.Options.TempDirectory, "recordum-rs-*-journal") { EnableRaisingEvents = true };
            watcher.Created += (_, e) => { lock (journals) journals.Add(e.Name!); };

            await fixture.NewRestoreService().RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: true));

            await Task.Delay(300);   // the watcher's events arrive on their own thread
            lock (journals) journals.Should().BeEmpty();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task Restore_with_SkipSafetySnapshot_does_not_create_pre_restore()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var bk = await fixture.CreateBackupAsync(Pass);
            foreach (var f in Directory.EnumerateFiles(fixture.Options.BackupsDirectory, "pre-restore-*"))
                File.Delete(f);

            var restore = fixture.NewRestoreService();
            await restore.RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: true));

            Directory.EnumerateFiles(fixture.Options.BackupsDirectory, "pre-restore-*").Should().BeEmpty();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task An_open_connection_makes_the_restore_busy_and_leaves_the_data_intact()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var bk = await fixture.CreateBackupAsync(Pass);
            int remaining;
            await using (var db = await fixture.DbFactory.CreateDbContextAsync())
            {
                await db.HabitNodes.IgnoreQueryFilters().Take(2).ExecuteDeleteAsync();
                remaining = await db.HabitNodes.IgnoreQueryFilters().CountAsync();
            }

            await using (var holder = await fixture.DbFactory.CreateDbContextAsync())
            {
                await holder.Database.OpenConnectionAsync();
                var act = () => fixture.NewRestoreService(TimeSpan.FromMilliseconds(300))
                    .RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: true));
                (await act.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be("busy");
            }

            await using (var db = await fixture.DbFactory.CreateDbContextAsync())
                (await db.HabitNodes.IgnoreQueryFilters().CountAsync()).Should().Be(remaining, "il database vivo non è stato toccato");
            Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(fixture.Options.DatabasePath)!, ".restore-new-*")
                .Should().BeEmpty("la copia preparata si cancella");
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task A_live_wal_outside_the_gate_makes_the_restore_busy_before_swapping()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var bk = await fixture.CreateBackupAsync(Pass);
            var attachFile = Path.Combine(Directory.CreateDirectory(fixture.Options.AttachmentsDirectory).FullName, "viva.jpg");
            await File.WriteAllTextAsync(attachFile, "foto attuale");

            using var key = await fixture.KeyProvider.GetKeyAsync();
            await using (var external = SqlCipherConnectionFactory.Open(fixture.Options.DatabasePath, key))
            {
                await using (var cmd = external.CreateCommand())
                {
                    cmd.CommandText = "PRAGMA journal_mode = WAL; PRAGMA wal_autocheckpoint = 0; CREATE TABLE ext_hold (x INT); INSERT INTO ext_hold VALUES (1);";
                    await cmd.ExecuteNonQueryAsync();
                }

                var act = () => fixture.NewRestoreService()
                    .RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: true));

                (await act.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be("busy");
                File.Exists(attachFile).Should().BeTrue("le foto attuali non vengono toccate prima di aver verificato -wal e -journal");
            }
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task After_a_successful_restore_no_other_user_writes_into_the_restored_database()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var bk = await fixture.CreateBackupAsync(Pass);
            await fixture.NewRestoreService(keepGateClosed: true)
                .RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: true));

            // Come il tick dell'auto-backup che registra il proprio backup_log: resta in attesa fino all'uscita.
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            var write = async () =>
            {
                await using var db = await fixture.DbFactory.CreateDbContextAsync(cts.Token);
                await db.AppSettings.Where(x => x.Key == "backup.auto.last_run_utc")
                    .ExecuteUpdateAsync(u => u.SetProperty(x => x.Value, "2099-01-01T00:00:00Z"), cts.Token);
            };
            await write.Should().ThrowAsync<OperationCanceledException>();

            fixture.Gate.Reopen();
            await using (var db = await fixture.DbFactory.CreateDbContextAsync())
                (await db.AppSettings.Where(x => x.Key == "backup.auto.last_run_utc").Select(x => x.Value).SingleOrDefaultAsync())
                    .Should().NotBe("2099-01-01T00:00:00Z");
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task The_database_is_replaced_in_one_go_and_never_leaves_its_place()
    {
        // DSK-158: spostato di lato e poi sostituito, per un momento non c'era; se l'app moriva lì, l'avvio dopo ne creava uno vuoto.
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var bk = await fixture.CreateBackupAsync(Pass);
            var name = Path.GetFileName(fixture.Options.DatabasePath);
            var renames = new System.Collections.Concurrent.ConcurrentQueue<(string? From, string? To)>();
            using var watcher = new FileSystemWatcher(Path.GetDirectoryName(fixture.Options.DatabasePath)!) { EnableRaisingEvents = true };
            watcher.Renamed += (_, e) => renames.Enqueue((e.OldName, e.Name));

            await fixture.NewRestoreService().RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: true));

            var deadline = DateTime.UtcNow.AddSeconds(10);   // gli eventi arrivano su un altro thread
            while (!renames.Any(r => r.To == name) && DateTime.UtcNow < deadline) await Task.Delay(20);
            renames.Should().Contain(r => r.To == name, "è così che la copia ripristinata prende il suo posto");
            renames.Should().NotContain(r => r.From == name);
        }
        finally { await fixture.DisposeAsync(); }
    }

    /// <summary>Chi legge «i dati sono invariati» deve trovarli: se manca un pezzo, quello che era già stato spostato torna indietro.</summary>
    [Theory]
    [InlineData("database", true)]
    [InlineData("database", false)]
    [InlineData("foto", true)]
    [InlineData("foto", false)]
    public void When_a_piece_cannot_take_its_place_everything_is_as_before(string missing, bool hadAttachments)
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"recordum-swap-{Guid.NewGuid():N}")).FullName;
        try
        {
            var db = Path.Combine(root, "recordum.db");
            var attachments = Path.Combine(root, "attachments");
            File.WriteAllText(db, "i dati di prima");
            if (hadAttachments) File.WriteAllText(Path.Combine(Directory.CreateDirectory(attachments).FullName, "vecchia.jpg"), "la foto di prima");
            var newDb = Path.Combine(root, "nuovo.db");
            var newAttachments = Path.Combine(root, "nuove");
            if (missing != "database") File.WriteAllText(newDb, "i dati del backup");
            if (missing != "foto") File.WriteAllText(Path.Combine(Directory.CreateDirectory(newAttachments).FullName, "nuova.jpg"), "la foto del backup");
            var before = Everything();

            var swap = () => RestoreService.CommitSwap(db, newDb, attachments, newAttachments);

            swap.Should().Throw<IOException>();
            Everything().Should().Equal(before, "anche ciò che era pronto torna dove chi chiama lo distrugge: le foto sono in chiaro");
        }
        finally { Directory.Delete(root, recursive: true); }

        string[] Everything() =>
        [
            .. Directory.GetFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
                .Select(file => $"{Path.GetRelativePath(root, file)}: {File.ReadAllText(file)}"),
        ];
    }

    [Fact]
    [Trait("Category", "UnixOnly")]
    public async Task The_restored_database_is_private_at_once_not_at_the_next_start()
    {
        if (OperatingSystem.IsWindows()) return;
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var bk = await fixture.CreateBackupAsync(Pass);
            await fixture.NewRestoreService().RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: true));

            File.GetUnixFileMode(fixture.Options.DatabasePath).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        finally { await fixture.DisposeAsync(); }
    }
}
