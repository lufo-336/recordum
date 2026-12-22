using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Data.Interceptors;
using Recordum.Data.Sync;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Migrations;

/// <summary>L'obiettivo di un gruppo sceglie quali abitudini contano e quante ne servono: due colonne in più, e un obiettivo
/// scritto prima resta «tutte».</summary>
public sealed class GroupGoalV223MigrationTests
{
    [Fact]
    public async Task A_goal_written_before_counts_all_of_them_and_is_not_touched()
    {
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        SyncConnectionInterceptor.Register(conn, new FakeClock());
        var (group, goal) = (Guid.NewGuid(), Guid.NewGuid());
        await using (var db = TestDbHelper.CreateAtMigration(conn, "WaterGoalV222"))
        {
            // Un dispositivo già unito: i trigger ci sono. Quello che guarda i campi uno a uno è riscritto a mano, perché l'elenco
            // di oggi nomina già le colonne che in quella versione non c'erano; per lo stesso motivo le righe entrano da SQL.
            await SyncTriggerInstaller.EnsureAsync(db, CancellationToken.None);
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER trg_sync_fms_goals;
                CREATE TRIGGER trg_sync_fms_goals AFTER UPDATE ON goals
                WHEN recordum_sync_applying() = 0 AND OLD.rolling_days IS NOT NEW.rolling_days
                BEGIN
                    DELETE FROM sync_field_ms WHERE entity = 'goal' AND entity_id = OLD.id AND field = 'rolling_days';
                END;
                """);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO habit_nodes (id, node_type, name, color, sort_order, priority, is_archived, is_locked, pin_scope, created_at, updated_at, updated_at_ms, ai_data_sharing)
                VALUES ({group}, 'Group', 'Mattina', '#112233', 0, 0, 0, 0, 'None', '2026-12-01', '2026-12-01', 5, 'None');
                INSERT INTO goals (id, habit_node_id, name, target_value, period_type, rolling_days, is_closed, created_at, updated_at_ms)
                VALUES ({goal}, {group}, 'Mattina', '20', 'Rolling', 30, 0, '2026-12-01', 7);
                """);
        }

        await using var now = TestDbHelper.CreateFull(conn);
        await now.Database.MigrateAsync();

        var kept = await now.Goals.AsNoTracking().SingleAsync(g => g.Id == goal);
        (kept.TargetValue, kept.PeriodType, kept.RollingDays, kept.UpdatedAtMs).Should().Be((20m, GoalPeriodType.Rolling, 30, 7L));
        (kept.CountedHabitsJson, kept.RequiredCount).Should().Be((null, null));
        (await now.SyncTombstones.CountAsync()).Should().Be(0);
        (await now.AppSettings.SingleAsync(s => s.Key == "schema_version")).Value.Should().Be("2.23");

        await SyncTriggerInstaller.EnsureAsync(now, CancellationToken.None);
        var habit = Guid.NewGuid();
        var mine = await now.Goals.SingleAsync(g => g.Id == goal);
        (mine.CountedHabitsJson, mine.RequiredCount) = (GroupGoalRule.WriteHabits([habit]), 1);
        await now.SaveChangesAsync();
        now.ChangeTracker.Clear();
        var read = await now.Goals.AsNoTracking().SingleAsync(g => g.Id == goal);
        GroupGoalRule.ReadHabits(read.CountedHabitsJson).Should().Equal(habit);
        read.RequiredCount.Should().Be(1);
    }
}
