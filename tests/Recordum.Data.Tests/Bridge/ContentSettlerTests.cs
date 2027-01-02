using System.Globalization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Sync;
using Recordum.Data.Tests.Fixtures;
using Recordum.Plugins.Contracts.Events;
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
        { "Workout", "[Time(Lavoro)], Quantity(Battiti), [Quantity(Ripetizioni) Quantity(Peso)]" }, { "Measures", "Quantity(Km), Time(Durata)" }, { "Sets", "Quantity(Ripetizioni)" }, { "Rated", "Rating(Umore)" }, { "Written", "Text" }, { "Abstaining", "Elapsed" },
    };

    private static HabitRecipe Recipe(string name, Guid scale) => name switch
    {
        "Done" => HabitRecipe.Done(),
        "Tally" => HabitRecipe.Tally(),
        "Sessions" => HabitRecipe.Sessions("Lettura", Field.Number("Pagine")),
        "Intervals" => HabitRecipe.Intervals("Corsa", "Lavoro", "Riposo"),
        "Workout" => HabitRecipe.Measures("Allenamento", Field.Number("Battiti")).WithIntervals("Lavoro").WithBlock("Serie", Field.Number("Ripetizioni"), Field.Number("Peso")),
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

    /// <summary>Come fa Configura: la modalità si salva quando arriva il primo intervallo.</summary>
    [Fact]
    public async Task Intervals_written_in_configura_are_a_block_of_times_and_read_back_the_same()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        await Fields(fx).CreateAsync(new Old.MetricDefinition { HabitNodeId = id, Name = "Battiti", Type = MetricType.Integer });
        await Configs(fx).UpsertAsync(id, c => (c.HasIntegratedTimer, c.TimerMode) = (true, Old.TimerMode.Stopwatch));
        var (work, rest) = (new Old.SegmentDefinition { Name = "Lavoro" }, new Old.SegmentDefinition { Name = "Riposo", SortOrder = 1, IsRest = true, DurationSeconds = 30 });

        await Configs(fx).AddSegmentAsync(id, work);
        (await SayAsync(fx, id)).Should().Be("[Time(Lavoro)], Quantity(Battiti)", "gli intervalli prendono il posto del cronometro semplice");
        await Configs(fx).UpsertAsync(id, c => c.TimerMode = Old.TimerMode.Session);
        await Configs(fx).AddSegmentAsync(id, rest);
        await Configs(fx).UpdateSegmentAsync(work.Id, s => (s.Name, s.SortOrder) = ("Scatto", 2));

        (await SayAsync(fx, id)).Should().Be("[Time(Riposo) Time(Scatto)], Quantity(Battiti)");
        var block = (await Content(fx).GetAsync(id)).Blocks.Single();
        (block.Name, block.Repeat).Should().Be(("Round", BlockRepeat.Free));
        ContentRules.Problems(await Content(fx).GetAsync(id)).Should().BeEmpty();
        (await Configs(fx).GetAsync(id))!.Should().Match<Old.HabitConfig>(c => c.HasIntegratedTimer && c.TimerMode == Old.TimerMode.Session);
        (await Configs(fx).ListSegmentsAsync(id)).Select(s => (s.Id, s.HabitNodeId, s.Name, s.SortOrder, s.IsRest, s.DurationSeconds)).Should()
            .Equal((rest.Id, id, "Riposo", 1, false, null), (work.Id, id, "Scatto", 2, false, null));
        await AssertTwoRailsAsync(fx, id);
    }

    [Fact]
    public async Task The_name_of_the_rounds_is_in_the_language_of_the_app()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("it-IT");
            await Configs(fx).AddSegmentAsync(id, new Old.SegmentDefinition { Name = "Lavoro" });
        }
        finally { CultureInfo.CurrentUICulture = before; }

        (await Content(fx).GetAsync(id)).Blocks.Single().Name.Should().Be("Giro");
    }

    /// <summary>Oggi gli intervalli scritti restano anche passando al cronometro semplice, o spegnendolo.</summary>
    [Fact]
    public async Task Intervals_put_aside_come_back()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        var work = new Old.SegmentDefinition { Name = "Lavoro" };
        await Configs(fx).AddSegmentAsync(id, work);
        var block = (await Content(fx).GetAsync(id)).Blocks.Single().Id;

        await Configs(fx).UpsertAsync(id, c => c.TimerMode = Old.TimerMode.Stopwatch);
        (await SayAsync(fx, id)).Should().Be("Time");
        (await Configs(fx).ListSegmentsAsync(id)).Should().ContainSingle().Which.Name.Should().Be("Lavoro");

        await Configs(fx).UpsertAsync(id, c => c.HasIntegratedTimer = false);
        (await SayAsync(fx, id)).Should().Be("+1");
        (await Configs(fx).GetAsync(id))!.Should().Match<Old.HabitConfig>(c => !c.HasIntegratedTimer && c.TimerMode == Old.TimerMode.Session);

        await Configs(fx).UpsertAsync(id, c => c.HasIntegratedTimer = true);
        (await SayAsync(fx, id)).Should().Be("[Time(Lavoro)]");
        (await Content(fx).GetAsync(id)).Blocks.Single().Id.Should().Be(block, "è lo stesso blocco, non uno nuovo");
        await AssertTwoRailsAsync(fx, id);
    }

    [Fact]
    public async Task The_last_interval_taken_away_leaves_a_simple_timer_and_no_empty_block()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        var work = new Old.SegmentDefinition { Name = "Lavoro" };
        await Configs(fx).AddSegmentAsync(id, work);

        await Configs(fx).RemoveSegmentAsync(work.Id);

        (await SayAsync(fx, id)).Should().Be("Time");
        await AssertTwoRailsAsync(fx, id);
        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.Blocks.CountAsync(), await db.HabitBlocks.CountAsync()).Should().Be((0, 0), "non l'ha mai usato nessuno");
    }

    [Fact]
    public async Task A_recorded_interval_is_put_aside_with_its_block()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        var work = new Old.SegmentDefinition { Name = "Lavoro" };
        await Configs(fx).AddSegmentAsync(id, work);
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.AddRecord(id, fx.Clock.UtcNow, (work.Id, 1500));
            await db.SaveChangesAsync();
        }

        await Configs(fx).RemoveSegmentAsync(work.Id);

        (await ElementAsync(fx, work.Id))!.RemovedAt.Should().NotBeNull();
        await using var after = await fx.Factory.CreateDbContextAsync();
        (await after.HabitBlocks.SingleAsync()).RemovedAt.Should().NotBeNull();
        (await Configs(fx).ListSegmentsAsync(id)).Should().BeEmpty();
    }

    /// <summary>Le schermate di oggi vedono un blocco di quantità come campi ripetibili, e ci possono mettere le mani.</summary>
    [Fact]
    public async Task A_block_of_sets_is_seen_and_changed_as_fields_that_repeat()
    {
        await using var fx = new DbFixture();
        SeededHabit gym, other;
        var (reps, weight) = (Field.Number("Ripetizioni"), Field.Number("Peso"));
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            gym = HabitRecipe.Tally("Panca").WithBlock("Serie", reps, weight).Configure(c => c.ScheduleType = ScheduleType.Daily).AddTo(db);
            other = HabitRecipe.Tally("Squat").AddTo(db);
            db.UseBlock(other.Id, gym.Blocks[0], order: 1);
            await db.SaveChangesAsync();
        }
        var heard = new RecordingEventBus();
        var fields = new MetricDefinitionService(fx.Factory, fx.Clock, heard);

        (await fields.ListByHabitAsync(gym.Id)).Select(f => (f.Name, f.HabitNodeId)).Should().Equal(("Ripetizioni", gym.Id), ("Peso", gym.Id));
        (await Configs(fx).GetAsync(gym.Id))!.Repeatable.Should().BeTrue();

        await fields.UpdateAsync(weight.Id, f => f.Name = "Carico");
        heard.Published.OfType<HabitUpdatedPayload>().Select(p => p.HabitNodeId).Should().BeEquivalentTo([gym.Id, other.Id], "lo stesso blocco sta in tutte e due");
        await Configs(fx).UpsertAsync(gym.Id, c => c.NoteMarkerColor = "#112233");
        (await SayAsync(fx, gym.Id)).Should().Be("[Quantity(Ripetizioni) Quantity(Carico)]", "un blocco basta a un contatore: «+1» non torna");

        await fields.DeleteAsync(reps.Id);
        await fields.DeleteAsync(weight.Id);
        (await SayAsync(fx, gym.Id)).Should().Be("+1");

        await using var after = await fx.Factory.CreateDbContextAsync();
        (await after.HabitConfigs.SingleAsync(c => c.HabitNodeId == gym.Id)).Repeatable.Should().BeFalse("lo diceva il blocco, non l'abitudine");
        (await after.HabitConfigHistories.CountAsync()).Should().Be(0);
    }

    /// <summary>Configura numera un campo nuovo contando quelli che vede: tolto uno di mezzo, due hanno lo stesso numero.</summary>
    [Fact]
    public async Task A_new_field_or_interval_goes_after_the_ones_that_are_there()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        Guid[] ids = [new("ffffffff-0000-0000-0000-000000000000"), new("88888888-0000-0000-0000-000000000000"), new("11111111-0000-0000-0000-000000000000")];
        foreach (var field in ids) await Fields(fx).CreateAsync(new Old.MetricDefinition { Id = field, HabitNodeId = id, Name = "x", Type = MetricType.Integer, SortOrder = 2 });
        foreach (var n in ids) await Configs(fx).AddSegmentAsync(id, new Old.SegmentDefinition { Id = new Guid(n.ToString().Replace("-0000-", "-0001-", StringComparison.Ordinal)), Name = n.ToString()[..1], SortOrder = 1 });

        (await Fields(fx).ListByHabitAsync(id)).Select(f => f.Id).Should().Equal(ids);
        (await Configs(fx).ListSegmentsAsync(id)).Select(s => s.Name).Should().Equal("f", "8", "1");
    }

    /// <summary>La storia delle regole fotografa le regole: il cronometro non lo è più, e una riga vuota direbbe che qualcosa è cambiato.</summary>
    [Fact]
    public async Task The_timer_leaves_no_trace_in_the_history_of_the_rules()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        await Configs(fx).UpsertAsync(id, c => c.StreakMode = StreakMode.Weekly);

        await Configs(fx).UpsertAsync(id, c => (c.HasIntegratedTimer, c.TimerMode, c.TimerTargetSeconds, c.RestTimerSeconds) = (true, Old.TimerMode.Stopwatch, 600, 30));

        (await Configs(fx).ListHistoryAsync(id)).Should().BeEmpty();
        (await Configs(fx).GetAsync(id))!.Should().Match<Old.HabitConfig>(c => c.HasIntegratedTimer && c.TimerTargetSeconds == null && c.RestTimerSeconds == null && c.StreakMode == StreakMode.Weekly);
    }

    /// <summary>Un'abitudine fatta col creatore nuovo, o arrivata da un altro dispositivo, può non avere ancora le sue regole scritte.</summary>
    [Fact]
    public async Task A_timer_without_rules_is_still_a_timer()
    {
        await using var fx = new DbFixture();
        var id = await CreateAsync(fx, HabitType.Counter);
        (await Configs(fx).GetAsync(id)).Should().BeNull();
        await Configs(fx).AddSegmentAsync(id, new Old.SegmentDefinition { Name = "Lavoro" });

        (await Configs(fx).GetAsync(id))!.Should().Match<Old.HabitConfig>(c => c.HabitNodeId == id && c.HasIntegratedTimer && c.TimerMode == Old.TimerMode.Session);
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
    /// <summary>«Acqua», che si conta a mezzi litri: per le schermate di oggi è un campo, e cambiarle le regole o il nome non le toglie il passo. Tolta, non deve
    /// rinascere al posto del «+1».</summary>
    [Fact]
    public async Task A_counted_quantity_with_a_name_is_treated_as_a_field()
    {
        await using var fx = new DbFixture();
        SeededHabit water;
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            water = HabitRecipe.Measures("Acqua", Field.Number("Acqua", Km, decimals: true)).AddTo(db);
            var element = db.Elements.Local.Single(e => e.Id == water.Fields[0]);
            (element.IsCounted, element.Step) = (true, 2);
            db.AddRecord(water.Id, fx.Clock.UtcNow, (water.Fields[0], 2));
            await db.SaveChangesAsync();
        }

        await Configs(fx).UpsertAsync(water.Id, c => c.Repeatable = true);
        await Fields(fx).UpdateAsync(water.Fields[0], f => f.Name = "Acqua bevuta");
        (await Content(fx).GetAsync(water.Id)).Loose.Should().ContainSingle().Which.Should().Match<ElementSpec>(e => e.Id == water.Fields[0] && e.Name == "Acqua bevuta" && e.IsCounted && e.Step == 2);
        await AssertTwoRailsAsync(fx, water.Id);

        await Fields(fx).DeleteAsync(water.Fields[0]);
        (await Content(fx).GetAsync(water.Id)).Loose.Should().ContainSingle().Which.Should().Match<ElementSpec>(e => e.Id != water.Fields[0] && e.Name == null && e.Step == 1);
        (await ElementAsync(fx, water.Fields[0]))!.RemovedAt.Should().NotBeNull("ha un valore registrato");
    }

    private static async Task AssertTwoRailsAsync(DbFixture fx, Guid id)
    {
        var view = OldComposition.ToOld(id, await Content(fx).GetAsync(id), repeatable: false);
        await using var db = await fx.Factory.CreateDbContextAsync();
        var node = await db.HabitNodes.SingleAsync(n => n.Id == id);
        view.Type.Should().Be(node.HabitType);
        var config = await Configs(fx).GetAsync(id);
        (view.HasTimer, view.Mode).Should().Be((config?.HasIntegratedTimer ?? false, view.HasTimer ? config?.TimerMode : null));
        (await Fields(fx).ListByHabitAsync(id)).Select(f => f.Id).Should().Equal(view.Metrics.Select(f => f.Id));
    }
}
