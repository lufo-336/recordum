using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.Data.Tests.Recordings;
using Recordum.Plugins.Contracts.Events;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Integration;

public sealed class ComposedHabitServiceTests : IAsyncLifetime
{
    private readonly RecordingDb _db = new();
    private ComposedHabitService _sut = null!;

    public Task InitializeAsync()
    {
        _sut = new ComposedHabitService(_db.Fx.Factory, _db.Bus);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    private static Old.HabitNode Node(string name = "Tè") => new() { Id = Guid.NewGuid(), NodeType = NodeType.Habit, Name = name, Color = "#123456" };

    private static ElementSpec Quantity(string name, Guid? unit = null) => new(Guid.NewGuid(), ElementKind.Quantity, 0) { Name = name, UnitId = unit };

    private static ScaleTemplate Scale(string code, int min, int max, ScalePrecision precision, params (int Value, string? Label)[] anchors) => new()
    {
        Id = Guid.NewGuid(), Code = code, Name = code, MinValue = min, MaxValue = max, Precision = precision,
        Anchors = [.. anchors.Select(a => new ScaleAnchor { Id = Guid.NewGuid(), Value = a.Value, Label = a.Label })],
    };

    [Fact]
    public async Task Everything_composed_is_written_together()
    {
        var node = Node();
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Code = "tazze", Name = "Tazze" };
        var scale = Scale("energia-3", 1, 3, ScalePrecision.Integer, (1, "Bassa"), (3, "Alta"));
        var cups = Quantity("Tazze", unit.Id) with { HasDecimals = true, IsCounted = true, Step = 0.5m };
        var content = new HabitContent(
            [cups, new ElementSpec(Guid.NewGuid(), ElementKind.Rating, 1) { Name = "Energia", ScaleId = scale.Id }],
            [new BlockSpec(Guid.NewGuid(), "Giro", BlockRepeat.Free, null, 2, [new ElementSpec(Guid.NewGuid(), ElementKind.Time, 0) { Name = "Work" }])]);

        var id = await _sut.CreateComposedHabitAsync(new ComposedHabitRequest(node,
            new Old.HabitConfig
            {
                Id = Guid.NewGuid(), HabitNodeId = node.Id, Repeatable = true, ScheduleType = ScheduleType.SpecificDays, ScheduleDaysJson = """["Mon","Fri"]""",
                StreakMode = StreakMode.Weekly, SeriesLabelsJson = """["Mattina","Sera"]""",
            },
            content,
            new Goal { Id = Guid.NewGuid(), HabitNodeId = node.Id, Name = "Tè", ElementId = cups.Id, TargetValue = 3, PeriodType = GoalPeriodType.Open },
            [unit], [scale], new HabitUiPrefs { JournalGesture = JournalPrimaryGesture.QuickNote }));

        id.Should().Be(node.Id);
        (await _db.Content.GetAsync(id)).Should().BeEquivalentTo(content, o => o.WithStrictOrdering().For(c => c.Loose).Exclude(e => e.UnitNature));
        await using var db = await _db.Fx.Factory.CreateDbContextAsync();
        var saved = await db.HabitNodes.AsNoTracking().SingleAsync(n => n.Id == id);
        (saved.Name, saved.HabitType).Should().Be(("Tè", HabitType.Counter));
        HabitUiPrefsJson.Deserialize(saved.UiPrefsJson).JournalGesture.Should().Be(JournalPrimaryGesture.QuickNote);
        var rules = await db.HabitConfigs.AsNoTracking().SingleAsync(c => c.HabitNodeId == id);
        (rules.Repeatable, rules.ScheduleDaysJson, rules.StreakMode, rules.SeriesLabelsJson).Should().Be((true, """["Mon","Fri"]""", StreakMode.Weekly, """["Mattina","Sera"]"""));
        var goal = await db.Goals.AsNoTracking().SingleAsync(g => g.HabitNodeId == id);
        (goal.TargetValue, goal.ElementId).Should().Be((3, cups.Id));
        (await db.UnitsOfMeasure.AnyAsync(u => u.Code == "tazze") && await db.ScaleTemplates.AnyAsync(s => s.Code == "energia-3")).Should().BeTrue();
        _db.Bus.Published.OfType<HabitCreatedPayload>().Should().ContainSingle().Which.HabitNodeId.Should().Be(id);
    }

    [Fact]
    public async Task The_shortest_habit_is_a_name()
    {
        var id = await _sut.CreateComposedHabitAsync(new ComposedHabitRequest(Node(), null, HabitContent.Empty));

        await using var db = await _db.Fx.Factory.CreateDbContextAsync();
        (await db.HabitNodes.SingleAsync(n => n.Id == id)).HabitType.Should().Be(HabitType.Action);
        (await db.Goals.AnyAsync() || await db.Elements.AnyAsync() || await db.Blocks.AnyAsync()).Should().BeFalse();
    }

    /// <summary>Il creatore può portare un blocco della libreria: si usa com'è adesso, non com'era quando il modello è stato salvato.</summary>
    [Fact]
    public async Task A_block_that_is_there_is_used_as_it_is_now()
    {
        var kg = Field.Number("Carico");
        var bench = await _db.AddAsync(HabitRecipe.Done("Panca").WithBlock("Serie", kg));
        var (node, gone) = (Node("Squat"), Quantity("Ripetizioni"));
        var asSaved = new BlockSpec(bench.Blocks[0], "Vecchio nome", BlockRepeat.Once, null, 3, [Quantity("Peso") with { Id = kg.Id }, gone with { SortOrder = 1 }]);

        await _sut.CreateComposedHabitAsync(new ComposedHabitRequest(node, null, new HabitContent([], [asSaved]),
            new Goal { Id = Guid.NewGuid(), HabitNodeId = node.Id, Name = "Cento", ElementId = gone.Id, TargetValue = 100, PeriodType = GoalPeriodType.Open }));

        var block = (await _db.Content.GetAsync(node.Id)).Blocks.Should().ContainSingle().Subject;
        (block.Name, block.Repeat, block.SortOrder, Fields: string.Join(',', block.Elements.Select(e => e.Name))).Should().Be(("Serie", BlockRepeat.Free, 3, "Carico"));
        (await _db.ReadAsync(db => db.Goals.CountAsync())).Should().Be(0, "l'obiettivo contava un valore che il blocco non ha più");
    }

    [Fact]
    public async Task A_content_a_habit_cannot_have_is_refused_and_nothing_is_saved()
    {
        var node = Node();
        var content = new HabitContent([new ElementSpec(Guid.NewGuid(), ElementKind.Elapsed, 0), Quantity("Tazze") with { SortOrder = 1 }], []);

        (await _sut.Invoking(s => s.CreateComposedHabitAsync(new ComposedHabitRequest(node, null, content)).AsTask()).Should().ThrowAsync<HabitContentException>())
            .Which.Problems.Should().NotBeEmpty();

        (await _db.ReadAsync(db => db.HabitNodes.CountAsync())).Should().Be(0);
        _db.Bus.Published.Should().BeEmpty();
    }

    /// <summary>Due elementi con lo stesso id fanno fallire il salvataggio a metà: non deve restare niente.</summary>
    [Fact]
    public async Task A_failure_while_saving_leaves_nothing()
    {
        var twice = Quantity("A");

        await _sut.Invoking(s => s.CreateComposedHabitAsync(new ComposedHabitRequest(Node(), null, new HabitContent([twice, twice with { Name = "B", SortOrder = 1 }], []))).AsTask())
            .Should().ThrowAsync<Exception>();

        (await _db.ReadAsync(db => db.HabitNodes.CountAsync())).Should().Be(0);
    }

    [Fact]
    public async Task Two_new_scales_sharing_a_label_share_one_tag()
    {
        await _sut.CreateComposedHabitAsync(new ComposedHabitRequest(Node(), null, HabitContent.Empty,
            NewScales: [Scale("a", 1, 3, ScalePrecision.Integer, (1, "Bene")), Scale("b", 1, 3, ScalePrecision.Integer, (1, "Bene"))]));

        await using var db = await _db.Fx.Factory.CreateDbContextAsync();
        (await db.Tags.CountAsync(t => t.Name == "bene")).Should().Be(1);
        (await db.ScaleAnchors.Where(a => a.Label == "Bene").Select(a => a.TagId).Distinct().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_new_scale_keeps_its_scattered_anchors_tags_and_precision()
    {
        var scale = Scale("sparsa", -5, 5, ScalePrecision.Decimal, (-5, "Giu"), (0, "Meh"), (5, "Su"));

        await _sut.CreateComposedHabitAsync(new ComposedHabitRequest(Node(), null, HabitContent.Empty, NewScales: [scale]));

        await using var db = await _db.Fx.Factory.CreateDbContextAsync();
        var saved = await db.ScaleTemplates.Include(s => s.Anchors).SingleAsync(s => s.Id == scale.Id);
        saved.Precision.Should().Be(ScalePrecision.Decimal);
        saved.Anchors.OrderBy(a => a.Value).Select(a => (a.Value, a.Label)).Should().Equal((-5, "Giu"), (0, "Meh"), (5, "Su"));
        saved.Anchors.Should().OnlyContain(a => a.TagId != null);
    }

    [Fact]
    public async Task A_new_scale_with_a_bad_shape_is_refused_and_nothing_is_saved()
    {
        var bad = Scale("sparsa", 1, 5, ScalePrecision.Integer, (1, "a"), (9, "b"));

        (await _sut.Invoking(s => s.CreateComposedHabitAsync(new ComposedHabitRequest(Node(), null, HabitContent.Empty, NewScales: [bad])).AsTask())
            .Should().ThrowAsync<InvalidOperationException>()).WithMessage("anchor-outside*");

        (await _db.ReadAsync(db => db.HabitNodes.CountAsync())).Should().Be(0);
    }
}
