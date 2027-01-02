using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Schema;

/// <summary>Le regole che tiene il database, e non un servizio: un valore sbagliato non entra nemmeno da SQL.</summary>
public sealed class ColumnRulesTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private RecordumDbContext _db = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = TestDbHelper.CreateFull(_connection);
        await _db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task A_habit_has_one_timer_at_a_time()
    {
        var habit = HabitRecipe.Tally("x").AddTo(_db);
        _db.AddRunningTimer(habit.Id, DateTimeOffset.UnixEpoch);
        await _db.SaveChangesAsync();
        _db.AddRunningTimer(habit.Id, DateTimeOffset.UnixEpoch.AddHours(1));

        await _db.Invoking(d => d.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task A_note_is_a_quick_one_unless_it_says_otherwise()
    {
        var habit = HabitRecipe.Written("j").AddTo(_db);
        var note = new Note { Id = Guid.NewGuid(), HabitNodeId = habit.Id, BodyMd = "y" };
        _db.Notes.Add(note);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        (await _db.Notes.SingleAsync(n => n.Id == note.Id)).Category.Should().Be(NoteCategory.Veloce);
    }

    [Theory]
    [InlineData("notes", "UPDATE notes SET category = 'Bogus'")]
    [InlineData("habit_configs", "UPDATE habit_configs SET repeatable = 2")]
    [InlineData("elements", "UPDATE elements SET kind = 'Bogus'")]
    [InlineData("elements", "UPDATE elements SET kind = 'Rating', is_counted = 0, step = NULL")]                                // un voto senza scala
    [InlineData("elements", "UPDATE elements SET scale_template_id = (SELECT id FROM scale_templates LIMIT 1)")]               // una scala su una quantità
    [InlineData("elements", "UPDATE elements SET look = 'Steps'")]
    [InlineData("elements", "UPDATE elements SET kind = 'Time'")]                                                               // un tempo non si conta a tocchi
    [InlineData("elements", "UPDATE elements SET kind = 'Time', is_counted = 0, step = NULL, has_decimals = 1")]
    [InlineData("elements", "UPDATE elements SET kind = 'Text', is_counted = 0, step = NULL, unit_of_measure_id = (SELECT id FROM units_of_measure LIMIT 1)")]
    [InlineData("elements", "UPDATE elements SET block_id = (SELECT id FROM blocks LIMIT 1) WHERE habit_node_id IS NOT NULL")]  // di due padroni
    [InlineData("elements", "UPDATE elements SET habit_node_id = NULL")]                                                        // di nessuno
    [InlineData("elements", "UPDATE elements SET kind = 'Elapsed' WHERE block_id IS NOT NULL")]                                 // «da quanto va avanti» in un blocco
    [InlineData("blocks", "UPDATE blocks SET repeat_kind = 'Bogus'")]
    [InlineData("blocks", "UPDATE blocks SET repeat_kind = 'Usual'")]                                                           // di solito, ma quante volte?
    [InlineData("blocks", "UPDATE blocks SET repeat_kind = 'Usual', repeat_count = 0")]
    [InlineData("blocks", "UPDATE blocks SET repeat_count = 3")]                                                                // quante volte, senza «di solito»
    [InlineData("blocks", "UPDATE blocks SET repeat_kind = 'Once', repeat_count = 1")]
    public async Task A_value_outside_the_rule_does_not_enter(string table, string sql)
    {
        HabitRecipe.Sessions("timer").WithIntervals("Lavoro").AddTo(_db);
        var habit = HabitRecipe.Tally("x").Configure(_ => { }).AddTo(_db);
        _db.AddNote(habit.Id, DateTimeOffset.UnixEpoch, "y");
        await _db.SaveChangesAsync();

        await using var command = _connection.CreateCommand();
#pragma warning disable CA2100 // SQL delle prove, tutto scritto qui
        command.CommandText = sql;
#pragma warning restore CA2100

        (await command.Invoking(c => c.ExecuteNonQueryAsync()).Should().ThrowAsync<SqliteException>(table)).Which.Message.Should().Contain("CHECK");
    }

    [Fact]
    public async Task A_block_is_in_a_habit_only_once_and_cannot_go_while_it_is_used()
    {
        var habit = HabitRecipe.Intervals("x", "Lavoro").AddTo(_db);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        _db.HabitBlocks.Add(new HabitBlock { HabitNodeId = habit.Id, BlockId = habit.Blocks[0], SortOrder = 5 });
        (await _db.Invoking(d => d.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>()).Which.InnerException!.Message.Should().Contain("UNIQUE");
        _db.ChangeTracker.Clear();

        await _db.Invoking(d => d.Blocks.ExecuteDeleteAsync()).Should().ThrowAsync<SqliteException>("lo usano un'abitudine e il suo elemento");
        await _db.HabitConfigs.ExecuteDeleteAsync();
        await _db.HabitNodes.ExecuteDeleteAsync();
        (await _db.HabitBlocks.CountAsync(), await _db.Blocks.CountAsync(), await _db.Elements.CountAsync()).Should().Be((0, 1, 1), "il blocco resta: è di tutte");
    }

    [Fact]
    public async Task A_new_habit_is_not_pinned_and_a_new_goal_of_a_group_counts_all_its_habits()
    {
        var group = HabitRecipe.Group("g").AddTo(_db);
        _db.AddGoal(group.Id, 20m);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        (await _db.HabitNodes.SingleAsync()).PinScope.Should().Be(PinScope.None);
        var goal = await _db.Goals.SingleAsync();
        (goal.CountedHabitsJson, goal.RequiredCount).Should().Be((null, null), "vuol dire «tutte»");
    }

    /// <summary>«Unisci» trova queste righe con la chiave, non cercandole.</summary>
    [Theory]
    [InlineData("sync_tombstone", "entity,entity_id")]
    [InlineData("sync_base", "peer_device_id,entity,entity_id")]
    public async Task The_tables_of_the_merge_have_their_key(string table, string key)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = "SELECT group_concat(name) FROM (SELECT name FROM pragma_table_info($table) WHERE pk > 0 ORDER BY pk)";
        command.Parameters.AddWithValue("$table", table);

        (await command.ExecuteScalarAsync()).Should().Be(key);
    }
}
