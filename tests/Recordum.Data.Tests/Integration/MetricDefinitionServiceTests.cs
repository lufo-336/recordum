using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.Plugins.Contracts.Events;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Integration;

public class MetricDefinitionServiceTests
{
    [Fact]
    public async Task Create_update_and_delete_each_publish_HabitUpdated_for_the_habit()
    {
        await using var fx = new DbFixture();
        var hid = Guid.NewGuid();
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(new HabitNode { Id = hid, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "c" });
            await db.SaveChangesAsync();
        }
        var bus = new RecordingEventBus();
        var svc = new MetricDefinitionService(fx.Factory, fx.Clock, bus);
        var id = await svc.CreateAsync(new Old.MetricDefinition { HabitNodeId = hid, Name = "m", Type = MetricType.Integer });
        await svc.UpdateAsync(id, m => m.Type = MetricType.Decimal);
        await svc.DeleteAsync(id);
        Assert.Equal([hid, hid, hid], bus.Published.OfType<HabitUpdatedPayload>().Select(p => p.HabitNodeId).ToArray());
    }

    [Fact]
    public async Task A_metric_with_a_scale_is_always_saved_as_decimal_on_create_and_update()
    {
        await using var fx = new DbFixture();
        var hid = Guid.NewGuid();
        Guid scaleId;
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(new HabitNode { Id = hid, NodeType = NodeType.Habit, HabitType = HabitType.State, Name = "s" });
            scaleId = (await db.ScaleTemplates.FirstAsync()).Id;
            await db.SaveChangesAsync();
        }
        var svc = new MetricDefinitionService(fx.Factory, fx.Clock, new RecordingEventBus());
        var withScale = await svc.CreateAsync(new Old.MetricDefinition { HabitNodeId = hid, Name = "a", Type = MetricType.Integer, ScaleTemplateId = scaleId });
        var plain = await svc.CreateAsync(new Old.MetricDefinition { HabitNodeId = hid, Name = "b", Type = MetricType.Integer });
        await svc.UpdateAsync(plain, m => m.ScaleTemplateId = scaleId);

        await using var db2 = await fx.Factory.CreateDbContextAsync();
        Assert.Equal(ElementKind.Rating, (await db2.Elements.FindAsync(withScale))!.Kind);
        Assert.All(await svc.ListByHabitAsync(hid), m => Assert.Equal(MetricType.Decimal, m.Type));
        Assert.Equal(ElementKind.Rating, (await db2.Elements.FindAsync(plain))!.Kind);
    }

    // GIO-23 review finale: cambiare scala a una metrica e' come stringere la sua (spec §6): i valori gia' registrati
    // devono stare nella scala di destinazione, altrimenti si rifiuta con lo stesso codice di ScaleRules.EditErrors.
    [Theory]
    [InlineData(1, 5, ScalePrecision.Decimal, 80, "narrow-max")]
    [InlineData(90, 100, ScalePrecision.Decimal, 80, "narrow-min")]
    [InlineData(0, 100, ScalePrecision.Integer, 1.37, "precision")]
    public async Task Changing_scale_is_refused_when_recorded_values_do_not_fit_the_target(
        int min, int max, ScalePrecision precision, double recorded, string code)
    {
        await using var fx = new DbFixture();
        var scales = new ScaleTemplateService(fx.Factory, new RecordingEventBus());
        var from = await scales.CreateAsync(new("Da", 0, 100, ScalePrecision.Decimal, []));
        var to = await scales.CreateAsync(new("A", min, max, precision, []));
        var metricId = await StateMetricWithValueAsync(fx, from, (decimal)recorded);
        var svc = new MetricDefinitionService(fx.Factory, fx.Clock, new RecordingEventBus());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () => await svc.UpdateAsync(metricId, m => m.ScaleTemplateId = to));

        Assert.Equal(code, ex.Message);
        await using var db = await fx.Factory.CreateDbContextAsync();
        Assert.Equal(from, (await db.Elements.FindAsync(metricId))!.ScaleTemplateId);
    }

    [Fact]
    public async Task Changing_scale_to_one_that_contains_the_recorded_values_is_saved()
    {
        await using var fx = new DbFixture();
        var scales = new ScaleTemplateService(fx.Factory, new RecordingEventBus());
        var from = await scales.CreateAsync(new("Da", 0, 100, ScalePrecision.Decimal, []));
        var to = await scales.CreateAsync(new("A", 50, 90, ScalePrecision.Integer, []));
        var metricId = await StateMetricWithValueAsync(fx, from, 80m);
        var svc = new MetricDefinitionService(fx.Factory, fx.Clock, new RecordingEventBus());

        await svc.UpdateAsync(metricId, m => m.ScaleTemplateId = to);

        await using var db = await fx.Factory.CreateDbContextAsync();
        Assert.Equal(to, (await db.Elements.FindAsync(metricId))!.ScaleTemplateId);
    }

    /// <summary>Togliere un campo non cancella quello che si è registrato (spec §4.2.4, piano C6).</summary>
    [Fact]
    public async Task Deleting_a_used_field_keeps_its_values_and_its_line_and_closes_its_goal()
    {
        await using var fx = new DbFixture();
        var (habit, field, other) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            HabitRecipe.Measures("Corsa", Field.Number("Km", decimals: true) with { Id = field }, Field.Number("Minuti") with { Id = other }).WithId(habit).AddTo(db);
            foreach (var ms in new[] { 1L, 2L }) db.AddRecord(habit, DateTimeOffset.FromUnixTimeMilliseconds(ms), (field, 5), (other, 30));
            db.AddGoal(habit, 10, field);
            db.AddGoal(habit, 20, other);
            var chart = new Chart { Id = Guid.NewGuid(), Name = "c" };
            db.Charts.Add(chart);
            db.AddChartLine(chart.Id, habit, field);
            db.AddChartLine(chart.Id, habit, other);
            await db.SaveChangesAsync();
        }
        var bus = new RecordingEventBus();
        var svc = new MetricDefinitionService(fx.Factory, fx.Clock, bus);
        Assert.Equal(new MetricUsage(2, HasGoal: true, ChartLines: 1), await svc.GetUsageAsync(field));

        await svc.DeleteAsync(field);

        Assert.Equal([other], (await svc.ListByHabitAsync(habit)).Select(m => m.Id));
        Assert.Equal([other, field], (await svc.ListByHabitAsync(habit, includeRemoved: true)).Select(m => m.Id));
        await using var after = await fx.Factory.CreateDbContextAsync();
        Assert.Equal(fx.Clock.UtcNow.UtcDateTime, (await after.Elements.SingleAsync(e => e.Id == field)).RemovedAt);
        Assert.Equal(2, await after.CompletionValues.CountAsync(v => v.ElementId == field));
        Assert.Equal(2, await after.ChartSeries.CountAsync());
        var goals = await after.Goals.ToListAsync();
        Assert.Equal((true, (DateTime?)fx.Clock.UtcNow.UtcDateTime), goals.Where(g => g.ElementId == field).Select(g => (g.IsClosed, g.ClosedAt)).Single());
        Assert.Equal((false, (DateTime?)null), goals.Where(g => g.ElementId == other).Select(g => (g.IsClosed, g.ClosedAt)).Single());
        Assert.Equal(habit, Assert.Single(bus.Published.OfType<HabitUpdatedPayload>()).HabitNodeId);
    }

    [Fact]
    public async Task Deleting_a_field_never_used_leaves_no_row()
    {
        await using var fx = new DbFixture();
        SeededHabit habit;
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            habit = HabitRecipe.Measures("Corsa", Field.Number("Km"), Field.Number("Minuti")).AddTo(db);
            await db.SaveChangesAsync();
        }

        await new MetricDefinitionService(fx.Factory, fx.Clock, new RecordingEventBus()).DeleteAsync(habit.Fields[0]);

        await using var after = await fx.Factory.CreateDbContextAsync();
        Assert.Equal(habit.Fields[1], (await after.Elements.SingleAsync(e => e.HabitNodeId == habit.Id)).Id);
    }

    private static async Task<Guid> StateMetricWithValueAsync(DbFixture fx, Guid scaleId, decimal value)
    {
        await using var db = await fx.Factory.CreateDbContextAsync();
        var rating = Field.Rating("M", scaleId);
        var habit = HabitRecipe.Rated("s", rating).AddTo(db);
        db.AddRecord(habit.Id, DateTimeOffset.FromUnixTimeMilliseconds(1), (rating.Id, value));
        await db.SaveChangesAsync();
        return rating.Id;
    }
}
