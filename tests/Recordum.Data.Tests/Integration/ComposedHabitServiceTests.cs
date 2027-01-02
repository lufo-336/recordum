using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Integration;

public class ComposedHabitServiceTests
{
    [Fact]
    public async Task CreateComposedHabit_persists_node_config_and_metrics_atomically()
    {
        await using var fx = new DbFixture();
        var svc = new ComposedHabitService(fx.Factory, fx.Clock, new RecordingEventBus());
        var nodeId = Guid.NewGuid();
        var node = new Old.HabitNode { Id = nodeId, NodeType = NodeType.Habit, HabitType = HabitType.Resistance, Name = "Flessioni", Color = "#5fb37a" };
        var metric = new Old.MetricDefinition { Id = Guid.NewGuid(), HabitNodeId = nodeId, Name = "Ripetizioni", Type = MetricType.Integer, SortOrder = 0 };
        var req = new ComposedHabitRequest(node, Config: null, Metrics: new[] { metric });

        var returned = await svc.CreateComposedHabitAsync(req);

        returned.Should().Be(nodeId);
        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.HabitNodes.FindAsync(nodeId)).Should().NotBeNull();
        (await db.Elements.CountAsync(m => m.HabitNodeId == nodeId)).Should().Be(1);
    }

    [Fact]
    public async Task CreateComposedHabit_rolls_back_on_failure()
    {
        await using var fx = new DbFixture();
        var svc = new ComposedHabitService(fx.Factory, fx.Clock, new RecordingEventBus());
        var nodeId = Guid.NewGuid();
        var node = new Old.HabitNode { Id = nodeId, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "X", Color = "#808080" };
        // Trigger a guaranteed failure mid-save: two metrics sharing the SAME primary key
        // makes SaveChanges throw on the duplicate insert. The transaction must roll back,
        // leaving no orphan node persisted.
        var dupId = Guid.NewGuid();
        var m1 = new Old.MetricDefinition { Id = dupId, HabitNodeId = nodeId, Name = "A", Type = MetricType.Integer, SortOrder = 0 };
        var m2 = new Old.MetricDefinition { Id = dupId, HabitNodeId = nodeId, Name = "B", Type = MetricType.Integer, SortOrder = 1 };
        var req = new ComposedHabitRequest(node, null, new[] { m1, m2 });

        var act = async () => await svc.CreateComposedHabitAsync(req);

        await act.Should().ThrowAsync<Exception>();
        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.HabitNodes.FindAsync(nodeId)).Should().BeNull();
    }

    [Fact]
    public async Task CreateComposedHabitAsync_materializes_everything_in_one_transaction()
    {
        await using var fx = new DbFixture();
        var svc = new ComposedHabitService(fx.Factory, fx.Clock, new RecordingEventBus());
        var nodeId = Guid.NewGuid();
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Code = "tazze", Name = "Tazze", IsOfficial = false };
        var scale = new ScaleTemplate { Id = Guid.NewGuid(), Code = "energia-3", Name = "Energia",
            MinValue = 1, MaxValue = 3, IsOfficial = false,
            Anchors = [new ScaleAnchor { Value = 1, Label = "Bassa" }, new ScaleAnchor { Value = 3, Label = "Alta" }] };
        var metric = new Old.MetricDefinition { Id = Guid.NewGuid(), HabitNodeId = nodeId, Name = "Tazze",
            Type = MetricType.Decimal, UnitOfMeasureId = unit.Id, SortOrder = 0 };
        var request = new ComposedHabitRequest(
            Node: new Old.HabitNode { Id = nodeId, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Tè", Color = "#123456" },
            Config: new Old.HabitConfig { Id = Guid.NewGuid(), HabitNodeId = nodeId, Repeatable = true,
                ScheduleType = ScheduleType.SpecificDays, ScheduleDaysJson = """["Mon","Fri"]""",
                StreakMode = StreakMode.Weekly, StreakRecovery = StreakRecovery.None,
                SeriesLabelsJson = """["Mattina","Sera"]""" },
            Metrics: [metric],
            Segments: [new Old.SegmentDefinition { Id = Guid.NewGuid(), HabitNodeId = nodeId, Name = "Work", IsRest = false, SortOrder = 0 }],
            Goal: new Goal { Id = Guid.NewGuid(), HabitNodeId = nodeId, Name = "Tè",
                ElementId = metric.Id, TargetValue = 3, PeriodType = GoalPeriodType.Open },
            NewUnits: [unit],
            NewScales: [scale],
            UiPrefs: new HabitUiPrefs { JournalGesture = JournalPrimaryGesture.QuickNote });

        var id = await svc.CreateComposedHabitAsync(request);

        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.UnitsOfMeasure.AnyAsync(u => u.Code == "tazze")).Should().BeTrue();
        (await db.ScaleTemplates.AnyAsync(s => s.Code == "energia-3")).Should().BeTrue();
        (await db.HabitBlocks.Include(l => l.Block.Elements).SingleAsync(l => l.HabitNodeId == id)).Block.Elements.Should().ContainSingle().Which.Name.Should().Be("Work");
        (await db.Goals.SingleAsync(g => g.HabitNodeId == id)).TargetValue.Should().Be(3);
        var node = await db.HabitNodes.SingleAsync(n => n.Id == id);
        HabitUiPrefsJson.Deserialize(node.UiPrefsJson).JournalGesture.Should().Be(JournalPrimaryGesture.QuickNote);
    }

    [Fact]
    public async Task CreateComposedHabitAsync_with_minimal_request_behaves_as_before()
    {
        // Compat: i 3 argomenti storici bastano (default null sui nuovi) — il call site legacy compila e crea solo nodo+config+metriche.
        await using var fx = new DbFixture();
        var svc = new ComposedHabitService(fx.Factory, fx.Clock, new RecordingEventBus());
        var nodeId = Guid.NewGuid();
        var id = await svc.CreateComposedHabitAsync(new ComposedHabitRequest(
            new Old.HabitNode { Id = nodeId, NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "A", Color = "#000000" },
            new Old.HabitConfig { Id = Guid.NewGuid(), HabitNodeId = nodeId }, []));
        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.HabitNodes.AnyAsync(n => n.Id == id)).Should().BeTrue();
        (await db.Goals.AnyAsync(g => g.HabitNodeId == id)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateComposedHabitAsync_two_new_scales_sharing_a_label_share_one_tag()
    {
        await using var fx = new DbFixture();
        var nodeId = Guid.NewGuid();
        ScaleTemplate Sc(string code) => new() { Id = Guid.NewGuid(), Code = code, Name = code, MinValue = 1, MaxValue = 3,
            Anchors = [new ScaleAnchor { Value = 1, Label = "Bene" }] };
        var request = new ComposedHabitRequest(
            Node: new Old.HabitNode { Id = nodeId, NodeType = NodeType.Habit, HabitType = HabitType.State, Name = "S", Color = "#123456" },
            Config: null, Metrics: [], NewScales: [Sc("a"), Sc("b")]);

        await new ComposedHabitService(fx.Factory, fx.Clock, new RecordingEventBus()).CreateComposedHabitAsync(request);

        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.Tags.CountAsync(t => t.Name == "bene")).Should().Be(1);
        (await db.ScaleAnchors.Where(a => a.Label == "Bene").Select(a => a.TagId).Distinct().CountAsync()).Should().Be(1);
    }

    private static (Old.HabitNode Node, Old.MetricDefinition Metric, ScaleTemplate Scale) ScaleRequest(
        int min, int max, ScalePrecision precision, params (int Value, string? Label)[] anchors)
    {
        var nodeId = Guid.NewGuid();
        var scale = new ScaleTemplate
        {
            Id = Guid.NewGuid(), Code = "sparsa", Name = "Sparsa", MinValue = min, MaxValue = max, Precision = precision,
            Anchors = anchors.Select(a => new ScaleAnchor { Id = Guid.NewGuid(), Value = a.Value, Label = a.Label }).ToList(),
        };
        var node = new Old.HabitNode { Id = nodeId, NodeType = NodeType.Habit, HabitType = HabitType.State, Name = "Umore", Color = "#808080" };
        var metric = new Old.MetricDefinition { Id = Guid.NewGuid(), HabitNodeId = nodeId, Name = "Umore", Type = MetricType.Integer, ScaleTemplateId = scale.Id };
        return (node, metric, scale);
    }

    [Fact]
    public async Task A_staged_scale_keeps_its_scattered_anchors_tags_and_precision_and_its_metric_is_decimal()
    {
        await using var fx = new DbFixture();
        var (node, metric, scale) = ScaleRequest(-5, 5, ScalePrecision.Decimal, (-5, "Giu"), (0, "Meh"), (5, "Su"));

        await new ComposedHabitService(fx.Factory, fx.Clock, new RecordingEventBus()).CreateComposedHabitAsync(
            new ComposedHabitRequest(node, null, new[] { metric }, NewScales: new[] { scale }));

        await using var db = await fx.Factory.CreateDbContextAsync();
        var saved = await db.ScaleTemplates.Include(s => s.Anchors).SingleAsync(s => s.Id == scale.Id);
        saved.Precision.Should().Be(ScalePrecision.Decimal);
        saved.Anchors.OrderBy(a => a.Value).Select(a => (a.Value, a.Label)).Should().Equal((-5, "Giu"), (0, "Meh"), (5, "Su"));
        saved.Anchors.Should().OnlyContain(a => a.TagId != null);
        (await db.Elements.SingleAsync(m => m.Id == metric.Id)).Kind.Should().Be(ElementKind.Rating);
    }

    [Fact]
    public async Task A_staged_scale_with_a_bad_shape_is_refused_and_nothing_is_saved()
    {
        await using var fx = new DbFixture();
        var (node, metric, scale) = ScaleRequest(1, 5, ScalePrecision.Integer, (1, "a"), (9, "b"));

        var act = async () => await new ComposedHabitService(fx.Factory, fx.Clock, new RecordingEventBus()).CreateComposedHabitAsync(
            new ComposedHabitRequest(node, null, new[] { metric }, NewScales: new[] { scale }));

        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("anchor-outside*");
        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.HabitNodes.FindAsync(node.Id)).Should().BeNull();
    }
}
