using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Integration;

/// <summary>Un gruppo salvato come modello (principio 8, spec della direzione visiva §6.3): torna la stessa composizione,
/// figlia per figlia, e niente di ciò che si è registrato.</summary>
public class GroupTemplateTests
{
    private static HabitTemplateService Sut(DbFixture fx, IHabitNodeService? nodes = null) => new(
        fx.Factory, fx.Clock, fx.PluginContext, nodes ?? Nodes(fx),
        new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new RecordingEventBus()),
        new HabitUiPrefsService(fx.Factory), NullLogger<HabitTemplateService>.Instance);

    private static HabitNodeService Nodes(DbFixture fx) =>
        new(fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, new RecordingEventBus());

    private static HabitNode Habit(Guid parent, string name, HabitType type, int order) => new()
    {
        Id = Guid.NewGuid(), ParentId = parent, NodeType = NodeType.Habit, HabitType = type, Name = name, Color = "#0EA5E9", Icon = "dumbbell", SortOrder = order,
    };

    private static HabitNode Group(Guid? parent, string name, int order = 0) => new()
    {
        Id = Guid.NewGuid(), ParentId = parent, NodeType = NodeType.Group, Name = name, Color = "#16A34A", SortOrder = order,
    };

    private static async Task<HabitNode> SeedGymAsync(DbFixture fx)
    {
        await using var db = await fx.Factory.CreateDbContextAsync();
        var gym = Group(null, "Palestra");
        gym.Description = "Tre giorni a settimana";
        gym.ResetTime = new TimeOnly(4, 30);

        var bench = Habit(gym.Id, "Panca", HabitType.Counter, 0);
        bench.Description = "Bilanciere";
        bench.UiPrefsJson = HabitUiPrefsJson.Serialize(new HabitUiPrefs { KeyFigure = "total", Strip = HomeStrip.Days14, OpenColumns = ["Cronologia"] });
        var plates = new UnitOfMeasure { Id = Guid.NewGuid(), Code = "dischi", Name = "dischi", Symbol = "ds" };
        var reps = new Element { Id = Guid.NewGuid(), HabitNodeId = bench.Id, Name = "Ripetizioni", Kind = ElementKind.Quantity, SortOrder = 0 };
        var load = new Element { Id = Guid.NewGuid(), HabitNodeId = bench.Id, Name = "Carico", Kind = ElementKind.Quantity, HasDecimals = true, SortOrder = 1, UnitOfMeasureId = plates.Id };

        var pain = Habit(gym.Id, "Dolore", HabitType.State, 1);
        var scale = new ScaleTemplate { Id = Guid.NewGuid(), Code = "dolore-mio", Name = "Dolore mio", MinValue = 0, MaxValue = 4 };
        var level = new Element { Id = Guid.NewGuid(), HabitNodeId = pain.Id, Name = "Livello", Kind = ElementKind.Rating, ScaleTemplateId = scale.Id };

        var warm = Group(gym.Id, "Riscaldamento", 2);
        var rope = Habit(warm.Id, "Corda", HabitType.Action, 0);
        var retired = Habit(gym.Id, "Vecchia scheda", HabitType.Action, 3);
        retired.IsArchived = true;
        var trashed = Habit(gym.Id, "Sbagliata", HabitType.Action, 4);
        trashed.DeletedAt = fx.Clock.UtcNow.UtcDateTime;

        db.AddRange(gym, bench, plates, reps, load, pain, scale, level, warm, rope, retired, trashed);
        db.AddRange(
            new ScaleAnchor { Id = Guid.NewGuid(), ScaleTemplateId = scale.Id, Value = 0, Label = "niente" },
            new ScaleAnchor { Id = Guid.NewGuid(), ScaleTemplateId = scale.Id, Value = 4, Label = "fortissimo" },
            new HabitConfig
            {
                Id = Guid.NewGuid(), HabitNodeId = bench.Id, ScheduleType = ScheduleType.SpecificDays, ScheduleDaysJson = """["Mon","Thu"]""",
                StreakMode = StreakMode.Daily, StreakRecovery = StreakRecovery.GraceDay, Repeatable = true, SeriesLabelsJson = """["Riscaldamento","Pesante"]""",
                HasIntegratedTimer = true, TimerMode = TimerMode.Session, SessionBaseTimer = true, TimerTargetSeconds = 1500, NoteMarkerColor = "#DC2626",
            },
            new HabitConfig { Id = Guid.NewGuid(), HabitNodeId = rope.Id, ScheduleType = ScheduleType.Monthly, ScheduleMonthlyDaysJson = "[1,15]" },
            new SegmentDefinition { Id = Guid.NewGuid(), HabitNodeId = bench.Id, Name = "Recupero", IsRest = true, SortOrder = 0, Color = "#DC2626", DurationSeconds = 90 },
            new Goal { Id = Guid.NewGuid(), HabitNodeId = bench.Id, Name = "Un quintale", ElementId = load.Id, TargetValue = 100, PeriodType = GoalPeriodType.Rolling, RollingDays = 30 },
            new Completion { Id = Guid.NewGuid(), HabitNodeId = bench.Id, CompletedAtMs = fx.Clock.UtcNowMs });
        await db.SaveChangesAsync();
        return gym;
    }

    [Fact]
    public async Task A_group_comes_back_whole_and_empty_of_history()
    {
        await using var fx = new DbFixture();
        var gym = await SeedGymAsync(fx);
        var sut = Sut(fx);

        var template = await sut.CreateFromNodeAsync(gym.Id);
        var copy = await sut.InstantiateAsync(template, parentId: null);

        await using var db = await fx.Factory.CreateDbContextAsync();
        var saved = await db.HabitTemplates.AsNoTracking().SingleAsync(t => t.Id == template);
        (saved.Name, saved.Description, saved.IsOfficial).Should().Be(("Palestra", "Tre giorni a settimana", false));

        var root = await db.HabitNodes.AsNoTracking().SingleAsync(n => n.Id == copy);
        (root.Name, root.NodeType, root.Color, root.ResetTime, root.Description)
            .Should().Be(("Palestra", NodeType.Group, "#16A34A", new TimeOnly(4, 30), "Tre giorni a settimana"));
        var children = await db.HabitNodes.AsNoTracking().Where(n => n.ParentId == copy).OrderBy(n => n.SortOrder).ToListAsync();
        children.Select(c => c.Name).Should().Equal("Panca", "Dolore", "Riscaldamento");   // archiviata e cestinata restano fuori

        var bench = children[0];
        (bench.HabitType, bench.Color, bench.Icon, bench.Description).Should().Be((HabitType.Counter, "#0EA5E9", "dumbbell", "Bilanciere"));
        var prefs = HabitUiPrefsJson.Deserialize(bench.UiPrefsJson);
        (prefs.KeyFigure, prefs.Strip, prefs.OpenColumns).Should().Be(("total", HomeStrip.Days14, null));
        var cfg = await db.HabitConfigs.AsNoTracking().SingleAsync(c => c.HabitNodeId == bench.Id);
        (cfg.ScheduleType, cfg.ScheduleDaysJson, cfg.StreakRecovery, cfg.Repeatable, cfg.SeriesLabelsJson)
            .Should().Be((ScheduleType.SpecificDays, """["Mon","Thu"]""", StreakRecovery.GraceDay, true, """["Riscaldamento","Pesante"]"""));
        (cfg.HasIntegratedTimer, cfg.TimerMode, cfg.SessionBaseTimer, cfg.TimerTargetSeconds, cfg.NoteMarkerColor)
            .Should().Be((true, TimerMode.Session, true, 1500, "#DC2626"));
        var metrics = await db.Elements.AsNoTracking().Include(m => m.UnitOfMeasure).Where(m => m.HabitNodeId == bench.Id).OrderBy(m => m.SortOrder).ToListAsync();
        metrics.Select(m => (m.Name, m.Kind, m.HasDecimals, m.UnitOfMeasure?.Code)).Should()
            .Equal(("Ripetizioni", ElementKind.Quantity, false, null), ("Carico", ElementKind.Quantity, true, "dischi"));
        var segment = await db.SegmentDefinitions.AsNoTracking().SingleAsync(s => s.HabitNodeId == bench.Id);
        (segment.Name, segment.IsRest, segment.Color, segment.DurationSeconds).Should().Be(("Recupero", true, "#DC2626", 90));
        var goal = await db.Goals.AsNoTracking().SingleAsync(g => g.HabitNodeId == bench.Id);
        (goal.Name, goal.TargetValue, goal.PeriodType, goal.RollingDays, goal.ElementId)
            .Should().Be(("Un quintale", 100m, GoalPeriodType.Rolling, 30, metrics[1].Id));   // la metrica sua, non la prima
        (await db.Completions.CountAsync(c => c.HabitNodeId == bench.Id)).Should().Be(0);

        var level = await db.Elements.AsNoTracking().Include(m => m.ScaleTemplate).SingleAsync(m => m.HabitNodeId == children[1].Id);
        level.ScaleTemplate!.Code.Should().Be("dolore-mio");
        var rope = await db.HabitNodes.AsNoTracking().SingleAsync(n => n.ParentId == children[2].Id);
        rope.Name.Should().Be("Corda");
        (await db.HabitConfigs.AsNoTracking().SingleAsync(c => c.HabitNodeId == rope.Id)).ScheduleMonthlyDaysJson.Should().Be("[1,15]");
    }

    [Fact]
    public async Task Its_own_units_and_scales_travel_with_it()
    {
        await using var fx = new DbFixture();
        var gym = await SeedGymAsync(fx);
        var id = await Sut(fx).CreateFromNodeAsync(gym.Id);
        var template = (await Sut(fx).GetAsync(id))!;

        // Un altro archivio: il modello ci arriva con l'unione, l'unità e la scala no.
        await using var other = new DbFixture();
        await Sut(other).CreateAsync(template);
        await Sut(other).InstantiateAsync(id, parentId: null);

        await using var after = await other.Factory.CreateDbContextAsync();
        (await after.UnitsOfMeasure.AsNoTracking().SingleAsync(u => u.Code == "dischi")).Symbol.Should().Be("ds");
        var scale = await after.ScaleTemplates.AsNoTracking().Include(s => s.Anchors).SingleAsync(s => s.Code == "dolore-mio");
        (scale.Name, scale.MinValue, scale.MaxValue).Should().Be(("Dolore mio", 0, 4));
        scale.Anchors.OrderBy(a => a.Value).Select(a => (a.Value, a.Label)).Should().Equal((0, "niente"), (4, "fortissimo"));
    }

    [Theory]
    [InlineData(GoalPeriodType.Fixed)]   // le date di un traguardo passato non si riusano
    [InlineData(GoalPeriodType.Open)]
    public async Task A_goal_without_a_field_stays_without_one_and_dated_goals_stay_out(GoalPeriodType period)
    {
        await using var fx = new DbFixture();
        var group = Group(null, "Letture");
        var book = Habit(group.Id, "Libro", HabitType.Counter, 0);
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.AddRange(group, book,
                new Element { Id = Guid.NewGuid(), HabitNodeId = book.Id, Name = "Pagine", Kind = ElementKind.Quantity },
                new Goal
                {
                    Id = Guid.NewGuid(), HabitNodeId = book.Id, Name = "Libro", TargetValue = 12, PeriodType = period,
                    PeriodStart = period == GoalPeriodType.Fixed ? new DateOnly(2026, 1, 1) : null,
                    PeriodEnd = period == GoalPeriodType.Fixed ? new DateOnly(2026, 12, 31) : null,
                });
            await db.SaveChangesAsync();
        }
        var sut = Sut(fx);

        var copy = await sut.InstantiateAsync(await sut.CreateFromNodeAsync(group.Id), parentId: null);

        await using var after = await fx.Factory.CreateDbContextAsync();
        var child = await after.HabitNodes.AsNoTracking().SingleAsync(n => n.ParentId == copy);
        var goals = await after.Goals.AsNoTracking().Where(g => g.HabitNodeId == child.Id).ToListAsync();
        if (period == GoalPeriodType.Fixed) goals.Should().BeEmpty();
        else goals.Should().ContainSingle().Which.ElementId.Should().BeNull();
    }

    private static async Task SetGoalAsync(DbFixture fx, Guid group, int? required, params string[]? counted)
    {
        await using var db = await fx.Factory.CreateDbContextAsync();
        var ids = await db.HabitNodes.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(n => n.Name, n => n.Id);
        db.Goals.Add(new Goal
        {
            Id = Guid.NewGuid(), HabitNodeId = group, Name = "Allenarsi", TargetValue = 1, PeriodType = GoalPeriodType.Rolling, RollingDays = 1,
            RequiredCount = required, CountedHabitsJson = counted is null ? null : GroupGoalRule.WriteHabits([.. counted.Select(n => ids[n])]),
        });
        await db.SaveChangesAsync();
    }

    /// <summary>L'obiettivo di un gruppo dice quali abitudini contano: nella copia sono le copie, non quelle di partenza.</summary>
    [Fact]
    public async Task The_goal_of_a_group_counts_the_habits_of_the_copy()
    {
        await using var fx = new DbFixture();
        var gym = await SeedGymAsync(fx);
        await SetGoalAsync(fx, gym.Id, 1, "Corda", "Panca", "Vecchia scheda");   // l'archiviata non entra nel modello
        var sut = Sut(fx);
        var template = await sut.CreateFromNodeAsync(gym.Id);

        var copies = new[] { await sut.InstantiateAsync(template, parentId: null), await sut.InstantiateAsync(template, parentId: null) };

        await using var db = await fx.Factory.CreateDbContextAsync();
        foreach (var copy in copies)
        {
            var bench = await db.HabitNodes.AsNoTracking().SingleAsync(n => n.ParentId == copy && n.Name == "Panca");
            var warm = await db.HabitNodes.AsNoTracking().SingleAsync(n => n.ParentId == copy && n.Name == "Riscaldamento");
            var rope = await db.HabitNodes.AsNoTracking().SingleAsync(n => n.ParentId == warm.Id);
            var goal = await db.Goals.AsNoTracking().SingleAsync(g => g.HabitNodeId == copy);
            (goal.Name, goal.TargetValue, goal.RollingDays, goal.RequiredCount).Should().Be(("Allenarsi", 1m, 1, 1));
            GroupGoalRule.ReadHabits(goal.CountedHabitsJson).Should().BeEquivalentTo([bench.Id, rope.Id]);
        }
    }

    [Fact]
    public async Task A_group_goal_without_choices_stays_without_them_and_a_subgroup_keeps_its_own()
    {
        await using var fx = new DbFixture();
        var gym = await SeedGymAsync(fx);
        await SetGoalAsync(fx, gym.Id, 2, null);
        Guid warmId;
        await using (var db = await fx.Factory.CreateDbContextAsync()) warmId = (await db.HabitNodes.SingleAsync(n => n.Name == "Riscaldamento")).Id;
        await SetGoalAsync(fx, warmId, null, "Corda");
        var sut = Sut(fx);

        var copy = await sut.InstantiateAsync(await sut.CreateFromNodeAsync(gym.Id), parentId: null);

        await using var after = await fx.Factory.CreateDbContextAsync();
        var goal = await after.Goals.AsNoTracking().SingleAsync(g => g.HabitNodeId == copy);
        (goal.RequiredCount, goal.CountedHabitsJson).Should().Be((2, null), "«tutte» resta «tutte», anche per quelle che si aggiungeranno");
        var warm = await after.HabitNodes.AsNoTracking().SingleAsync(n => n.ParentId == copy && n.NodeType == NodeType.Group);
        var rope = await after.HabitNodes.AsNoTracking().SingleAsync(n => n.ParentId == warm.Id);
        GroupGoalRule.ReadHabits((await after.Goals.AsNoTracking().SingleAsync(g => g.HabitNodeId == warm.Id)).CountedHabitsJson).Should().Equal(rope.Id);
    }

    [Fact]
    public async Task A_renamed_template_gives_its_new_name_and_an_official_one_keeps_its_own()
    {
        await using var fx = new DbFixture();
        var gym = await SeedGymAsync(fx);
        var sut = Sut(fx);
        var template = await sut.CreateFromNodeAsync(gym.Id);
        await sut.UpdateAsync(template, t => t.Name = "Palestra, settimana B");

        var copy = await sut.InstantiateAsync(template, parentId: gym.Id);

        await using var db = await fx.Factory.CreateDbContextAsync();
        var root = await db.HabitNodes.AsNoTracking().SingleAsync(n => n.Id == copy);
        (root.Name, root.ParentId).Should().Be(("Palestra, settimana B", gym.Id));
        (await db.HabitNodes.AsNoTracking().CountAsync(n => n.ParentId == copy)).Should().Be(3);
    }

    [Fact]
    public async Task A_failure_halfway_leaves_no_half_group_in_sight()
    {
        await using var fx = new DbFixture();
        var gym = await SeedGymAsync(fx);
        var template = await Sut(fx).CreateFromNodeAsync(gym.Id);

        var act = async () => await Sut(fx, new FailsAt(Nodes(fx), 3)).InstantiateAsync(template, parentId: null);

        await act.Should().ThrowAsync<IOException>();
        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.HabitNodes.AsNoTracking().Where(n => n.ParentId == null).Select(n => n.Id).ToListAsync()).Should().Equal(gym.Id);
    }

    [Fact]
    public async Task An_unknown_node_is_an_error()
    {
        await using var fx = new DbFixture();
        var act = async () => await Sut(fx).CreateFromNodeAsync(Guid.NewGuid());
        await act.Should().ThrowAsync<HabitNodeNotFoundException>();
    }

    /// <summary>Il servizio vero, che si guasta alla n-esima creazione.</summary>
    private sealed class FailsAt(IHabitNodeService inner, int nth) : IHabitNodeService
    {
        private int _calls;
        public ValueTask<Guid> CreateAsync(Old.HabitNode draft, CancellationToken ct = default) =>
            ++_calls == nth ? throw new IOException("disco pieno") : inner.CreateAsync(draft, ct);
        public ValueTask SoftDeleteAsync(Guid id, CancellationToken ct = default) => inner.SoftDeleteAsync(id, ct);
        public ValueTask UpdateAsync(Guid id, Action<Old.HabitNode> mutate, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask MoveAsync(Guid id, Guid? newParentId, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask MoveAndReorderAsync(Guid id, Guid? newParentId, Guid? anchorSiblingId, bool placeAfter, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask RestoreAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask<Old.HabitNode?> GetAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask SetPinScopeAsync(Guid id, PinScope scope, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask SetArchivedAsync(Guid id, bool archived, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
