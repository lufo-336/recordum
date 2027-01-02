using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Integration;

public class PurgeServiceTests
{
    [Fact]
    public async Task Purge_deletes_subtree_in_child_to_parent_order()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        await using var fx = new DbFixture(clock);
        var habit = new HabitNode { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "h" };
        var note = new Note { Id = Guid.NewGuid(), HabitNodeId = habit.Id, BodyMd = "n" };
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(habit);
            db.Notes.Add(note);
            await db.SaveChangesAsync();
        }
        var hn = new HabitNodeService(fx.Factory, clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, new RecordingEventBus());
        await hn.SoftDeleteAsync(habit.Id);
        clock.Advance(TimeSpan.FromDays(31));
        var purge = new PurgeService(fx.Factory, clock, NullLogger<PurgeService>.Instance);
        var report = await purge.PurgeExpiredAsync(TimeSpan.FromDays(30));
        Assert.Equal(1, report.Purged);
        await using var db2 = await fx.Factory.CreateDbContextAsync();
        Assert.Empty(await db2.HabitNodes.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db2.Notes.ToListAsync());
    }

    /// <summary>Una linea di un grafico trattiene l'abitudine: col cestino scaduto non se ne andava mai.</summary>
    [Fact]
    public async Task An_expired_habit_drawn_in_a_chart_goes_away_with_everything_it_had()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        await using var fx = new DbFixture(clock);
        var chart = new Chart { Id = Guid.NewGuid(), Name = "g", ChartType = "line", ConfigJson = "{}" };
        SeededHabit run, other;
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            (run, other) = (HabitRecipe.Measures("Corsa", Field.Number("Km")).AddTo(db), HabitRecipe.Tally("Acqua").AddTo(db));
            db.Charts.Add(chart);
            db.AddChartLine(chart.Id, run.Id, run.Fields[0]);
            db.AddChartLine(chart.Id, other.Id);
            db.AddRecord(run.Id, clock.UtcNow, (run.Fields[0], 5m));
            db.AddGoal(run.Id, 20m, run.Fields[0]);
            await db.SaveChangesAsync();
        }
        await new HabitNodeService(fx.Factory, clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, new RecordingEventBus()).SoftDeleteAsync(run.Id);
        clock.Advance(TimeSpan.FromDays(31));

        (await new PurgeService(fx.Factory, clock, NullLogger<PurgeService>.Instance).PurgeExpiredAsync(TimeSpan.FromDays(30))).Purged.Should().Be(1);

        await using var after = await fx.Factory.CreateDbContextAsync();
        (await after.HabitNodes.IgnoreQueryFilters().Select(n => n.Id).ToListAsync()).Should().Equal(other.Id);
        (await after.ChartSeries.IgnoreQueryFilters().Select(s => s.HabitNodeId).ToListAsync()).Should().Equal(other.Id);
        (await after.Elements.Select(e => e.HabitNodeId).ToListAsync()).Should().Equal(other.Id);
    }

    /// <summary>Un blocco è di tutte le abitudini che lo usano: resta finché ce n'è una, poi non resta niente.</summary>
    [Fact]
    public async Task A_block_goes_away_with_the_last_habit_that_used_it()
    {
        await using var fx = new DbFixture();
        var weight = Field.Number("Peso");
        SeededHabit bench, squat;
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            bench = HabitRecipe.Tally("Panca").WithBlock("Serie", weight).AddTo(db);
            squat = HabitRecipe.Done("Squat").AddTo(db);
            db.UseBlock(squat.Id, bench.Blocks[0]);
            db.AddRecord(bench.Id, fx.Clock.UtcNow, (weight.Id, 80m));
            db.AddRecord(squat.Id, fx.Clock.UtcNow, (weight.Id, 100m));
            await db.SaveChangesAsync();
        }
        var purge = new PurgeService(fx.Factory, fx.Clock, NullLogger<PurgeService>.Instance);

        await purge.PurgeSubtreeAsync(bench.Id);

        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            (await db.HabitBlocks.Select(l => l.HabitNodeId).ToListAsync()).Should().Equal(squat.Id);
            (await db.Elements.Select(e => e.Id).ToListAsync()).Should().Equal(weight.Id);
            (await db.CompletionValues.Select(v => v.Completion.HabitNodeId).ToListAsync()).Should().Equal(squat.Id);
        }

        await purge.PurgeSubtreeAsync(squat.Id);

        await using var after = await fx.Factory.CreateDbContextAsync();
        (await after.Blocks.CountAsync(), await after.HabitBlocks.CountAsync(), await after.Elements.CountAsync()).Should().Be((0, 0, 0));
    }

    [Fact]
    public async Task Purge_skips_recent_soft_deletes()
    {
        var clock = new FakeClock();
        await using var fx = new DbFixture(clock);
        var habit = new HabitNode { Id = Guid.NewGuid(), NodeType = NodeType.Group, Name = "g" };
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(habit);
            await db.SaveChangesAsync();
        }
        var hn = new HabitNodeService(fx.Factory, clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, new RecordingEventBus());
        await hn.SoftDeleteAsync(habit.Id);
        clock.Advance(TimeSpan.FromDays(5));
        var purge = new PurgeService(fx.Factory, clock, NullLogger<PurgeService>.Instance);
        var report = await purge.PurgeExpiredAsync(TimeSpan.FromDays(30));
        Assert.Equal(0, report.Purged);
    }

    [Fact]
    public async Task PurgeSubtreeAsync_hard_deletes_node_and_children()
    {
        var clock = new FakeClock();
        await using var fx = new DbFixture(clock);
        var parent = new HabitNode { Id = Guid.NewGuid(), NodeType = NodeType.Group, Name = "parent" };
        var child = new HabitNode { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "child", ParentId = parent.Id };
        var note = new Note { Id = Guid.NewGuid(), HabitNodeId = child.Id, BodyMd = "n" };
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(parent);
            db.HabitNodes.Add(child);
            db.Notes.Add(note);
            await db.SaveChangesAsync();
        }

        var purge = new PurgeService(fx.Factory, clock, NullLogger<PurgeService>.Instance);
        await purge.PurgeSubtreeAsync(parent.Id);

        await using var db2 = await fx.Factory.CreateDbContextAsync();
        Assert.Empty(await db2.HabitNodes.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db2.Notes.ToListAsync());
    }

    [Fact]
    public async Task PurgeSubtreeAsync_is_noop_for_nonexistent_id()
    {
        var clock = new FakeClock();
        await using var fx = new DbFixture(clock);
        var purge = new PurgeService(fx.Factory, clock, NullLogger<PurgeService>.Instance);

        // Should not throw.
        await purge.PurgeSubtreeAsync(Guid.NewGuid());
    }

    [Fact]
    public async Task PurgeSubtreeAsync_also_removes_chart_series_references()
    {
        var clock = new FakeClock();
        await using var fx = new DbFixture(clock);
        var habitId = Guid.NewGuid();
        var chartId = Guid.NewGuid();
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(new HabitNode { Id = habitId, Name = "h", NodeType = NodeType.Habit, HabitType = HabitType.Action });
            db.Charts.Add(new Chart { Id = chartId, Name = "c" });
            db.ChartSeries.Add(new ChartSeries { Id = Guid.NewGuid(), ChartId = chartId, HabitNodeId = habitId });
            await db.SaveChangesAsync();
        }

        var purge = new PurgeService(fx.Factory, clock, NullLogger<PurgeService>.Instance);
        await purge.PurgeSubtreeAsync(habitId);

        await using var db2 = await fx.Factory.CreateDbContextAsync();
        (await db2.HabitNodes.IgnoreQueryFilters().AnyAsync(n => n.Id == habitId)).Should().BeFalse();
        (await db2.ChartSeries.AnyAsync(s => s.HabitNodeId == habitId)).Should().BeFalse();
    }
}
