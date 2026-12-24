using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Data;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Tests.Fixtures;

namespace Recordum.Presentation.Tests.Bootstrap;

/// <summary>DSK-157: chiudere l'app mentre prepara il database lasciava nel file il lucchetto di EF, e ogni avvio dopo lo
/// aspettava senza scadenza.</summary>
[Collection(SqlitePoolCollection.Name)]
public sealed class InterruptedStartupTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "recordum-interrupted-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }

    [Theory]
    [InlineData(null)]                      // già aggiornato: il lucchetto si prendeva lo stesso, a ogni avvio
    [InlineData("AttachmentOriginV221")]    // fermo alla versione di prima
    public async Task A_start_killed_while_preparing_the_database_does_not_block_the_next_one(string? stoppedAt)
    {
        var services = new ServiceCollection();
        services.AddRecordumCore(RecordumOptions.Resolve([RecordumOptions.DataDirectoryArgument, _dir], _ => null));
        services.AddShellDoubles(new FixedKeyProvider(new byte[KeyMaterial.LengthBytes]));
        await using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IDbContextFactory<RecordumDbContext>>();
        await using (var db = await factory.CreateDbContextAsync())
        {
            await db.GetService<IMigrator>().MigrateAsync(stoppedAt);
            // Ciò che lascia un processo ucciso a metà (misurato: cinque volte su cinque).
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, '2026-12-24 10:00:00+00:00')");
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await provider.GetRequiredService<CoreInitializer>().InitializeAsync(deadline.Token); }
        catch (OperationCanceledException) { Assert.Fail("dopo 30 s l'avvio aspetta ancora il lucchetto lasciato da quello interrotto"); }

        await using (var db = await factory.CreateDbContextAsync())
            Assert.Equal("2.23", await db.AppSettings.Where(s => s.Key == "schema_version").Select(s => s.Value).SingleAsync());
    }
}
