using System.Globalization;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Errors;
using Recordum.Data.Interceptors;
using Recordum.Data.Maintenance;
using Recordum.Data.Security;
using Recordum.Data.Tests.Fixtures;
using Recordum.Data.Tests.Backup;
using Recordum.Data.Tests.Security;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Maintenance;

/// <summary>L'aggiornamento lavora su una copia e tiene il database di prima. Si parte da uno vero di schema 2.19.</summary>
[Collection(SqlCipherPoolCollection.Name)]
public sealed class DatabaseUpdaterTests : IDisposable
{
    private const string Latest = "3.0";
    private const string FirstHabit = "SELECT name FROM habit_nodes ORDER BY id LIMIT 1";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"recordum-update-{Guid.NewGuid():N}");
    private readonly EncryptedDbFixture.TestBackupPaths _paths;
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 24, 17, 30, 0, TimeSpan.Zero));
    private readonly EncryptedDbFixture.EncryptedDbContextFactory _factory;

    /// <summary>Un database di oggi: per l'app che queste prove fanno girare, che ha due passi in più, è di una versione fa.</summary>
    private static readonly Lazy<Task<byte[]>> OldDatabase = new(async () =>
    {
        var fixture = await EncryptedDbFixture.SeedAsync(new EncryptedDbFixture.FixedKeyProvider(CipherFixture.Key));
        await RecbakReferenceSeed.WriteAsync(fixture);
        var bytes = Bytes(fixture.Options.DatabasePath);
        await fixture.DisposeAsync();
        return bytes;
    });

    public DatabaseUpdaterTests()
    {
        string In(string name) => Path.Combine(_root, name);
        _paths = new(In("recordum.db"), In("db.key"), In("db.salt"), In("attachments"), In("backups"), In("autobackup.key"), In("tmp"));
        Directory.CreateDirectory(_paths.BackupsDirectory);
        _factory = new(_paths.DatabasePath, new EncryptedDbFixture.FixedKeyProvider(CipherFixture.Key),
            new TimestampInterceptor(_clock, new FakePluginContext(), new FakeDeviceIdentity()),
            new HabitConfigHistoryInterceptor(_clock, NullLogger<HabitConfigHistoryInterceptor>.Instance), new DatabaseGate(),
            new SyncConnectionInterceptor(_clock), b => b.UseMigrationsAhead());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { /* best effort */ }
    }

    [Fact]
    public async Task An_old_database_is_updated_and_the_one_from_before_stays()
    {
        await UseOldDatabaseAsync();
        var before = Bytes(_paths.DatabasePath);
        (await Updater().IsNeededAsync()).Should().BeTrue();

        await Updater().RunAsync();

        StepsDone(_paths.DatabasePath).Should().Be("2");
        var kept = Directory.GetFiles(_paths.BackupsDirectory).Should().ContainSingle().Subject;
        Path.GetFileName(kept).Should().Be("pre-update-20261224-173000-schema-3.0.db");
        Bytes(kept).Should().Equal(before, "è il database di prima, non uno simile");
        Read(kept, "SELECT value FROM app_settings WHERE key = 'schema_version'").Should().Be("3.0", "si apre con la stessa chiave");
        Read(kept, "SELECT count(*) FROM completions").Should().Be(Read(_paths.DatabasePath, "SELECT count(*) FROM completions")).And.NotBe("0");
        WorkingFiles().Should().BeEmpty();
        (await Updater().IsNeededAsync()).Should().BeFalse();
    }

    /// <summary>Ogni avvio passa di qui. Un <c>MigrateAsync</c> a vuoto scrive e toglie il lucchetto: il file cambierebbe.</summary>
    [Fact]
    public async Task With_nothing_to_update_the_file_is_not_written()
    {
        await UseOldDatabaseAsync();
        await Updater().RunAsync();
        var before = Bytes(_paths.DatabasePath);
        var files = AllFiles();

        await Updater(room: 0).RunAsync();

        Bytes(_paths.DatabasePath).Should().Equal(before);
        AllFiles().Should().Equal(files);
    }

    [Fact]
    public async Task A_new_database_is_created_whole_and_there_is_nothing_to_keep()
    {
        var plain = Path.Combine(_root, "plain", "recordum.db");
        Directory.CreateDirectory(Path.GetDirectoryName(plain)!);
        if (!OperatingSystem.IsWindows()) File.Create(plain).Dispose();   // come fa l'app su Unix, prima di EF
        await using (var db = await _factory.CreateDbContextAsync())
        {
            db.Database.SetConnectionString($"Data Source={plain}");
            await db.Database.MigrateAsync();
        }
        (await Updater().IsNeededAsync()).Should().BeFalse("chi apre l'app la prima volta non sta aggiornando niente");

        await Updater().RunAsync();

        Read(_paths.DatabasePath, "SELECT value FROM app_settings WHERE key = 'schema_version'").Should().Be(Latest);
        StepsDone(_paths.DatabasePath).Should().Be("2");
        Read(_paths.DatabasePath, "PRAGMA journal_mode").Should().Be(Read(plain, "PRAGMA journal_mode"), "il modo di scrittura resta quello di EF");
        Directory.GetFiles(_paths.BackupsDirectory).Should().BeEmpty();
        WorkingFiles().Should().BeEmpty();
        if (!OperatingSystem.IsWindows())
            File.GetUnixFileMode(_paths.DatabasePath).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Fact]
    public async Task An_update_that_fails_halfway_leaves_the_database_as_it_was()
    {
        await UseOldDatabaseAsync();
        Write(_paths.DatabasePath, $"CREATE TABLE {MigrationAhead.SecondTable} (x INTEGER)");   // la crea anche il secondo passo, dopo che il primo è già riuscito
        var before = Bytes(_paths.DatabasePath);

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var failure = (await Updater().Invoking(u => u.RunAsync()).Should().ThrowAsync<DatabaseUpdateException>()).Which;

            failure.NoSpace.Should().BeFalse();
            failure.InnerException.Should().BeOfType<SqliteException>().Which.Message.Should().Contain(MigrationAhead.SecondTable);
            Bytes(_paths.DatabasePath).Should().Equal(before, "tentativo {0}", attempt);
            WorkingFiles().Should().BeEmpty();
            Directory.GetFiles(_paths.BackupsDirectory).Should().BeEmpty();
        }
    }

    /// <summary>La copia aggiornata si riapre prima di fidarsene: un file rovinato non deve prendere il posto dei dati.</summary>
    [Fact]
    public async Task A_copy_that_does_not_open_again_never_replaces_the_database()
    {
        await UseOldDatabaseAsync();
        var before = Bytes(_paths.DatabasePath);

        await Updater(opening: step =>
        {
            if (step == Reopening) File.WriteAllBytes(WorkingFiles().Should().ContainSingle().Subject, new byte[before.Length]);
        }).Invoking(u => u.RunAsync()).Should().ThrowAsync<DatabaseUpdateException>();

        Bytes(_paths.DatabasePath).Should().Equal(before);
        WorkingFiles().Should().BeEmpty();
        Directory.GetFiles(_paths.BackupsDirectory).Should().BeEmpty();
    }

    /// <summary>Su Windows un antivirus o un programma di copie può tenere aperto il file proprio allo scambio. Chi riapre l'app più volte non
    /// deve ritrovarsi una copia intera del database per ogni tentativo. Altrove il rinomina riesce comunque.</summary>
    [Fact]
    [Trait("Category", "WindowsOnly")]
    public async Task While_another_program_holds_the_database_every_attempt_leaves_things_as_they_were()
    {
        await UseOldDatabaseAsync();
        var before = Bytes(_paths.DatabasePath);

        using (new FileStream(_paths.DatabasePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                await Updater().Invoking(u => u.RunAsync()).Should().ThrowAsync<DatabaseUpdateException>();
                _clock.Set(_clock.UtcNow.AddMinutes(1));
            }
        }

        Bytes(_paths.DatabasePath).Should().Equal(before);
        WorkingFiles().Should().BeEmpty();
        Directory.GetFiles(_paths.BackupsDirectory).Should().BeEmpty("l'aggiornamento non c'è stato: la copia sarebbe un doppione");

        await Updater().RunAsync();   // chiuso l'altro programma, riesce
        Directory.GetFiles(_paths.BackupsDirectory).Should().ContainSingle();
    }

    [Fact]
    public async Task An_update_interrupted_before_starts_over_and_its_files_go_away()
    {
        await UseOldDatabaseAsync();
        await File.WriteAllTextAsync(Path.Combine(_root, ".update-new-dead.db"), "a metà");
        await File.WriteAllTextAsync(Path.Combine(_root, ".update-new-dead.db-journal"), "a metà");

        await Updater().RunAsync();

        Read(_paths.DatabasePath, "SELECT value FROM app_settings WHERE key = 'schema_version'").Should().Be(Latest);
        StepsDone(_paths.DatabasePath).Should().Be("2");
        WorkingFiles().Should().BeEmpty();
    }

    /// <summary>Lo spazio bastava, e un altro programma se l'è preso. Una cifra qui sarebbe falsa: quella controllata prima c'era.</summary>
    [Theory]
    [InlineData("sqlite")]
    [InlineData("windows")]
    public async Task When_the_disk_fills_up_halfway_the_error_says_so_without_a_number(string from)
    {
        await UseOldDatabaseAsync();
        var before = Bytes(_paths.DatabasePath);
        Exception full = from == "sqlite"
            ? new SqliteException("database or disk is full", 13)
            : new IOException("There is not enough space on the disk.", unchecked((int)0x80070070));

        var failure = (await Updater(opening: step => { if (step == Migrating) throw full; })
            .Invoking(u => u.RunAsync()).Should().ThrowAsync<DatabaseUpdateException>()).Which;

        failure.NoSpace.Should().BeTrue();
        failure.BytesNeeded.Should().BeNull();
        failure.InnerException.Should().BeSameAs(full);
        Bytes(_paths.DatabasePath).Should().Equal(before);
        WorkingFiles().Should().BeEmpty();
    }

    /// <summary>Al primo avvio non ci sono dati da rassicurare: l'errore resta quello vero, e l'avvio dopo ricomincia da capo.</summary>
    [Fact]
    public async Task A_first_start_that_fails_leaves_nothing_behind()
    {
        await Updater(opening: step => { if (step == Migrating) throw new InvalidOperationException("guasto"); })
            .Invoking(u => u.RunAsync()).Should().ThrowAsync<InvalidOperationException>().WithMessage("guasto");

        AllFiles().Should().BeEmpty();

        await Updater().RunAsync();
        Read(_paths.DatabasePath, "SELECT value FROM app_settings WHERE key = 'schema_version'").Should().Be(Latest);
        StepsDone(_paths.DatabasePath).Should().Be("2");
    }

    /// <summary>Un file di lavoro che allora non si poteva cancellare (su Windows lo teneva un altro programma) è grande quanto i dati.</summary>
    [Fact]
    public async Task What_an_update_could_not_delete_goes_away_even_if_there_is_nothing_to_update()
    {
        await UseOldDatabaseAsync();
        await Updater().RunAsync();
        await File.WriteAllTextAsync(Path.Combine(_root, ".update-new-dead.db"), "rimasto");

        await Updater().RunAsync();

        WorkingFiles().Should().BeEmpty();
    }

    [Fact]
    public async Task Without_room_nothing_is_touched_and_the_error_says_how_much_is_needed()
    {
        await UseOldDatabaseAsync();
        var before = Bytes(_paths.DatabasePath);
        var files = AllFiles();

        var failure = (await Updater(room: 3 * before.Length - 1).Invoking(u => u.RunAsync()).Should().ThrowAsync<DatabaseUpdateException>()).Which;

        failure.NoSpace.Should().BeTrue();
        failure.BytesNeeded.Should().Be(3 * before.Length);
        Bytes(_paths.DatabasePath).Should().Equal(before);
        AllFiles().Should().Equal(files);

        await Updater(room: 3 * before.Length).RunAsync();   // il primo valore che basta
        (await Updater().IsNeededAsync()).Should().BeFalse();
    }

    [Theory]
    [InlineData(2026)]
    [InlineData(2020)]   // orologio tornato indietro: la copia appena fatta sembra la più vecchia, e resta
    public async Task The_last_two_copies_stay_and_nothing_else_is_deleted(int year)
    {
        _clock.Set(new DateTimeOffset(year, 12, 24, 17, 30, 0, TimeSpan.Zero));
        await UseOldDatabaseAsync();
        string[] others = ["pre-restore-20250101-000000.recbak", "auto-20250101-000000.recbak", "mio.recbak", "pre-update-appunti.txt"];
        foreach (var name in (string[])["pre-update-20260101-000000-schema-2.9.db", "pre-update-20260601-000000-schema-2.10.db", .. others])
            await File.WriteAllTextAsync(Path.Combine(_paths.BackupsDirectory, name), name);

        await Updater().RunAsync();

        Directory.GetFiles(_paths.BackupsDirectory).Select(Path.GetFileName).Should().BeEquivalentTo(
            [$"pre-update-{year}1224-173000-schema-3.0.db", "pre-update-20260601-000000-schema-2.10.db", .. others]);
    }

    /// <summary>Un processo morto lascia accanto al database un pezzo che ne fa parte: una scrittura da annullare (<c>-journal</c>) o una
    /// già confermata (<c>-wal</c>, su Windows). La copia fatta col solo file deve essere intera lo stesso.</summary>
    [Theory]
    [InlineData("delete")]
    [InlineData("wal")]
    public async Task What_a_dead_process_left_beside_the_database_is_settled_before_copying(string mode)
    {
        var source = Path.Combine(_root, "source.db");
        await File.WriteAllBytesAsync(source, await OldDatabase.Value);
        var original = Read(source, FirstHabit);
        using (var conn = Open(source))
        {
            Run(conn, $"PRAGMA journal_mode = {mode}; PRAGMA wal_autocheckpoint = 0; PRAGMA cache_size = 1;");
            if (mode == "delete") Run(conn, "BEGIN IMMEDIATE");
            Run(conn, "UPDATE habit_nodes SET name = 'CAMBIATA'");
            Run(conn, "CREATE TABLE spill_filler (x BLOB)");
            for (var i = 0; i < 20; i++) Run(conn, "INSERT INTO spill_filler VALUES (randomblob(8000))");
            var side = mode == "delete" ? "-journal" : "-wal";
            CopyShared(source, _paths.DatabasePath);
            CopyShared(source + side, _paths.DatabasePath + side);
            new FileInfo(_paths.DatabasePath + side).Length.Should().BeGreaterThan(0, "senza, la prova non dice niente");
            if (mode == "delete") Run(conn, "ROLLBACK");
        }
        var expected = mode == "delete" ? original : "CAMBIATA";

        var noRoom = (await Updater(room: 0).Invoking(u => u.RunAsync()).Should().ThrowAsync<DatabaseUpdateException>()).Which;
        noRoom.BytesNeeded.Should().Be(3 * Bytes(_paths.DatabasePath).Length, "lo spazio si conta sul database intero, col suo -wal");

        await Updater().RunAsync();

        var kept = Directory.GetFiles(_paths.BackupsDirectory).Should().ContainSingle().Subject;
        foreach (var path in new[] { kept, _paths.DatabasePath })
        {
            Read(path, "PRAGMA integrity_check").Should().Be("ok");
            Read(path, FirstHabit).Should().Be(expected);
        }
    }

    /// <summary>Non dovrebbe succedere. Ma preso per un database nuovo verrebbe rifatto da capo, e i dati andrebbero persi senza una copia.</summary>
    [Fact]
    public async Task A_database_with_data_but_no_history_is_never_taken_for_a_new_one()
    {
        await UseOldDatabaseAsync();
        Write(_paths.DatabasePath, "DROP TABLE \"__EFMigrationsHistory\"");
        var before = Bytes(_paths.DatabasePath);

        (await Updater().IsNeededAsync()).Should().BeTrue();
        await Updater().Invoking(u => u.RunAsync()).Should().ThrowAsync<DatabaseUpdateException>();

        Bytes(_paths.DatabasePath).Should().Equal(before);
        WorkingFiles().Should().BeEmpty();
    }

    [Fact]
    public async Task A_database_with_tables_and_no_app_settings_is_not_taken_for_new_and_fails_cleanly()
    {
        Write(_paths.DatabasePath, "CREATE TABLE habit_nodes (id TEXT PRIMARY KEY)");
        var before = Bytes(_paths.DatabasePath);

        (await Updater().IsNeededAsync()).Should().BeTrue("all'avvio non deve esplodere con SqliteException prima di RunAsync");
        (await Updater().Invoking(u => u.RunAsync()).Should().ThrowAsync<DatabaseUpdateException>()).Which.IsTrial.Should().BeFalse("non si sa di che versione sia");

        Bytes(_paths.DatabasePath).Should().Equal(before);
        WorkingFiles().Should().BeEmpty();
    }

    /// <summary>Le versioni di prima creavano il database sul posto: un primo avvio interrotto lasciava le sole tabelle di EF.</summary>
    [Fact]
    public async Task A_first_start_interrupted_in_an_older_version_starts_over()
    {
        Write(_paths.DatabasePath, "CREATE TABLE \"__EFMigrationsLock\" (\"Id\" INTEGER PRIMARY KEY, \"Timestamp\" TEXT NOT NULL)");
        (await Updater().IsNeededAsync()).Should().BeFalse();

        await Updater().RunAsync();

        Read(_paths.DatabasePath, "SELECT value FROM app_settings WHERE key = 'schema_version'").Should().Be(Latest);
        StepsDone(_paths.DatabasePath).Should().Be("2");
        Directory.GetFiles(_paths.BackupsDirectory).Should().BeEmpty();
    }

    /// <summary>DSK-159. Con due versioni sulla stessa cartella, quella vecchia scriverebbe senza conoscere ciò che è cambiato. La storia delle
    /// migrazioni di una versione futura può averne una in più, averle rifatte da capo, o non averne più nessuna.</summary>
    [Theory]
    [InlineData("3.100", false, true)]
    [InlineData("99.0", false, true)]
    [InlineData("99.0", true, true)]
    [InlineData("3.100", false, false)]
    [InlineData("99.0", true, false)]
    public async Task Data_from_a_newer_version_are_refused_and_not_touched(string schema, bool dropHistory, bool addFutureStep)
    {
        await UseOldDatabaseAsync();
        await Updater().RunAsync();
        if (dropHistory) Write(_paths.DatabasePath, "DELETE FROM \"__EFMigrationsHistory\"");
        if (addFutureStep) Write(_paths.DatabasePath, "INSERT INTO \"__EFMigrationsHistory\" VALUES ('29991231000000_Future', '99.0.0')");
        Write(_paths.DatabasePath, $"UPDATE app_settings SET value = '{schema}' WHERE key = 'schema_version'");
        var before = Bytes(_paths.DatabasePath);
        var files = AllFiles();

        (await Updater().Invoking(u => u.IsNeededAsync()).Should().ThrowAsync<DatabaseUpdateException>("l'avvio lo chiede per primo"))
            .Which.IsNewer.Should().BeTrue();
        (await Updater().Invoking(u => u.RunAsync()).Should().ThrowAsync<DatabaseUpdateException>()).Which.IsNewer.Should().BeTrue();

        Bytes(_paths.DatabasePath).Should().Equal(before);
        AllFiles().Should().Equal(files);
    }

    /// <summary>Un archivio 2.x non si aggiorna: l'app è cambiata troppo, e chi l'ha provata prima della 1.0 riparte da uno vuoto. Il file vero, fatto allora, non si
    /// tocca: è di chi l'ha scritto.</summary>
    [Fact]
    public async Task An_archive_of_a_trial_version_is_refused_and_not_touched()
    {
        File.Copy(CipherFixture.Path(CipherFixture.Clean), _paths.DatabasePath);
        await RefusedAsTrialAsync("2.19");
    }

    /// <summary>Conta quello che i dati dicono di essere, non i passi che ci sono: con la storia completa si passava oltre.</summary>
    [Theory]
    [InlineData("2.23")]
    [InlineData("1.0")]
    public async Task What_says_to_be_of_a_trial_version_is_refused_even_if_no_step_is_missing(string schema)
    {
        await UseOldDatabaseAsync();
        await Updater().RunAsync();
        Directory.Delete(_paths.BackupsDirectory, recursive: true);
        Write(_paths.DatabasePath, $"UPDATE app_settings SET value = '{schema}' WHERE key = 'schema_version'");
        await RefusedAsTrialAsync(schema);
    }

    private async Task RefusedAsTrialAsync(string schema)
    {
        var before = Bytes(_paths.DatabasePath);
        var files = AllFiles();

        var asked = (await Updater().Invoking(u => u.IsNeededAsync()).Should().ThrowAsync<DatabaseUpdateException>("l'avvio lo chiede per primo")).Which;
        var run = (await Updater().Invoking(u => u.RunAsync()).Should().ThrowAsync<DatabaseUpdateException>()).Which;

        (asked.IsTrial, asked.IsNewer, run.IsTrial, run.IsNewer).Should().Be((true, false, true, false));
        asked.Schema.Should().Be(schema, "finisce nel nome della cartella in cui si mette da parte");
        Bytes(_paths.DatabasePath).Should().Equal(before);
        AllFiles().Should().Equal(files);
    }

    /// <summary>Decide lo schema che i dati dichiarano: una migrazione che ha cambiato nome per strada non chiude fuori nessuno.</summary>
    [Fact]
    public async Task A_step_this_version_does_not_know_is_not_enough_to_refuse_the_data()
    {
        await UseOldDatabaseAsync();
        Write(_paths.DatabasePath, "INSERT INTO \"__EFMigrationsHistory\" VALUES ('20260101000000_Renamed', '10.0.0')");

        await Updater().RunAsync();
        await Updater().RunAsync();

        Read(_paths.DatabasePath, "SELECT value FROM app_settings WHERE key = 'schema_version'").Should().Be(Latest);
        StepsDone(_paths.DatabasePath).Should().Be("2");
    }

    /// <summary>Un backup ripristinato può venire da chiunque, e lo schema che dichiara finisce nel nome della copia.</summary>
    [Fact]
    public async Task The_name_of_the_copy_cannot_lead_outside_the_backups_folder()
    {
        await UseOldDatabaseAsync();
        Write(_paths.DatabasePath, "UPDATE app_settings SET value = '../../fuori\\3.0' WHERE key = 'schema_version'");

        await Updater().RunAsync();

        Path.GetFileName(Directory.GetFiles(_paths.BackupsDirectory).Should().ContainSingle().Subject)
            .Should().Be("pre-update-20261224-173000-schema-....3.0.db");
    }

    private DatabaseUpdater Updater(long? room = null, Action<int>? opening = null) => new(
        opening is null ? _factory : new HookedFactory(_factory, opening), _paths, _clock, NullLogger<DatabaseUpdater>.Instance,
        room is { } bytes ? _ => bytes : null);

    private async Task UseOldDatabaseAsync() => await File.WriteAllBytesAsync(_paths.DatabasePath, await OldDatabase.Value);

    /// <summary>Con le connessioni chiuse: su Windows il pool tiene il file occupato.</summary>
    private static byte[] Bytes(string path)
    {
        SqliteConnection.ClearAllPools();
        return File.ReadAllBytes(path);
    }

    /// <summary>Quanti dei due passi di domani sono arrivati fino in fondo.</summary>
    private static string? StepsDone(string path) =>
        Read(path, $"SELECT count(*) FROM sqlite_master WHERE name IN ('{MigrationAhead.FirstTable}', '{MigrationAhead.SecondTable}')");

    private string[] WorkingFiles() => Directory.GetFiles(_root, ".update-new-*");

    private string[] AllFiles() => [.. Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    private static SqliteConnection Open(string path)
    {
        using var key = new KeyMaterial(CipherFixture.Key);
        var connection = SqlCipherConnectionFactory.Open(path, key);
        SyncConnectionInterceptor.Register(connection, new FakeClock());   // un database già usato ha i trigger di «Unisci», che le chiamano
        return connection;
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // SQL delle prove, tutto scritto qui
        command.CommandText = sql;
#pragma warning restore CA2100
        command.ExecuteNonQuery();
    }

    private static void Write(string path, string sql)
    {
        using (var connection = Open(path)) Run(connection, sql);
        SqliteConnection.ClearAllPools();
    }

    private static string? Read(string path, string sql)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // SQL delle prove, tutto scritto qui
        command.CommandText = sql;
#pragma warning restore CA2100
        return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    // I contesti che un aggiornamento apre, in ordine: il primo guarda che cosa manca.
    private const int Migrating = 2;
    private const int Reopening = 3;

    private sealed class HookedFactory(IDbContextFactory<RecordumDbContext> inner, Action<int> opening) : IDbContextFactory<RecordumDbContext>
    {
        private int _created;

        public RecordumDbContext CreateDbContext()
        {
            opening(++_created);
            return inner.CreateDbContext();
        }
    }

    private static void CopyShared(string from, string to)
    {
        using var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var target = File.Create(to);
        source.CopyTo(target);
    }
}
