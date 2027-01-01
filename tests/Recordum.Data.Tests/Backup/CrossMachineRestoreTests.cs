using FluentAssertions;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Recordum.Data.Tests.Backup;

/// <summary>
/// Il ponte fra le due macchine del dogfooding (decisione D1, 2026-09-25): un <c>.recbak</c> fatto su un sistema deve
/// aprirsi sull'altro. Il file in <c>Fixtures/CrossMachine/</c> è stato creato una volta e committato; la CI lo
/// apre sia nel job Linux sia in quello Windows.
/// <para>È un backup 2.x: si apre e si decifra, ma l'app che è venuta dopo non lo ripristina.</para>
/// </summary>
public class CrossMachineRestoreTests
{
    private const string Pass = "cross-machine-passphrase";
    private static readonly Guid NoteId = Guid.Parse("7d3e1c2a-0000-4000-8000-000000000002");
    private static readonly string Source = ReferenceBackup.PathOf("made-on-linux-v2.18.recbak", "CrossMachine");

    [Fact]
    public async Task A_backup_made_on_another_machine_opens_here_with_its_photo()
    {
        var folder = Directory.CreateTempSubdirectory("recordum-recbak-").FullName;
        try
        {
            var database = await ReferenceBackup.ExtractDatabaseAsync(Source, Pass, folder);

            await using (var connection = new SqliteConnection($"Data Source={database};Pooling=False"))
            {
                await connection.OpenAsync();
                await using var read = connection.CreateCommand();
                read.CommandText = $"SELECT body_md FROM notes WHERE id = '{NoteId.ToString("D").ToUpperInvariant()}'";
                (await read.ExecuteScalarAsync()).Should().Be("made on Linux");
            }
            // Un backup 2.18 portava la foto come file accanto al database.
            var photo = Directory.GetFiles(Path.Combine(folder, "attachments"), "*", SearchOption.AllDirectories).Should().ContainSingle().Subject;
            (await File.ReadAllBytesAsync(photo)).Should().Equal("CROSS-MACHINE-PHOTO"u8.ToArray());
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public Task A_backup_made_on_another_machine_is_refused_as_a_trial_one() => ReferenceBackup.ShouldBeRefusedAsTrialAsync(Source, Pass);
}
