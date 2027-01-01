using FluentAssertions;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Recordum.Data.Tests.Fixtures;

namespace Recordum.Data.Tests.Backup;

/// <summary>I <c>.recbak</c> delle versioni di prova conservati nel repository.</summary>
internal static class ReferenceBackup
{
    public static string PathOf(string file, string folder = "recbak") => Path.Combine(AppContext.BaseDirectory, "Fixtures", folder, file);

    /// <summary>Il database in chiaro che sta nel file, tirato fuori con gli stessi due pezzi che usa il ripristino. Le foto vanno in <c>attachments</c>.</summary>
    public static async Task<string> ExtractDatabaseAsync(string file, string passphrase, string folder)
    {
        var zip = Path.Combine(folder, "inner.zip");
        await using (var source = File.OpenRead(file))
        await using (var target = File.Create(zip))
            await new AesGcmBackupCipher().DecryptAsync(source, target, passphrase);

        var database = Path.Combine(folder, "recordum.db");
        await new BackupArchiveReader().ExtractDbAsync(zip, database);
        await new BackupArchiveReader().ExtractAttachmentsAsync(zip, Path.Combine(folder, "attachments"));
        return database;
    }

    /// <summary>Si apre, si riconosce e si rifiuta: in anteprima e in ripristino, senza toccare i dati di adesso né il file. Una passphrase sbagliata resta
    /// una passphrase sbagliata.</summary>
    public static async Task ShouldBeRefusedAsTrialAsync(string file, string passphrase)
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(fixture.Options.AttachmentsDirectory, "di-adesso.jpg"), "foto");
            var (data, backup) = (await fixture.DatabaseBytesAsync(), await File.ReadAllBytesAsync(file));
            var restore = fixture.NewRestoreService();

            (await CodeOfAsync(() => restore.PreviewAsync(file, "un'altra-passphrase"))).Should().Be("invalid_passphrase");
            (await CodeOfAsync(() => restore.PreviewAsync(file, passphrase))).Should().Be("trial_schema");
            (await CodeOfAsync(() => restore.RestoreAsync(file, passphrase, new RestoreOptions(SkipSafetySnapshot: false)))).Should().Be("trial_schema");

            (await fixture.DatabaseBytesAsync()).Should().Equal(data);
            (await File.ReadAllBytesAsync(file)).Should().Equal(backup);
            Directory.GetFiles(fixture.Options.AttachmentsDirectory).Should().ContainSingle();
            Directory.GetFiles(fixture.Options.BackupsDirectory).Should().BeEmpty("non si è ripristinato niente: una copia di sicurezza sarebbe un doppione");
        }
        finally { await fixture.DisposeAsync(); }
    }

    private static async Task<string> CodeOfAsync(Func<Task> act) => (await act.Should().ThrowAsync<RestoreException>()).Which.Code;
}
