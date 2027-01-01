using FluentAssertions;
using Microsoft.Data.Sqlite;
using Recordum.Core.Backup;
using Recordum.Data.Security;
using Recordum.Data.Tests.Fixtures;
using Recordum.Data.Tests.Security;
using Xunit;
using S = Recordum.Data.Tests.Backup.RecbakReferenceSeed;

namespace Recordum.Data.Tests.Backup;

/// <summary>A .recbak made on one OS restores on the other. The reference files are committed; both CI jobs restore all of them.
/// <c>linux.recbak</c> and <c>windows.recbak</c> are version 1 and cannot be made again: nobody writes it any more.</summary>
[Collection(SqlCipherPoolCollection.Name)]
public class CrossPlatformRestoreTests
{
    [Theory]
    [InlineData("linux.recbak")]
    [InlineData("windows.recbak")]
    [InlineData("windows-v2.recbak")]
    public async Task Reference_backup_restores_with_known_values_and_the_app_refuses_its_schema(string file)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "recbak", file);
        File.Exists(source).Should().BeTrue(
            $"{file} is missing: generate it with RECORDUM_GENERATE_RECBAK=<folder> dotnet test tests/Recordum.Data.Tests --filter Category=FixtureGenerator " +
            "(the Windows one is the 'recbak-fixture-windows' artifact of the CI Windows job) and commit it in Fixtures/recbak/");

        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await fixture.NewRestoreService().RestoreAsync(source, S.Passphrase, new RestoreOptions(SkipSafetySnapshot: true));

            using (var key = await fixture.KeyProvider.GetKeyAsync())
            using (var conn = SqlCipherConnectionFactory.Open(fixture.Options.DatabasePath, key))
                S.AssertKnownValuesOf2x(conn);
            await fixture.ShouldRefuseItsDatabaseAsTrialAsync();
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Theory]
    [InlineData("linux.recbak", 1)]
    [InlineData("windows.recbak", 1)]
    [InlineData("windows-v2.recbak", 2)]
    public void The_reference_files_cover_every_version_ever_written(string file, byte version) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "recbak", file))[4].Should().Be(version);

    [Fact]
    public async Task Restored_database_is_encrypted_with_the_local_key_only()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "recbak", "linux.recbak");
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await fixture.NewRestoreService().RestoreAsync(source, S.Passphrase, new RestoreOptions(SkipSafetySnapshot: true));
            SqliteConnection.ClearAllPools();

            using (var local = await fixture.KeyProvider.GetKeyAsync())
            using (var conn = SqlCipherConnectionFactory.Open(fixture.Options.DatabasePath, local))
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM habit_nodes";
                Convert.ToInt32(cmd.ExecuteScalar()).Should().Be(4);
            }
            SqliteConnection.ClearAllPools();

            using var other = new Recordum.Core.Abstractions.Security.KeyMaterial(new byte[Recordum.Core.Abstractions.Security.KeyMaterial.LengthBytes]);
            using var bad = SqlCipherConnectionFactory.Open(fixture.Options.DatabasePath, other);
            using var badCmd = bad.CreateCommand();
            badCmd.CommandText = "SELECT COUNT(*) FROM habit_nodes";
            var act = () => badCmd.ExecuteScalar();
            act.Should().Throw<SqliteException>().Which.SqliteErrorCode.Should().Be(26);
        }
        finally { SqliteConnection.ClearAllPools(); await fixture.DisposeAsync(); }
    }
}
