using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Sync;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Bridge;

/// <summary>Il doppio binario (piano, D1): quello che le schermate di oggi scrivono coi tipi, i campi e il cronometro è già il contenuto nuovo.</summary>
public class ContentSettlerTests
{
    private static readonly Guid Km = Guid.Parse("00000001-0000-0000-0000-000000000014");

    private static HabitNodeService Nodes(DbFixture fx) => new(fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, new RecordingEventBus());

    private static HabitConfigService Configs(DbFixture fx) => new(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new RecordingEventBus());

    private static MetricDefinitionService Fields(DbFixture fx) => new(fx.Factory, fx.Clock, new RecordingEventBus());

    private static HabitContentService Content(DbFixture fx) => new(fx.Factory, fx.Clock, new RecordingEventBus());

    private static async Task<Guid> CreateAsync(DbFixture fx, HabitType type) =>
        await Nodes(fx).CreateAsync(new Old.HabitNode { NodeType = NodeType.Habit, HabitType = type, Name = "h" });

    private static async Task<string> SayAsync(DbFixture fx, Guid id) => Say(await Content(fx).GetAsync(id));

    /// <summary>«Time, Quantity(Km), +1»: il contenuto in una riga.</summary>
    private static string Say(HabitContent content) => string.Join(", ", content.Blocks
        .Select(b => (b.SortOrder, Text: $"[{string.Join(" ", b.Elements.Select(e => $"{e.Kind}({e.Name})"))}]"))
        .Concat(content.Loose.Select(e => (e.SortOrder, Text: e.IsCounted ? $"+{e.Step:0.##}" : e.Name is null ? $"{e.Kind}" : $"{e.Kind}({e.Name})")))
        .OrderBy(x => x.SortOrder).Select(x => x.Text));

    public static TheoryData<string, string> Recipes() => new()
    {
        { "Done", "" }, { "Tally", "+1" }, { "Sessions", "Time, Quantity(Pagine)" }, { "Intervals", "[Time(Lavoro) Time(Riposo)]" },
        { "Measures", "Quantity(Km), Time(Durata)" }, { "Sets", "Quantity(Ripetizioni)" }, { "Rated", "Rating(Umore)" }, { "Written", "Text" }, { "Abstaining", "Elapsed" },
    };

    private static HabitRecipe Recipe(string name, Guid scale) => name switch
    {
        "Done" => HabitRecipe.Done(),
        "Tally" => HabitRecipe.Tally(),
        "Sessions" => HabitRecipe.Sessions("Lettura", Field.Number("Pagine")),
        "Intervals" => HabitRecipe.Intervals("Corsa", "Lavoro", "Riposo"),
        "Measures" => HabitRecipe.Measures("Corsa", Field.Number("Km", Km), Field.Duration("Durata")),
        "Sets" => HabitRecipe.Sets("Panca", Field.Number("Ripetizioni")),
        "Rated" => HabitRecipe.Rated("Umore", Field.Rating("Umore", scale)),
        "Written" => HabitRecipe.Written(),
        _ => HabitRecipe.Abstaining(),
    };

    [Theory]
    [MemberData(nameof(Recipes))]
    public async Task Every_recipe_writes_the_content_of_its_type(string name, string expected)
    {
        await using var fx = new DbFixture();
        SeededHabit habit;
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            habit = Recipe(name, (await db.ScaleTemplates.FirstAsync()).Id).AddTo(db);
            await db.SaveChangesAsync();
        }

        (await SayAsync(fx, habit.Id)).Should().Be(expected);
        await AssertTwoRailsAsync(fx, habit.Id);
    }

    [Theory]
    [InlineData(HabitType.Action, "")]
    [InlineData(HabitType.Counter, "+1")]
    [InlineData(HabitType.Journal, "Text")]
    [InlineData(HabitType.Resistance, "Elapsed")]
    public async Task A_new_habit_is_born_with_its_content(HabitType type, string expected)
    {
        await using var fx = new DbFixture();

        var id = await CreateAsync(fx, type);

        (await SayAsync(fx, id)).Should().Be(expected);
        ContentRules.Problems(await Content(fx).GetAsync(id)).Should().BeEmpty();
        await AssertTwoRailsAsync(fx, id);
    }

    [Fact]
    public async Task The_first_field_takes_the_place_of_the_count_and_the_last_one_gives_it_back()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);

        var field = await Fields(fx).CreateAsync(new Old.MetricDefinition { HabitNodeId = id, Name = "Km", Type = MetricType.Decimal, UnitOfMeasureId = Km });
        (await SayAsync(fx, id)).Should().Be("Quantity(Km)");
        await AssertTwoRailsAsync(fx, id);

        await Fields(fx).DeleteAsync(field);
        (await SayAsync(fx, id)).Should().Be("+1");
        await AssertTwoRailsAsync(fx, id);
    }

    [Fact]
    public async Task Turning_the_timer_on_and_off_adds_and_takes_away_the_time_of_the_session()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);

        await Configs(fx).UpsertAsync(id, c => (c.HasIntegratedTimer, c.TimerMode) = (true, Old.TimerMode.Stopwatch));
        (await SayAsync(fx, id)).Should().Be("Time");
        await AssertTwoRailsAsync(fx, id);

        await Fields(fx).CreateAsync(new Old.MetricDefinition { HabitNodeId = id, Name = "Pagine", Type = MetricType.Integer });
        (await SayAsync(fx, id)).Should().Be("Time, Quantity(Pagine)", "il tempo viene prima dei campi");
        (await Fields(fx).ListByHabitAsync(id)).Should().ContainSingle("il tempo della sessione oggi non è un campo").Which.Name.Should().Be("Pagine");

        await Configs(fx).UpsertAsync(id, c => (c.HasIntegratedTimer, c.TimerMode) = (false, null));
        (await SayAsync(fx, id)).Should().Be("Quantity(Pagine)");
        await AssertTwoRailsAsync(fx, id);
    }

    [Fact]
    public async Task A_used_session_time_is_put_aside_and_comes_back_the_same()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        await Configs(fx).UpsertAsync(id, c => (c.HasIntegratedTimer, c.TimerMode) = (true, Old.TimerMode.Stopwatch));
        var time = (await Content(fx).GetAsync(id)).Loose.Single().Id;
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.AddRecord(id, fx.Clock.UtcNow, (time, 1500));
            await db.SaveChangesAsync();
        }

        await Configs(fx).UpsertAsync(id, c => (c.HasIntegratedTimer, c.TimerMode) = (false, null));
        (await SayAsync(fx, id)).Should().Be("+1");
        (await ElementAsync(fx, time))!.RemovedAt.Should().NotBeNull("ha un tempo registrato");

        await Configs(fx).UpsertAsync(id, c => (c.HasIntegratedTimer, c.TimerMode) = (true, Old.TimerMode.Countdown));
        (await Content(fx).GetAsync(id)).Loose.Should().ContainSingle().Which.Id.Should().Be(time);
    }

    [Fact]
    public async Task A_time_field_stays_a_field_when_the_timer_goes_on()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        await Fields(fx).CreateAsync(new Old.MetricDefinition { HabitNodeId = id, Name = "Durata", Type = MetricType.Seconds });

        await Configs(fx).UpsertAsync(id, c => (c.HasIntegratedTimer, c.TimerMode) = (true, Old.TimerMode.Stopwatch));

        var field = (await Fields(fx).ListByHabitAsync(id)).Should().ContainSingle().Subject;
        (field.Name, field.Type, field.UnitOfMeasureId, field.UnitOfMeasure?.Code).Should().Be(("Durata", MetricType.Seconds, OldComposition.MinutesId, "minutes"));
        await AssertTwoRailsAsync(fx, id);
    }

    [Fact]
    public async Task Intervals_are_the_rounds_of_a_block()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        await Configs(fx).UpsertAsync(id, c => (c.HasIntegratedTimer, c.TimerMode, c.SessionBaseTimer) = (true, Old.TimerMode.Session, true));
        var work = new Old.SegmentDefinition { Name = "Lavoro" };

        await Configs(fx).AddSegmentAsync(id, work);
        (await SayAsync(fx, id)).Should().Be("[Time(Lavoro)]");
        await AssertTwoRailsAsync(fx, id);

        await Configs(fx).RemoveSegmentAsync(work.Id);
        (await SayAsync(fx, id)).Should().Be("Time", "senza intervalli resta una sessione");
    }

    [Fact]
    public async Task A_habit_that_becomes_another_one_changes_content()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Action);

        await Nodes(fx).UpdateAsync(id, n => n.HabitType = HabitType.Resistance);
        (await SayAsync(fx, id)).Should().Be("Elapsed");

        await Nodes(fx).UpdateAsync(id, n => n.HabitType = HabitType.Journal);
        (await SayAsync(fx, id)).Should().Be("Text");
        await AssertTwoRailsAsync(fx, id);
    }

    [Fact]
    public async Task With_sync_joined_nothing_is_deleted_for_good()
    {
        await using var fx = new DbFixture();
        await new AppSettingService(fx.Factory, fx.Clock, NullLogger<AppSettingService>.Instance).SetAsync(SyncService.JoinedSettingKey, "true");
        var id = await CreateAsync(fx, HabitType.Counter);
        var counted = (await Content(fx).GetAsync(id)).Loose.Single().Id;
        var field = await Fields(fx).CreateAsync(new Old.MetricDefinition { HabitNodeId = id, Name = "Km", Type = MetricType.Decimal });

        await Fields(fx).DeleteAsync(field);

        (await ElementAsync(fx, field))!.RemovedAt.Should().NotBeNull("l'altro dispositivo può averci già registrato sopra");
        (await Content(fx).GetAsync(id)).Loose.Should().ContainSingle().Which.Id.Should().Be(counted, "torna la quantità di prima, non una nuova");
    }

    private static async Task<Element?> ElementAsync(DbFixture fx, Guid id)
    {
        await using var db = await fx.Factory.CreateDbContextAsync();
        return await db.Elements.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id);
    }

    /// <summary>Il tipo e il cronometro salvati sono quelli che si ricavano dal contenuto.</summary>
    private static async Task AssertTwoRailsAsync(DbFixture fx, Guid id)
    {
        var view = OldComposition.ToOld(id, await Content(fx).GetAsync(id), repeatable: false);
        await using var db = await fx.Factory.CreateDbContextAsync();
        var node = await db.HabitNodes.SingleAsync(n => n.Id == id);
        var config = await db.HabitConfigs.SingleOrDefaultAsync(c => c.HabitNodeId == id);
        view.Type.Should().Be(node.HabitType);
        view.HasTimer.Should().Be(config?.HasIntegratedTimer ?? false);
        (await Fields(fx).ListByHabitAsync(id)).Select(f => f.Id).Should().Equal(view.Metrics.Select(f => f.Id));
    }
}
