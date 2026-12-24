using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Backup;
using Recordum.Data.Tests.Fixtures;
using Xunit.Abstractions;

namespace Recordum.Data.Tests.Backup;

/// <summary>
/// Backup and restore over 2 GiB with the real cipher. Needs ~10 GiB of free disk space and a few minutes, which is why
/// it does not run in CI.
/// </summary>
[Trait("Category", "Performance")]
[Collection("BackupEnvelope")]
public sealed class BackupPerformanceTests(ITestOutputHelper output)
{
    private const string Pass = "passphrase-1234567890";
    private const int BallastRows = 540;
    private const int BatchSize = 20;
    private const long MiB = 1024L * 1024;
    private const long GiB = 1024L * 1024 * 1024;
    private const long RowSize = 4 * MiB;

    [Fact]
    public async Task A_backup_over_2_GiB_goes_out_and_comes_back_in_little_memory()
    {
        await using var fixture = await EncryptedDbFixture.SeedAsync();
        await ExecuteAsync(fixture, "CREATE TABLE ballast(id INTEGER PRIMARY KEY, x BLOB NOT NULL)");
        for (var inserted = 0; inserted < BallastRows; inserted += BatchSize)
        {
            var count = Math.Min(BatchSize, BallastRows - inserted);
            await ExecuteAsync(fixture,
                $"WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {count}) INSERT INTO ballast(x) SELECT randomblob({RowSize}) FROM n");
        }

        var before = await DigestAsync(fixture);
        var file = Path.Combine(fixture.Options.BackupsDirectory, "over-2gib.recbak");

        var backup = await MeasureAsync(() =>
            fixture.NewBackupService().CreateAsync(file, Pass, new BackupOptions(BackupKind.Manual)));

        // Mutate one row instead of emptying the table: with SECURE_DELETE, deleting all rows rewrites the full 2.16 GiB.
        await ExecuteAsync(fixture, "UPDATE ballast SET x = zeroblob(10) WHERE id = 1");

        var restore = await MeasureAsync(() =>
            fixture.NewRestoreService().RestoreAsync(file, Pass, new RestoreOptions(SkipSafetySnapshot: true)));

        var after = await DigestAsync(fixture);

        var fileSize = new FileInfo(file).Length;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"File: {fileSize / (double)GiB:0.00} GiB ({fileSize:N0} B)"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Backup:  {backup.Seconds:0.0} s, SQLite peak {backup.Sqlite / (double)MiB:0.0} MiB, private delta {backup.Private / (double)MiB:0.0} MiB"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Restore: {restore.Seconds:0.0} s, SQLite peak {restore.Sqlite / (double)MiB:0.0} MiB, private delta {restore.Private / (double)MiB:0.0} MiB"));

        fileSize.Should().BeGreaterThan(2L * GiB);
        after.Should().Equal(before);
        backup.Sqlite.Should().BeLessThan(16 * MiB, "SQLite in un backup");
        restore.Sqlite.Should().BeLessThan(16 * MiB, "SQLite in un ripristino");
        backup.Private.Should().BeLessThan(400 * MiB, "memoria privata in un backup");
        restore.Private.Should().BeLessThan(400 * MiB, "memoria privata in un ripristino");
    }

    private static async Task<(long Sqlite, long Private, double Seconds)> MeasureAsync(Func<Task> action)
    {
        SqliteConnection.ClearAllPools();
        var sqliteStart = SQLitePCL.raw.sqlite3_memory_used();
        SQLitePCL.raw.sqlite3_memory_highwater(1);

        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var privateStart = process.PrivateMemorySize64;
        var privatePeak = privateStart;

        using var cts = new CancellationTokenSource();
        var sampler = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                try { await Task.Delay(50, cts.Token); }
                catch (OperationCanceledException) { break; }
                process.Refresh();
                var current = process.PrivateMemorySize64;
                if (current > privatePeak) privatePeak = current;
            }
        });

        var watch = Stopwatch.StartNew();
        try
        {
            await action();
        }
        finally
        {
            await cts.CancelAsync();
            await sampler;
        }
        watch.Stop();

        process.Refresh();
        if (process.PrivateMemorySize64 > privatePeak) privatePeak = process.PrivateMemorySize64;

        return (
            SQLitePCL.raw.sqlite3_memory_highwater(0) - sqliteStart,
            privatePeak - privateStart,
            watch.Elapsed.TotalSeconds);
    }

    private static async Task<byte[]> DigestAsync(EncryptedDbFixture fixture)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        await db.Database.OpenConnectionAsync();
        await using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = "SELECT x FROM ballast ORDER BY id";
        await using var reader = await cmd.ExecuteReaderAsync();
        var buffer = new byte[64 * 1024];
        while (await reader.ReadAsync())
        {
            await using var stream = reader.GetStream(0);
            int read;
            while ((read = await stream.ReadAsync(buffer)) > 0)
                sha.AppendData(buffer, 0, read);
        }
        return sha.GetHashAndReset();
    }

    private static async Task ExecuteAsync(EncryptedDbFixture fixture, string sql)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        await db.Database.ExecuteSqlRawAsync(sql);
    }
}
