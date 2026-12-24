using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Recordum.Data.Interceptors;
using Recordum.Data.Security;
using Recordum.Data.Tests.Fixtures;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Plugins.Contracts.Manifest;

namespace Recordum.Data.Tests.Backup;

/// <summary>Dati grandi: la memoria non li segue, la finestra non si ferma, il disco si libera appena si può, e se lo spazio non basta
/// il ripristino lo dice senza toccare niente.</summary>
[Collection("BackupEnvelope")]   // da sole: la memoria si misura su tutto il processo
public sealed class LargeBackupTests
{
    private const string Pass = "passphrase-1234567890";
    private const long MiB = 1024 * 1024;

    // Argon2id vero chiede 64 MiB per conto suo e coprirebbe la misura.
    private static Task<byte[]> FakeKeyAsync(string passphrase, byte[] salt, ushort mem, byte iterations, byte parallel) =>
        Task.FromResult(SHA256.HashData(Encoding.UTF8.GetBytes($"{passphrase}:{Convert.ToHexString(salt)}")));

    [Fact]
    public async Task Memory_does_not_follow_the_size_of_the_database()
    {
        const int ballast = 48;
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        await ExecuteAsync(fixture, "CREATE TABLE ballast(x BLOB NOT NULL)");
        await ExecuteAsync(fixture, $"WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {ballast}) INSERT INTO ballast SELECT randomblob({MiB}) FROM n");
        var cipher = new AesGcmBackupCipher(FakeKeyAsync);
        var file = Path.Combine(fixture.Options.BackupsDirectory, "grande.recbak");

        var backup = await MeasureAsync(() => fixture.NewBackupService(cipher).CreateAsync(file, Pass, new BackupOptions(BackupKind.Manual)));
        await ExecuteAsync(fixture, "DELETE FROM ballast");
        var restore = await MeasureAsync(() => Restore(fixture, cipher).RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: true)));

        fixture.Gate.Reopen();
        (await ScalarAsync(fixture, "SELECT count(*) || ' ' || sum(length(x)) FROM ballast")).Should().Be($"{ballast} {ballast * MiB}");
        backup.Sqlite.Should().BeLessThan(12 * MiB, "SQLite in un backup");
        restore.Sqlite.Should().BeLessThan(12 * MiB, "SQLite in un ripristino");
        backup.Managed.Should().BeLessThan(24 * MiB, "il resto di un backup");
        restore.Managed.Should().BeLessThan(24 * MiB, "il resto di un ripristino");
    }

    private static async Task<(long Sqlite, long Managed)> MeasureAsync(Func<Task> action)
    {
        SqliteConnection.ClearAllPools();
        var sqlite = SQLitePCL.raw.sqlite3_memory_used();
        SQLitePCL.raw.sqlite3_memory_highwater(1);
        var managed = GC.GetTotalAllocatedBytes(precise: true);
        await action();
        return (SQLitePCL.raw.sqlite3_memory_highwater(0) - sqlite, GC.GetTotalAllocatedBytes(precise: true) - managed);
    }

    [Fact]
    public async Task Whoever_asks_for_a_backup_does_not_do_the_copy_on_its_own_thread()
    {
        // «Backup ora» parte dal thread dell'interfaccia e SQLite lavora su quello che lo chiama: la finestra restava ferma per tutta la
        // copia. Qui un altro tiene il database, così la copia dura quanto si vuole.
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var file = Path.Combine(fixture.Options.BackupsDirectory, "ora.recbak");
        Task backup;
        TimeSpan held;
        using (var key = await fixture.KeyProvider.GetKeyAsync())
        await using (var other = new SqliteConnection($"Data Source={fixture.Options.DatabasePath};Pooling=False"))
        {
            await other.OpenAsync();
            await using (var command = other.CreateCommand())
            {
                command.CommandText = $"{CipherPragmas.Key(key)} PRAGMA locking_mode = EXCLUSIVE; BEGIN EXCLUSIVE;";
                await command.ExecuteNonQueryAsync();
            }
            var watch = Stopwatch.StartNew();
            backup = fixture.NewBackupService().CreateAsync(file, Pass, new BackupOptions(BackupKind.Manual));
            held = watch.Elapsed;
        }

        await backup;
        held.Should().BeLessThan(TimeSpan.FromSeconds(4), "l'attesa del database è di almeno 5 secondi, e non tocca a chi chiama");
        File.Exists(file).Should().BeTrue();
    }

    [Fact]
    public async Task A_backup_drops_its_plaintext_files_before_encrypting_the_archive()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var photo = Directory.CreateDirectory(Path.Combine(fixture.Options.AttachmentsDirectory, "nota")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(photo, "foto.jpg"), new byte[1000]);
        string[] left = [];
        var cipher = new WatchedCipher { BeforeEncrypt = () => left = FilesIn(fixture.Options.TempDirectory) };

        await fixture.NewBackupService(cipher).CreateAsync(
            Path.Combine(fixture.Options.BackupsDirectory, "x.recbak"), Pass, new BackupOptions(BackupKind.Manual));

        left.Should().Equal(["inner.zip"], "di una copia intera dei dati in più sul disco non c'è bisogno");
    }

    [Fact]
    public async Task While_the_file_is_delivered_nothing_is_left_in_the_clear()
    {
        // Sul telefono la consegna è la copia su Drive, più la rilettura: minuti, e Android può chiudere l'app nel mezzo.
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        string[]? left = null;

        await fixture.NewBackupService().CreateAsync(Path.Combine(fixture.Options.BackupsDirectory, "x.recbak"), Pass,
            new BackupOptions(BackupKind.Manual, DeliverAsync: _ =>
            {
                left = FilesIn(fixture.Options.TempDirectory);
                return Task.CompletedTask;
            }));

        left.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public async Task While_a_restore_waits_for_the_database_nothing_is_left_in_the_clear()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var file = (await fixture.CreateBackupAsync(Pass)).Path;
        Task restore;
        string[]? left = null;
        await using (var busy = await fixture.DbFactory.CreateDbContextAsync())
        {
            await busy.Database.OpenConnectionAsync();   // qualcuno sta ancora leggendo: lo scambio aspetta
            restore = Restore(fixture).RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: true));
            var waited = Stopwatch.StartNew();
            while (left is null && waited.Elapsed < TimeSpan.FromSeconds(30))
            {
                await Task.Delay(20);
                await using var other = await fixture.DbFactory.CreateDbContextAsync();
                try { other.Database.OpenConnection(); }
                catch (DatabaseQuiescedException) { left = FilesIn(fixture.Options.TempDirectory); }
            }
        }

        await restore;
        left.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public async Task A_restore_that_fails_destroys_the_photos_it_had_taken_out()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var folder = Directory.CreateDirectory(Path.Combine(fixture.Options.AttachmentsDirectory, "nota"));
        await File.WriteAllBytesAsync(Path.Combine(folder.FullName, "foto.jpg"), Enumerable.Repeat((byte)7, 5000).ToArray());
        var file = (await fixture.CreateBackupAsync(Pass)).Path;
        FileStream? held = null;
        var keys = new WatchedKeys(fixture.KeyProvider, () =>
        {
            // Si chiede la chiave anche prima; le foto sono fuori dall'archivio solo l'ultima volta.
            if (Directory.EnumerateFiles(fixture.RootDir, "foto.jpg", SearchOption.AllDirectories)
                    .FirstOrDefault(f => f.Contains(".restore-new-attach-", StringComparison.Ordinal)) is not { } staged) return;
            held = new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            throw new IOException("Input/output error", 5);
        });

        var act = () => Restore(fixture, keys: keys).RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: true));

        await act.Should().ThrowAsync<IOException>();
        await using (held)
        {
            var bytes = new byte[held!.Length];
            await held.ReadExactlyAsync(bytes);
            bytes.Should().HaveCount(5000).And.OnlyContain(b => b == 0);
        }
        Directory.EnumerateFileSystemEntries(fixture.RootDir, ".restore-new-*").Should().BeEmpty();
    }

    [Fact]
    public async Task A_restore_waits_for_a_backup_that_is_still_copying_the_database()
    {
        // La copia apre il file per conto suo: senza dirlo al cancello, su Windows lo scambio falliva con un errore oscuro.
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var waits = false;
        var keys = new WatchedKeys(fixture.KeyProvider, () =>
        {
            try { fixture.Gate.QuiesceAsync(TimeSpan.FromMilliseconds(200)).GetAwaiter().GetResult().Dispose(); }
            catch (TimeoutException) { waits = true; }
        });

        await fixture.NewBackupService(keys: keys).CreateAsync(
            Path.Combine(fixture.Options.BackupsDirectory, "x.recbak"), Pass, new BackupOptions(BackupKind.Manual));

        waits.Should().BeTrue();
    }

    [Fact]
    public async Task A_restore_drops_the_decrypted_archive_before_encrypting_the_database()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var file = (await fixture.CreateBackupAsync(Pass)).Path;
        string[] left = [];
        // L'ultima volta che si chiede la chiave è per la copia nuova.
        var keys = new WatchedKeys(fixture.KeyProvider, () => left = [.. FilesIn(fixture.Options.TempDirectory).Select(f => Path.GetExtension(f))]);

        await Restore(fixture, keys: keys).RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: true));

        left.Should().Equal([".db"], "resta solo il database da cifrare");
        FilesIn(fixture.Options.TempDirectory).Should().BeEmpty();
    }

    [Fact]
    public async Task The_preview_destroys_its_plaintext_copy_not_just_deletes_it()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var file = (await fixture.CreateBackupAsync(Pass)).Path;
        var copy = "";
        FileStream? held = null;
        var cipher = new WatchedCipher { AfterDecrypt = output => copy = ((FileStream)output).Name };
        // I plugin si guardano dopo aver letto l'archivio: chi tiene il file aperto da qui vede che cosa c'è dentro quando sparisce.
        var plugins = new WatchedPlugins(() => held ??= new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

        await Restore(fixture, cipher, plugins: plugins).PreviewAsync(file, Pass);

        await using (held)
        {
            var bytes = new byte[held!.Length];
            await held.ReadExactlyAsync(bytes);
            bytes.Length.Should().BeGreaterThan(1000);
            bytes.Count(b => b != 0).Should().Be(0, "il database dell'utente in chiaro non deve restare fra i blocchi liberi del disco");
        }
        File.Exists(copy).Should().BeFalse();
    }

    [Theory]
    [InlineData("windows", 1)]
    [InlineData("windows, on a handle", 1)]
    [InlineData("unix", 1)]
    [InlineData("windows", 2)]
    [InlineData("sqlite", 2)]
    public async Task A_full_disk_is_said_as_a_full_disk(string where, int atTheReading)
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var file = (await fixture.CreateBackupAsync(Pass)).Path;
        var habits = await ScalarAsync(fixture, "SELECT count(*) FROM habit_nodes");
        var readings = 0;
        var cipher = new WatchedCipher
        {
            AfterDecrypt = _ =>
            {
                if (++readings == atTheReading) throw where switch   // la prima è l'anteprima, la seconda il ripristino
                {
                    "windows" => new IOException("There is not enough space on the disk.", unchecked((int)0x80070070)),
                    "windows, on a handle" => new IOException("The disk is full.", unchecked((int)0x80070027)),
                    "unix" => new IOException("No space left on device", 28),
                    _ => new SqliteException("SQLite Error 13: 'database or disk is full'.", 13),
                };
            },
        };

        var act = () => Restore(fixture, cipher).RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: true));

        (await act.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be("no_space");
        FilesIn(fixture.Options.TempDirectory).Should().BeEmpty();
        (await ScalarAsync(fixture, "SELECT count(*) FROM habit_nodes")).Should().Be(habits);
    }

    [Theory]
    [InlineData(true, "no_space")]
    [InlineData(false, "safety_snapshot_failed")]
    public async Task A_safety_copy_that_does_not_fit_is_a_matter_of_space(bool full, string code)
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var file = (await fixture.CreateBackupAsync(Pass)).Path;
        var backups = new FailingBackups(full ? new IOException("No space left on device", 28) : new IOException("Input/output error", 5));

        var act = () => Restore(fixture, backups: backups).RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: false));

        (await act.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be(code);
    }

    [Fact]
    public async Task Without_room_for_the_data_the_restore_stops_before_writing_them()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var file = (await fixture.CreateBackupAsync(Pass)).Path;
        var database = new FileInfo(fixture.Options.DatabasePath).Length;
        var habits = await ScalarAsync(fixture, "SELECT count(*) FROM habit_nodes");
        var encrypted = false;
        var keys = new WatchedKeys(fixture.KeyProvider, () => encrypted |= FilesIn(fixture.Options.TempDirectory).Any(f => f.EndsWith(".db", StringComparison.Ordinal)));

        // Il database in chiaro ci sta, la sua copia cifrata no: senza contarla ci si accorgerebbe a disco pieno.
        var act = () => Restore(fixture, keys: keys, freeSpace: _ => database * 3 / 2).RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: true));

        (await act.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be("no_space");
        encrypted.Should().BeFalse("non si comincia nemmeno a estrarre");
        FilesIn(fixture.Options.TempDirectory).Should().BeEmpty();
        Directory.EnumerateFileSystemEntries(fixture.RootDir, ".restore-new-*").Should().BeEmpty();
        (await ScalarAsync(fixture, "SELECT count(*) FROM habit_nodes")).Should().Be(habits);
    }

    [Fact]
    public async Task A_file_that_does_not_fit_is_not_even_opened()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var file = (await fixture.CreateBackupAsync(Pass)).Path;
        var opened = false;
        var cipher = new WatchedCipher { AfterDecrypt = _ => opened = true };

        var act = () => Restore(fixture, cipher, freeSpace: _ => new FileInfo(file).Length / 2).PreviewAsync(file, Pass);

        (await act.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be("no_space");
        opened.Should().BeFalse("un telefono col disco pieno si ferma tutto, non solo Recordum");
    }

    [Fact]
    public async Task Data_that_do_not_fit_are_said_before_making_the_safety_copy()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var file = (await fixture.CreateBackupAsync(Pass)).Path;
        var database = new FileInfo(fixture.Options.DatabasePath).Length;
        var backups = new FailingBackups(new InvalidOperationException("la copia di sicurezza non si doveva nemmeno cominciare"));

        var act = () => Restore(fixture, backups: backups, freeSpace: _ => database).RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: false));

        (await act.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be("no_space");
    }

    [Fact]
    public async Task Photos_that_are_still_files_count_too()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var database = new FileInfo(fixture.Options.DatabasePath).Length;
        var folder = Directory.CreateDirectory(Path.Combine(fixture.Options.AttachmentsDirectory, "nota"));
        await File.WriteAllBytesAsync(Path.Combine(folder.FullName, "foto.jpg"), new byte[3 * database]);
        var file = (await fixture.CreateBackupAsync(Pass)).Path;

        // Per il database e la sua copia basterebbe.
        var act = () => Restore(fixture, freeSpace: _ => 3 * database).RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: true));

        (await act.Should().ThrowAsync<RestoreException>()).Which.Code.Should().Be("no_space");
    }

    [Fact]
    public async Task Just_enough_room_is_enough()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        var file = (await fixture.CreateBackupAsync(Pass)).Path;
        var asked = "";
        var room = new FileInfo(fixture.Options.DatabasePath).Length * 21 / 10;

        await Restore(fixture, freeSpace: where => { asked = where; return room; }).RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: true));

        asked.Should().Be(fixture.Options.TempDirectory);
    }

    [Fact]
    public void The_free_space_is_the_real_one()
    {
        var free = RestoreService.FreeSpace(Path.GetTempPath());

        free.Should().BeGreaterThan(0);
        free.Should().BeLessThan(long.MaxValue, "quello vuol dire «non lo so», e il controllo non fermerebbe mai nessuno");
        RestoreService.FreeSpace(OperatingSystem.IsWindows() ? @"\\server-che-non-esiste\cartella" : "/cartella/che/non/esiste")
            .Should().Be(long.MaxValue, "senza risposta si va avanti");
    }

    private static RestoreService Restore(EncryptedDbFixture fixture, IBackupCipher? cipher = null, IDbKeyProvider? keys = null,
        IPluginManager? plugins = null, IBackupService? backups = null, Func<string, long>? freeSpace = null) =>
        new(fixture.DbFactory, keys ?? fixture.KeyProvider, fixture.Options, cipher ?? new AesGcmBackupCipher(), new BackupArchiveReader(),
            backups ?? fixture.NewBackupService(), plugins ?? fixture.PluginManager, fixture.Clock, fixture.Gate, freeSpace: freeSpace);

    private static string[] FilesIn(string directory) =>
        [.. Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];

    private static async Task ExecuteAsync(EncryptedDbFixture fixture, string sql)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        await db.Database.ExecuteSqlRawAsync(sql);
    }

    private static async Task<string?> ScalarAsync(EncryptedDbFixture fixture, string sql)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
#pragma warning disable CA2100 // testo fisso delle prove
        command.CommandText = sql;
#pragma warning restore CA2100
        return Convert.ToString(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Il cifrario vero, con qualcuno che guarda.</summary>
    private sealed class WatchedCipher : IBackupCipher
    {
        private readonly AesGcmBackupCipher _inner = new(FakeKeyAsync);
        public Action? BeforeEncrypt { get; init; }
        public Action<Stream>? AfterDecrypt { get; init; }

        public Task EncryptAsync(Stream input, Stream output, string passphrase, CancellationToken ct = default)
        {
            BeforeEncrypt?.Invoke();
            return _inner.EncryptAsync(input, output, passphrase, ct);
        }

        // Il backup della prova è scritto con la chiave vera: si legge con quella.
        public async Task DecryptAsync(Stream input, Stream output, string passphrase, CancellationToken ct = default)
        {
            await new AesGcmBackupCipher().DecryptAsync(input, output, passphrase, ct);
            AfterDecrypt?.Invoke(output);
        }
    }

    private sealed class WatchedKeys(IDbKeyProvider inner, Action asked) : IDbKeyProvider
    {
        public string ProviderId => inner.ProviderId;
        public ValueTask<KeyMaterial> GetKeyAsync(CancellationToken ct = default)
        {
            asked();
            return inner.GetKeyAsync(ct);
        }
    }

    private sealed class WatchedPlugins(Action asked) : IPluginManager
    {
        public Task EnableAsync(PluginManifest manifest, CancellationToken ct = default) => Task.CompletedTask;
        public Task DisableAsync(string pluginId, CancellationToken ct = default) => Task.CompletedTask;
        public IReadOnlyCollection<string> ListEnabled() => [];
        public IReadOnlyList<PluginManifest> ListActivatedManifests()
        {
            asked();
            return [];
        }
    }

    private sealed class FailingBackups(Exception failure) : IBackupService
    {
        public Task<BackupResult> CreateAsync(string destinationPath, string passphrase, BackupOptions options, CancellationToken ct = default) =>
            Task.FromException<BackupResult>(failure);
    }
}
