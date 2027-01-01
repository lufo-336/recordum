using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Data;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.TestKit;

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
    [InlineData(false)]   // già aggiornato: il lucchetto si prendeva lo stesso, a ogni avvio
    [InlineData(true)]    // fermo alla versione di prima
    public async Task A_start_killed_while_preparing_the_database_does_not_block_the_next_one(bool behind)
    {
        await using (var today = Provider(ahead: false))
        await using (var db = await today.GetRequiredService<IDbContextFactory<RecordumDbContext>>().CreateDbContextAsync())
        {
            await db.Database.MigrateAsync();
            // Ciò che lascia un processo ucciso a metà (misurato: cinque volte su cinque).
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, '2026-12-24 10:00:00+00:00')");
        }

        await using var provider = Provider(ahead: behind);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await provider.GetRequiredService<CoreInitializer>().InitializeAsync(deadline.Token); }
        catch (OperationCanceledException) { Assert.Fail("dopo 30 s l'avvio aspetta ancora il lucchetto lasciato da quello interrotto"); }

        await using (var db = await provider.GetRequiredService<IDbContextFactory<RecordumDbContext>>().CreateDbContextAsync())
            Assert.Equal(behind, await db.HabitTemplates.AnyAsync(t => t.Name == MigrationAhead.RenamedTemplate));
    }

    private ServiceProvider Provider(bool ahead)
    {
        var services = new ServiceCollection();
        services.AddRecordumCore(RecordumOptions.Resolve([RecordumOptions.DataDirectoryArgument, _dir], _ => null));
        services.AddShellDoubles(new FixedKeyProvider(new byte[KeyMaterial.LengthBytes]));
        if (ahead) services.ConfigureDbContext<RecordumDbContext>(b => b.UseMigrationsAhead());
        return services.BuildServiceProvider();
    }
}
