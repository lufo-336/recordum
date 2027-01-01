using FluentAssertions;
using Recordum.Core.Backup;
using Recordum.Data.Security;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Backup;

/// <summary>
/// Il ponte fra le due macchine del dogfooding (decisione D1, 2026-09-25): un <c>.recbak</c> fatto su un sistema deve
/// ripristinarsi sull'altro. I file in <c>Fixtures/CrossMachine/</c> sono stati creati una volta e committati; la CI li
/// ripristina sia nel job Linux sia in quello Windows, quindi un file fatto su Linux viene aperto davvero su Windows.
/// <para>È un backup 2.x: si apre e si decifra, ma l'app che è venuta dopo non lo usa.</para>
/// </summary>
public class CrossMachineRestoreTests
{
    private const string Pass = "cross-machine-passphrase";
    private static readonly Guid NoteId = Guid.Parse("7d3e1c2a-0000-4000-8000-000000000002");

    [Theory]
    [InlineData("made-on-linux-v2.18.recbak", "made on Linux")]
    public async Task A_backup_made_on_another_machine_restores_here(string file, string noteBody)
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "CrossMachine", file);

            await fixture.NewRestoreService().RestoreAsync(source, Pass, new RestoreOptions(SkipSafetySnapshot: true));

            using (var key = await fixture.KeyProvider.GetKeyAsync())
            using (var conn = SqlCipherConnectionFactory.Open(fixture.Options.DatabasePath, key))
            using (var read = conn.CreateCommand())
            {
                read.CommandText = $"SELECT body_md FROM notes WHERE id = '{NoteId.ToString("D").ToUpperInvariant()}'";
                read.ExecuteScalar().Should().Be(noteBody);
            }
            // Un backup 2.18 portava la foto come file accanto al database.
            (await File.ReadAllBytesAsync(Directory.GetFiles(fixture.Options.AttachmentsDirectory, "*", SearchOption.AllDirectories).Should().ContainSingle().Subject))
                .Should().Equal("CROSS-MACHINE-PHOTO"u8.ToArray());
            await fixture.ShouldRefuseItsDatabaseAsTrialAsync();
        }
        finally { await fixture.DisposeAsync(); }
    }
}
