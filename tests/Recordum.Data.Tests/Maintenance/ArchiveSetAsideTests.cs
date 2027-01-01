using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Core.Errors;
using Recordum.Data.Interceptors;
using Recordum.Data.Maintenance;
using Recordum.Data.Security;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.Data.Tests.Security;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Maintenance;

/// <summary>Chi ha provato Recordum prima della 1.0 mette da parte l'archivio vecchio e ricomincia: non si perde niente, nemmeno se il processo muore in mezzo.
/// Passphrase, salt e database veri.</summary>
[Collection(SqlCipherPoolCollection.Name)]
public sealed class ArchiveSetAsideTests : IDisposable
{
    private const string Passphrase = "correct horse battery staple";
    private const string FolderName = "archivio-2.23-2027-01-01-173000";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"recordum-aside-{Guid.NewGuid():N}");
    private readonly EncryptedDbFixture.TestBackupPaths _paths;
    private readonly FakeClock _clock = new(new DateTimeOffset(2027, 1, 1, 17, 30, 0, TimeSpan.Zero));

    public ArchiveSetAsideTests()
    {
        _paths = PathsIn(_root);
        Directory.CreateDirectory(_paths.AttachmentsDirectory);
        Directory.CreateDirectory(_paths.BackupsDirectory);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { /* best effort */ }
    }

    [Fact]
    public async Task The_folder_opens_by_itself_with_the_same_passphrase_and_the_new_archive_starts_empty()
    {
        var key = await CreateArchiveAsync();
        var photo = AddPhoto();

        var folder = await SetAside().RunAsync("2.23");
        await StartAsync(key);

        folder.Should().Be(Path.Combine(_paths.BackupsDirectory, FolderName));
        (await HabitsAsync(_paths, key)).Should().BeEmpty("si ricomincia da capo");
        var aside = PathsIn(folder);
        var opened = await Unlock(aside).UnlockAsync(Unlock(aside).DetectState(), Passphrase, RememberChoice.LeaveAsIs);
        opened.Outcome.Should().Be(UnlockOutcome.Unlocked);
        (await HabitsAsync(aside, opened.Provider!)).Should().Equal("Corsa");
        (await File.ReadAllTextAsync(Path.Combine(folder, "attachments", photo))).Should().Be("foto");
    }

    /// <summary>Cambiare la passphrase del nuovo archivio riscrive il suo salt: quello vecchio deve avere il proprio.</summary>
    [Fact]
    public async Task What_opens_the_old_archive_is_copied_and_not_shared()
    {
        await CreateArchiveAsync();
        await File.WriteAllTextAsync(_paths.KeyFilePath, "chiave del sistema");
        var salt = await File.ReadAllBytesAsync(_paths.SaltFilePath);

        var folder = await SetAside().RunAsync("2.23");

        (await File.ReadAllBytesAsync(_paths.SaltFilePath)).Should().Equal(salt, "l'archivio nuovo usa la stessa passphrase");
        await File.WriteAllTextAsync(_paths.SaltFilePath, "un altro");
        File.Delete(_paths.KeyFilePath);
        (await File.ReadAllBytesAsync(Path.Combine(folder, "db.salt"))).Should().Equal(salt);
        (await File.ReadAllTextAsync(Path.Combine(folder, "db.key"))).Should().Be("chiave del sistema");
    }

    /// <summary>All'avvio una foto su file senza la sua riga si cancella: con un archivio vuoto, tutte. Per questo se ne va la cartella intera.</summary>
    [Fact]
    public async Task A_photo_still_on_a_file_survives_the_next_two_starts()
    {
        var key = await CreateArchiveAsync();
        var photo = AddPhoto();

        var folder = await SetAside().RunAsync("2.23");
        for (var start = 0; start < 2; start++) await StartAsync(key);

        File.Exists(Path.Combine(folder, "attachments", photo)).Should().BeTrue();
        Directory.Exists(_paths.AttachmentsDirectory).Should().BeTrue("il nuovo archivio ha la sua cartella");
        Directory.EnumerateFileSystemEntries(_paths.AttachmentsDirectory).Should().BeEmpty();
    }

    /// <summary>Ucciso dopo un passaggio qualunque: o l'archivio è ancora al suo posto e si rifà la domanda, o è tutto nella cartella. Mai mezzo e mezzo, e mai due
    /// cartelle.</summary>
    [Theory]
    [InlineData(ArchiveSetAside.Stage.Folder)]
    [InlineData(ArchiveSetAside.Stage.Keys)]
    [InlineData(ArchiveSetAside.Stage.Photos)]
    [InlineData(ArchiveSetAside.Stage.Database)]
    public async Task Killed_after_any_step_nothing_is_lost_and_nothing_is_split(ArchiveSetAside.Stage killedAfter)
    {
        var key = await CreateArchiveAsync();
        var photo = AddPhoto();
        await SetAside(after: step => { if (step == killedAfter) throw new InvalidOperationException("ucciso"); })
            .Invoking(s => s.RunAsync("2.23")).Should().ThrowAsync<InvalidOperationException>();
        _clock.Set(_clock.UtcNow.AddMinutes(5));

        string? later = null;
        if (File.Exists(_paths.DatabasePath))
        {
            (await HabitsAsync(_paths, key)).Should().Equal("Corsa");
            // Fra i due tentativi l'app di prima, riaperta, può aver aggiunto una foto.
            Directory.CreateDirectory(_paths.AttachmentsDirectory);
            later = AddPhoto();
            await SetAside().RunAsync("2.23");
        }

        (later is null).Should().Be(killedAfter == ArchiveSetAside.Stage.Database, "il database se ne va per ultimo");
        var folder = Directory.GetDirectories(_paths.BackupsDirectory).Should().ContainSingle().Subject;
        (await HabitsAsync(PathsIn(folder), key)).Should().Equal("Corsa");
        foreach (var name in new[] { photo, later }.OfType<string>())
            File.Exists(Path.Combine(folder, "attachments", name)).Should().BeTrue();
        File.Exists(Path.Combine(folder, "db.salt")).Should().BeTrue();
    }

    /// <summary>Un'app morta su Windows lascia nel <c>-wal</c> scritture già confermate: fanno parte dell'archivio.</summary>
    [Fact]
    public async Task What_was_still_in_the_wal_goes_with_the_database()
    {
        var key = await CreateArchiveAsync();
        var copy = Path.Combine(_root, "copy.db");
        File.Copy(_paths.DatabasePath, copy);
        using (var material = await key.GetKeyAsync())
        using (var connection = SqlCipherConnectionFactory.Open(copy, material))
        {
            SyncConnectionInterceptor.Register(connection, _clock);
            Run(connection, "PRAGMA journal_mode = wal; PRAGMA wal_autocheckpoint = 0;");
            Run(connection, "UPDATE habit_nodes SET name = 'CAMBIATA'");
            CopyShared(copy, _paths.DatabasePath);
            CopyShared(copy + "-wal", _paths.DatabasePath + "-wal");
        }
        new FileInfo(_paths.DatabasePath + "-wal").Length.Should().BeGreaterThan(0, "senza, la prova non dice niente");

        await Updater(key).Invoking(u => u.IsNeededAsync()).Should().ThrowAsync<DatabaseUpdateException>("è la lettura che l'avvio fa prima di chiedere");
        var folder = await SetAside().RunAsync("2.23");

        (await HabitsAsync(PathsIn(folder), key)).Should().Equal("CAMBIATA");
        File.Exists(_paths.DatabasePath + "-wal").Should().BeFalse("accanto all'archivio nuovo sarebbe di un altro");
    }

    [Fact]
    public async Task While_something_still_holds_the_database_nothing_moves()
    {
        await CreateArchiveAsync();
        AddPhoto();
        await File.WriteAllTextAsync(_paths.DatabasePath + "-journal", "una scrittura a metà");
        var files = AllFiles();

        await SetAside().Invoking(s => s.RunAsync("2.23")).Should().ThrowAsync<IOException>();

        AllFiles().Should().Equal(files);
    }

    [Fact]
    public async Task Nothing_that_cleans_the_backups_folder_touches_it()
    {
        var key = await CreateArchiveAsync();
        AddPhoto();
        var folder = await SetAside().RunAsync("2.23");
        var before = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
        before.Should().HaveCountGreaterThan(2);
        await StartAsync(key);

        foreach (var day in new[] { "20200101", "20200102", "20200103" })
            await File.WriteAllTextAsync(Path.Combine(_paths.BackupsDirectory, $"pre-update-{day}-000000-schema-3.0.db"), "vecchia");
        _clock.Set(_clock.UtcNow.AddYears(2));
        PreRestoreSnapshots.ListAndPrune(_paths.BackupsDirectory, _clock.UtcNow.UtcDateTime);
        await Updater(key, b => b.UseMigrationsAhead()).RunAsync();

        Directory.GetFiles(_paths.BackupsDirectory, "pre-update-*.db").Should().HaveCount(2, "la pulizia ha girato davvero");
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Should().Equal(before);
    }

    /// <summary>Lo schema viene dal database, che può essere stato ripristinato da un file altrui.</summary>
    [Theory]
    [InlineData("2.0/../../fuori", "archivio-2.0....-2027-01-01-173000")]
    [InlineData("2.23", FolderName)]
    public async Task The_name_of_the_folder_cannot_lead_elsewhere(string schema, string name)
    {
        await CreateArchiveAsync();

        (await SetAside().RunAsync(schema)).Should().Be(Path.Combine(_paths.BackupsDirectory, name));
    }

    [Fact]
    public async Task A_second_archive_gets_a_folder_of_its_own()
    {
        await CreateArchiveAsync();
        var first = await SetAside().RunAsync("2.23");
        File.Delete(_paths.SaltFilePath);
        await CreateArchiveAsync();

        var second = await SetAside().RunAsync("2.23");   // nello stesso secondo

        second.Should().NotBe(first);
        File.Exists(Path.Combine(first, "recordum.db")).Should().BeTrue();
        File.Exists(Path.Combine(second, "recordum.db")).Should().BeTrue();
    }

    [Fact]
    public async Task On_unix_the_folder_is_only_of_its_owner()
    {
        if (OperatingSystem.IsWindows()) return;
        await CreateArchiveAsync();
        AddPhoto();

        var folder = await SetAside().RunAsync("2.23");

        const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        File.GetUnixFileMode(folder).Should().Be(ownerOnly);
        File.GetUnixFileMode(_paths.AttachmentsDirectory).Should().Be(ownerOnly);
    }

    private ArchiveSetAside SetAside(Action<ArchiveSetAside.Stage>? after = null) => new(_paths, _clock, NullLogger<ArchiveSetAside>.Instance, after);

    private static EncryptedDbFixture.TestBackupPaths PathsIn(string folder)
    {
        string In(string name) => Path.Combine(folder, name);
        return new(In("recordum.db"), In("db.key"), In("db.salt"), In("attachments"), In("backups"), In("autobackup.key"), In("tmp"));
    }

    private static DbUnlockService Unlock(IDbStoragePaths paths) => new(paths, platformKeyFactory: null, new NullSecretStore());

    /// <summary>Un archivio con dentro un'abitudine, che dice di essere 2.23.</summary>
    private async Task<IDbKeyProvider> CreateArchiveAsync()
    {
        var created = await Unlock(_paths).UnlockAsync(DbUnlockState.NeedsCreation, Passphrase, RememberChoice.LeaveAsIs);
        var key = created.Provider!;
        await Updater(key).RunAsync();
        await using (var db = await Factory(_paths, key).CreateDbContextAsync())
        {
            HabitRecipe.Done("Corsa").AddTo(db);
            await db.SaveChangesAsync();
            await db.AppSettings.Where(s => s.Key == "schema_version").ExecuteUpdateAsync(s => s.SetProperty(x => x.Value, "2.23"));
        }
        SqliteConnection.ClearAllPools();
        return key;
    }

    /// <summary>Quello che l'avvio fa con questi file: crea il database se manca, e rimette in ordine le foto.</summary>
    private async Task StartAsync(IDbKeyProvider key)
    {
        await Updater(key).RunAsync();
        await new AttachmentFileImport(Factory(_paths, key), new SkiaPhotoImporter(new AppSettingService(Factory(_paths, key), _clock, NullLogger<AppSettingService>.Instance)), _paths, NullLogger<AttachmentFileImport>.Instance).RunAsync(default);
    }

    private string AddPhoto()
    {
        var name = Path.Combine(Guid.NewGuid().ToString(), $"{Guid.NewGuid():N}.jpg");
        var path = Path.Combine(_paths.AttachmentsDirectory, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "foto");
        return name;
    }

    private DatabaseUpdater Updater(IDbKeyProvider key, Action<DbContextOptionsBuilder>? configure = null) =>
        new(Factory(_paths, key, configure), _paths, _clock, NullLogger<DatabaseUpdater>.Instance);

    private EncryptedDbFixture.EncryptedDbContextFactory Factory(IBackupStoragePaths paths, IDbKeyProvider key, Action<DbContextOptionsBuilder>? configure = null) =>
        new(paths.DatabasePath, key, new TimestampInterceptor(_clock, new FakePluginContext(), new FakeDeviceIdentity()),
            new HabitConfigHistoryInterceptor(_clock, NullLogger<HabitConfigHistoryInterceptor>.Instance), new DatabaseGate(), new SyncConnectionInterceptor(_clock), configure);

    private async Task<List<string>> HabitsAsync(IBackupStoragePaths paths, IDbKeyProvider key)
    {
        await using var db = await Factory(paths, key).CreateDbContextAsync();
        return await db.HabitNodes.Select(h => h.Name).ToListAsync();
    }

    private string[] AllFiles() => [.. Directory.GetFileSystemEntries(_root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // SQL delle prove, tutto scritto qui
        command.CommandText = sql;
#pragma warning restore CA2100
        command.ExecuteNonQuery();
    }

    private static void CopyShared(string from, string to)
    {
        using var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var target = File.Create(to);
        source.CopyTo(target);
    }
}
