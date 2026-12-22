using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Models;
using Recordum.Data.Interceptors;
using Recordum.Data.Sync;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Migrations;

/// <summary>Il modello «Acqua» diceva «2 litri» senza un periodo: raggiunto il primo giorno e poi per sempre. Ora è al giorno.</summary>
public sealed class WaterGoalV222MigrationTests
{
    private static readonly Guid Water = Guid.Parse("00000003-0000-0000-0000-000000000004");
    private static readonly long V222Ms = new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    [Fact]
    public async Task The_water_template_asks_for_two_litres_a_day_and_nothing_else_changes()
    {
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        SyncConnectionInterceptor.Register(conn, new FakeClock());   // come fa l'app a ogni apertura: i trigger ne hanno bisogno
        var mine = Guid.NewGuid();
        List<HabitTemplate> before;
        // Un dispositivo già unito: i trigger ci sono, e un modello dell'utente ha preso il payload di allora.
        await using (var db = TestDbHelper.CreateAtMigration(conn, "AttachmentOriginV221"))
        {
            await SyncTriggerInstaller.EnsureAsync(db, CancellationToken.None);
            before = await db.HabitTemplates.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
            db.HabitTemplates.Add(new HabitTemplate
            {
                Id = mine, Name = "Acqua mia", PayloadJson = before.Single(t => t.Id == Water).PayloadJson, IsOfficial = false,
                CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch, UpdatedAtMs = 5,
            });
            await db.SaveChangesAsync();
        }

        await using var now = TestDbHelper.CreateFull(conn);
        await now.Database.MigrateAsync();

        var after = await now.HabitTemplates.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
        var goal = Goal(after.Single(t => t.Id == Water));
        goal.GetProperty("period_type").GetString().Should().Be("Rolling");
        goal.GetProperty("rolling_days").GetInt32().Should().Be(1);
        goal.GetProperty("target").GetDecimal().Should().Be(2m);
        // La data è quella del modello, uguale su ogni dispositivo: fra due che si uniscono vince il modello nuovo, senza conflitto.
        after.Single(t => t.Id == Water).UpdatedAtMs.Should().Be(V222Ms);

        Goal(after.Single(t => t.Id == mine)).GetProperty("period_type").GetString().Should().Be("Open", "un modello dell'utente è suo");
        after.Where(t => t.Id != Water && t.Id != mine).Should().BeEquivalentTo(before.Where(t => t.Id != Water));
        (await now.AppSettings.SingleAsync(s => s.Key == "schema_version")).Value.Should().Be("2.22");
    }

    private static JsonElement Goal(HabitTemplate t) => JsonDocument.Parse(t.PayloadJson!).RootElement.GetProperty("goal");
}
