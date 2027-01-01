using FluentAssertions;
using Microsoft.Data.Sqlite;
using Recordum.Core.Backup;
using Recordum.Data.Security;
using Recordum.Data.Tests.Fixtures;
using Recordum.Data.Tests.Security;
using Xunit;
using S = Recordum.Data.Tests.Backup.RecbakReferenceSeed;

namespace Recordum.Data.Tests.Backup;

/// <summary>The reference .recbak files, one per system and per envelope version, are committed: both CI jobs open all of them.
/// <c>linux.recbak</c> and <c>windows.recbak</c> are version 1 and cannot be made again: nobody writes it any more.
/// <para>Their content is 2.x, from the trial versions: the format is read forever, the data inside is not restored.</para></summary>
[Collection(SqlCipherPoolCollection.Name)]
public class CrossPlatformRestoreTests
{
    [Theory]
    [InlineData("linux.recbak")]
    [InlineData("windows.recbak")]
    [InlineData("windows-v2.recbak")]
    public async Task A_reference_backup_still_opens_with_its_known_values(string file)
    {
        var folder = Directory.CreateTempSubdirectory("recordum-recbak-").FullName;
        try
        {
            var database = await ReferenceBackup.ExtractDatabaseAsync(ReferenceBackup.PathOf(file), S.Passphrase, folder);

            await using var connection = new SqliteConnection($"Data Source={database};Pooling=False");
            await connection.OpenAsync();
            S.AssertKnownValuesOf2x(connection);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Theory]
    [InlineData("linux.recbak")]
    [InlineData("windows.recbak")]
    [InlineData("windows-v2.recbak")]
    public Task A_reference_backup_is_refused_as_a_trial_one(string file) =>
        ReferenceBackup.ShouldBeRefusedAsTrialAsync(ReferenceBackup.PathOf(file), S.Passphrase);

    [Theory]
    [InlineData("linux.recbak", 1)]
    [InlineData("windows.recbak", 1)]
    [InlineData("windows-v2.recbak", 2)]
    public void The_reference_files_cover_every_version_ever_written(string file, byte version) =>
        File.ReadAllBytes(ReferenceBackup.PathOf(file))[4].Should().Be(version);

    [Fact]
    public async Task Restored_database_is_encrypted_with_the_local_key_only()
    {
        var origin = await EncryptedDbFixture.SeedAsync();   // un'altra macchina, con la sua chiave
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await S.WriteAsync(origin);
            var source = await origin.CreateBackupAsync(S.Passphrase);

            await fixture.NewRestoreService().RestoreAsync(source.Path, S.Passphrase, new RestoreOptions(SkipSafetySnapshot: true));
            SqliteConnection.ClearAllPools();

            using (var local = await fixture.KeyProvider.GetKeyAsync())
            using (var conn = SqlCipherConnectionFactory.Open(fixture.Options.DatabasePath, local))
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM habit_nodes";
                Convert.ToInt32(cmd.ExecuteScalar()).Should().Be(4);
            }
            SqliteConnection.ClearAllPools();

            using var other = await origin.KeyProvider.GetKeyAsync();
            using var bad = SqlCipherConnectionFactory.Open(fixture.Options.DatabasePath, other);
            using var badCmd = bad.CreateCommand();
            badCmd.CommandText = "SELECT COUNT(*) FROM habit_nodes";
            var act = () => badCmd.ExecuteScalar();
            act.Should().Throw<SqliteException>().Which.SqliteErrorCode.Should().Be(26);
        }
        finally { SqliteConnection.ClearAllPools(); await fixture.DisposeAsync(); await origin.DisposeAsync(); }
    }
}
