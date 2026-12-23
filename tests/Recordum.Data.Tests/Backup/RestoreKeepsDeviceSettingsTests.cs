using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Backup;
using Recordum.Core.Models;
using Recordum.Data.Sync;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Backup;

/// <summary>Spec telefono §8.4, piano onda 4 Task 9 (Review Focus 4): un ripristino porta i dati e le impostazioni che
/// viaggiano (<see cref="SyncCatalog.TravellingSettingKeys"/>); ogni altra riga di <c>app_settings</c> resta quella del
/// dispositivo che ripristina. Il telefono che ripristina il backup del computer tiene la sua Home Compatta, non riceve il
/// tema del computer e non si ritrova collegato alla cartella dell'unione del computer.</summary>
public class RestoreKeepsDeviceSettingsTests
{
    private const string Pass = "passphrase-1234567890";
    private const string HomeRows = "home.rows";
    private const string Theme = "theme";
    private const string SyncFolder = SyncService.FolderSettingKey;
    private const string ResetTime = "daily_reset_time";
    private const string SchemaVersion = "schema_version";
    private const string OnlyOnComputer = "test.only-on-computer";
    private const string OnlyOnPhone = "test.only-on-phone";

    [Fact]
    public async Task Restore_keeps_the_local_settings_of_the_restoring_device_and_brings_the_travelling_ones()
    {
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            // Il "computer": il backup porta queste impostazioni.
            await SetAsync(fixture, HomeRows, "Comfortable");
            await SetAsync(fixture, Theme, "dark");
            await SetAsync(fixture, SyncFolder, "/home/computer/Drive/recordum-sync");
            await SetAsync(fixture, ResetTime, "04:00");
            await SetAsync(fixture, OnlyOnComputer, "x");
            var bk = await fixture.CreateBackupAsync(Pass);

            // Il "telefono": stesso file, impostazioni sue prima del ripristino.
            await SetAsync(fixture, HomeRows, "Compact");
            await DeleteAsync(fixture, Theme);
            await DeleteAsync(fixture, SyncFolder);
            await DeleteAsync(fixture, OnlyOnComputer);
            await SetAsync(fixture, OnlyOnPhone, "y");
            await SetAsync(fixture, ResetTime, "02:00");

            await fixture.NewRestoreService().RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: true));

            var after = await ReadAllAsync(fixture);
            after.Should().Contain(HomeRows, "Compact", "la Home del telefono resta Compatta");
            after.Should().NotContainKey(Theme, "il tema del computer non arriva su un dispositivo che non l'aveva");
            after.Should().NotContainKey(SyncFolder, "il telefono non si ritrova collegato alla cartella del computer");
            after.Should().NotContainKey(OnlyOnComputer, "le chiavi locali del computer non arrivano");
            after.Should().Contain(OnlyOnPhone, "y", "le chiavi locali del telefono restano");
            after.Should().Contain(ResetTime, "04:00", "le impostazioni che viaggiano arrivano dal backup");
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task Schema_version_describes_the_restored_database_and_comes_from_the_backup()
    {
        // schema_version sta fra le chiavi locali (non viaggia con l'unione), ma descrive il file, non il dispositivo:
        // tenere quella di prima mentirebbe sul database ripristinato.
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            var original = (await ReadAllAsync(fixture))[SchemaVersion];
            var bk = await fixture.CreateBackupAsync(Pass);
            await SetAsync(fixture, SchemaVersion, "9.99");

            await fixture.NewRestoreService().RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: true));

            (await ReadAllAsync(fixture)).Should().Contain(SchemaVersion, original);
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task A_restored_database_still_accepts_writes_to_travelling_settings()
    {
        // I trigger dell'unione sulle chiavi che viaggiano devono restare quelli di prima: una scrittura dopo il
        // ripristino passa da SyncConnectionInterceptor come sempre.
        var fixture = await EncryptedDbFixture.SeedAsync();
        try
        {
            await SetAsync(fixture, HomeRows, "Comfortable");
            var bk = await fixture.CreateBackupAsync(Pass);
            await SetAsync(fixture, HomeRows, "Compact");

            await fixture.NewRestoreService().RestoreAsync(bk.Path, Pass, new RestoreOptions(SkipSafetySnapshot: true));

            await SetAsync(fixture, ResetTime, "05:00");
            (await ReadAllAsync(fixture)).Should().Contain(ResetTime, "05:00");
        }
        finally { await fixture.DisposeAsync(); }
    }

    private static async Task SetAsync(EncryptedDbFixture fixture, string key, string value)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var row = await db.AppSettings.SingleOrDefaultAsync(s => s.Key == key);
        if (row is null) db.AppSettings.Add(new AppSetting { Key = key, Value = value });
        else row.Value = value;
        await db.SaveChangesAsync();
    }

    private static async Task DeleteAsync(EncryptedDbFixture fixture, string key)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        await db.AppSettings.Where(s => s.Key == key).ExecuteDeleteAsync();
    }

    private static async Task<Dictionary<string, string>> ReadAllAsync(EncryptedDbFixture fixture)
    {
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        return await db.AppSettings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.Value);
    }
}
