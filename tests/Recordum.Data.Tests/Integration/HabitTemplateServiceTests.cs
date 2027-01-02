using System.Globalization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Templates;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.Data.Tests.Recordings;
using Recordum.Plugins.Contracts.Events;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Integration;

public sealed class HabitTemplateServiceTests : IAsyncLifetime
{
    private static readonly Guid Kilos = Guid.Parse("00000001-0000-0000-0000-000000000003"), Mood = Guid.Parse("00000002-0000-0000-0000-000000000007");

    private readonly RecordingDb _db = new();
    private HabitTemplateService _sut = null!;

    public Task InitializeAsync()
    {
        _sut = Sut(_db);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    private static HabitTemplateService Sut(RecordingDb db) => new(db.Fx.Factory, db.Bus);

    private BlockService Library => new(_db.Fx.Factory, _db.Clock, _db.Bus);

    /// <summary>Un modello dell'utente col contenuto dato.</summary>
    private async Task<Guid> SaveAsync(TemplatePayload payload) => await _sut.CreateAsync(new HabitTemplate { Name = "Mio", PayloadJson = TemplatePayloadJson.Write(payload) });

    private static TemplatePayload Of(TemplateNode node, params TemplateBlock[] blocks) => new() { Node = node, Blocks = blocks };

    private async Task<HabitContent> ContentAsync(Guid habit) => await _db.Content.GetAsync(habit);

    private Task<Goal?> GoalAsync(Guid habit) => _db.ReadAsync(db => db.Goals.AsNoTracking().SingleOrDefaultAsync(g => g.HabitNodeId == habit));

    // ---- salvare e riusare ----

    public static TheoryData<string> Recipes => new(Recipe.Keys);

    private static readonly Dictionary<string, Func<HabitRecipe>> Recipe = new()
    {
        ["fatto"] = () => HabitRecipe.Done(),
        ["conta"] = () => HabitRecipe.Tally(),
        ["sessione"] = () => HabitRecipe.Sessions("Studio", Field.Number("Pagine")),
        ["intervalli"] = () => HabitRecipe.Intervals("Corsa", "Lavoro", "Riposo"),
        ["misure"] = () => HabitRecipe.Measures("Peso", Field.Number("Peso", Kilos, decimals: true), Field.Duration("Durata")),
        ["serie"] = () => HabitRecipe.Sets("Panca", Field.Number("Ripetizioni")),
        ["voto"] = () => HabitRecipe.Rated("Umore", Field.Rating("Umore", Mood)),
        ["testo"] = () => HabitRecipe.Written(),
        ["da quanto"] = () => HabitRecipe.Abstaining(),
        ["blocchi"] = () => HabitRecipe.Measures("Forza", Field.Number("Fatica"), Field.Text("Com'è andata")).WithIntervals("Lavoro").WithBlock("Serie", Field.Number("Peso", Kilos), Field.Rating("Sforzo", Mood)),
    };

    [Theory]
    [MemberData(nameof(Recipes))]
    public async Task Saved_as_a_template_it_comes_back_the_same(string recipe)
    {
        var habit = await _db.AddAsync(Recipe[recipe]().Configure(c => (c.StreakMode, c.StreakRecovery, c.StreakToleranceMinutes, c.SeriesLabelsJson) = (StreakMode.Weekly, StreakRecovery.Manual, 90, """["Mattina"]""")));
        var before = await ContentAsync(habit.Id);

        var copy = await _sut.InstantiateAsync(await _sut.CreateFromNodeAsync(habit.Id), parentId: null);

        var after = await ContentAsync(copy);
        after.Loose.Should().BeEquivalentTo(before.Loose, o => o.WithStrictOrdering().Excluding(e => e.Id), "gli elementi sciolti sono uguali, ma suoi");
        after.Loose.Select(e => e.Id).Should().NotIntersectWith(before.Loose.Select(e => e.Id));
        after.Blocks.Should().BeEquivalentTo(before.Blocks, o => o.WithStrictOrdering(), "i blocchi sono proprio quelli");
        var (was, now) = await _db.ReadAsync(async db => (await db.HabitNodes.AsNoTracking().SingleAsync(n => n.Id == habit.Id), await db.HabitNodes.AsNoTracking().SingleAsync(n => n.Id == copy)));
        (now.Name, now.HabitType, now.NodeType).Should().Be((was.Name, was.HabitType, NodeType.Habit));
        var rules = await _db.ReadAsync(db => db.HabitConfigs.AsNoTracking().Where(c => c.HabitNodeId == habit.Id || c.HabitNodeId == copy).ToListAsync());
        rules.Should().HaveCount(2);
        rules[0].Should().BeEquivalentTo(rules[1], o => o.Excluding(c => c.Id).Excluding(c => c.HabitNodeId).Excluding(c => c.UpdatedAtMs));
    }

    [Fact]
    public async Task It_goes_where_it_is_asked_and_is_announced_once()
    {
        var group = await _db.AddAsync(HabitRecipe.Group());
        var id = await SaveAsync(Of(new TemplateNode
        {
            Name = "Palestra", Children = [new TemplateNode { Name = "Panca", Description = "Piana", Color = "#112233", Icon = "dumbbell", ResetTime = new TimeOnly(4, 30) }, new TemplateNode { Name = "Squat" }],
        }));

        var made = await _sut.InstantiateAsync(id, group.Id);

        var nodes = await _db.ReadAsync(db => db.HabitNodes.AsNoTracking().Where(n => n.ParentId == made || n.Id == made).OrderBy(n => n.ParentId == made).ThenBy(n => n.SortOrder).ToListAsync());
        nodes.Select(n => (n.Name, n.ParentId, n.NodeType, n.Description, n.Color, n.Icon, n.ResetTime, n.SortOrder)).Should().Equal(
            ("Mio", group.Id, NodeType.Group, null, "#808080", null, null, 0),
            ("Panca", made, NodeType.Habit, "Piana", "#112233", "dumbbell", new TimeOnly(4, 30), 0),
            ("Squat", made, NodeType.Habit, null, "#808080", null, null, 1));
        _db.Bus.Published.OfType<HabitCreatedPayload>().Select(p => p.HabitNodeId).Should().Equal(nodes.Select(n => n.Id));
        nodes.Should().OnlyContain(n => n.UiPrefsJson == null, "chi non dice niente lascia la riga di Home di partenza");
    }

    [Fact]
    public async Task Without_rules_it_takes_the_starting_ones()
    {
        var made = await _sut.InstantiateAsync(await SaveAsync(Of(new TemplateNode { Name = "Corsa", Prefs = new HabitUiPrefs { JournalGesture = JournalPrimaryGesture.QuickNote } })), null);

        var rules = await _db.ReadAsync(db => db.HabitConfigs.AsNoTracking().SingleAsync(c => c.HabitNodeId == made));
        (rules.ScheduleType, rules.StreakRecovery, rules.StreakToleranceMinutes, rules.Repeatable, rules.SeriesLabelsJson).Should().Be((ScheduleType.Daily, StreakRecovery.None, null, false, null));
        (await new HabitUiPrefsService(_db.Fx.Factory).GetAsync(made)).JournalGesture.Should().Be(JournalPrimaryGesture.QuickNote);
    }

    /// <summary>Un programma che non verrebbe mai non entra, da qui come da Configura.</summary>
    [Fact]
    public async Task Rules_that_cannot_work_are_refused()
    {
        var id = await SaveAsync(Of(new TemplateNode { Name = "Corsa", Rules = new TemplateRules { ScheduleType = ScheduleType.WeeklyX } }));

        await _sut.Invoking(s => s.InstantiateAsync(id, null).AsTask()).Should().ThrowAsync<InvalidOperationException>();
        (await _db.ReadAsync(db => db.HabitNodes.CountAsync())).Should().Be(0);
    }

    // ---- i blocchi ----

    /// <summary>Un modello salvato tempo fa usa il blocco com'è adesso: se no, creando un'abitudine, cambierebbe tutte le altre.</summary>
    [Fact]
    public async Task A_block_that_is_there_is_used_as_it_is_now()
    {
        var kg = Field.Number("Peso", Kilos);
        var bench = await _db.AddAsync(HabitRecipe.Done("Panca").WithBlock("Serie", kg));
        var id = await _sut.CreateFromNodeAsync(bench.Id);
        await _db.Content.UpdateElementAsync(kg.Id, e => e.Name = "Carico");

        var twice = new[] { await _sut.InstantiateAsync(id, null), await _sut.InstantiateAsync(id, null) };

        foreach (var made in twice) (await ContentAsync(made)).Should().BeEquivalentTo(await ContentAsync(bench.Id));
        (await ContentAsync(twice[0])).Blocks.Single().Elements.Single().Name.Should().Be("Carico");
        (await _db.ReadAsync(db => db.Blocks.CountAsync())).Should().Be(1);
    }

    [Fact]
    public async Task A_block_taken_out_of_the_library_comes_back()
    {
        var kg = Field.Number("Peso", Kilos);
        var bench = await _db.AddAsync(HabitRecipe.Done("Panca").WithBlock("Serie", kg));
        var id = await _sut.CreateFromNodeAsync(bench.Id);
        await _db.Recordings.RecordAsync(new(bench.Id, RecordingDb.Ten, false, null, [], [new(null, bench.Blocks[0], [new(kg.Id, 60)])]));
        await Library.RemoveFromHabitAsync(bench.Id, bench.Blocks[0]);
        await Library.RemoveFromLibraryAsync(bench.Blocks[0]);

        var made = await _sut.InstantiateAsync(id, null);

        (await ContentAsync(made)).Blocks.Single().Elements.Single().Id.Should().Be(kg.Id);
        (await Library.ListLibraryAsync()).Should().ContainSingle(b => b.Block.Id == bench.Blocks[0] && b.Habits == 1 && b.HasRecords);
    }

    /// <summary>In un altro archivio il blocco non c'è: nasce col suo id, una volta sola anche se lo usano in due.</summary>
    [Fact]
    public async Task An_unknown_block_is_created_once_with_its_own_id()
    {
        var (sets, kg) = (Guid.NewGuid(), Guid.NewGuid());
        var block = new TemplateBlock(sets, "Serie", BlockRepeat.Usual, 4, [new TemplateElement(kg, ElementKind.Quantity, 0) { Name = "Peso", Unit = "kg", HasDecimals = true }]);
        TemplateNode Using(string name, int place) => new() { Name = name, Blocks = [new TemplateBlockUse(sets, place)] };

        await _sut.InstantiateAsync(await SaveAsync(Of(new TemplateNode { Name = "Palestra", Children = [Using("Panca", 0), Using("Squat", 3)] }, block)), null);

        var habits = await _db.ReadAsync(db => db.HabitNodes.Where(n => n.NodeType == NodeType.Habit).OrderBy(n => n.SortOrder).Select(n => n.Id).ToListAsync());
        var expected = new BlockSpec(sets, "Serie", BlockRepeat.Usual, 4, 0, [new ElementSpec(kg, ElementKind.Quantity, 0) { Name = "Peso", UnitId = Kilos, UnitNature = MeasureNature.Reads, HasDecimals = true }]);
        (await ContentAsync(habits[0])).Blocks.Should().BeEquivalentTo([expected]);
        (await ContentAsync(habits[1])).Blocks.Should().BeEquivalentTo([expected with { SortOrder = 3 }]);
        (await _db.ReadAsync(db => db.Blocks.CountAsync())).Should().Be(1);
    }

    // ---- gli obiettivi ----

    [Fact]
    public async Task A_goal_counts_the_same_thing_in_the_copy()
    {
        var (kg, pages, sets) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var block = new TemplateBlock(sets, "Serie", BlockRepeat.Free, null, [new TemplateElement(kg, ElementKind.Quantity, 0) { Name = "Peso" }]);
        async Task<(Goal? Goal, HabitContent Content)> UseAsync(TemplateGoal goal)
        {
            var made = await _sut.InstantiateAsync(await SaveAsync(Of(new TemplateNode
            {
                Name = "Panca", Elements = [new TemplateElement(pages, ElementKind.Quantity, 0) { Name = "Pagine" }], Blocks = [new TemplateBlockUse(sets, 1)], Goal = goal,
            }, block)), null);
            return (await GoalAsync(made), await ContentAsync(made));
        }

        var (loose, content) = await UseAsync(new TemplateGoal { Name = "Il libro", Target = 300, Period = GoalPeriodType.Rolling, RollingDays = 30, ElementId = pages });
        (loose!.Name, loose.TargetValue, loose.PeriodType, loose.RollingDays, loose.ElementId, loose.BlockId).Should().Be(("Il libro", 300m, GoalPeriodType.Rolling, 30, content.Loose.Single().Id, null));
        var (inBlock, _) = await UseAsync(new TemplateGoal { Target = 1000, ElementId = kg });
        (inBlock!.Name, inBlock.PeriodType, inBlock.ElementId, inBlock.BlockId).Should().Be(("Mio", GoalPeriodType.Open, kg, null), "senza nome suo porta quello dell'abitudine");
        var (rounds, _) = await UseAsync(new TemplateGoal { Target = 50, BlockId = sets });
        (rounds!.ElementId, rounds.BlockId).Should().Be((null, sets));
        var (times, _) = await UseAsync(new TemplateGoal { Target = 50 });
        (times!.ElementId, times.BlockId).Should().Be((null, null));
    }

    /// <summary>Il blocco nel frattempo è cambiato e quel valore non c'è più: niente obiettivo, piuttosto che uno che conta altro.</summary>
    [Fact]
    public async Task A_goal_on_something_no_longer_there_stays_out()
    {
        var (kg, reps) = (Field.Number("Peso", Kilos), Field.Number("Ripetizioni"));
        var bench = await _db.AddAsync(HabitRecipe.Done("Panca").WithBlock("Serie", kg, reps));
        await _db.WriteAsync(db => db.AddGoal(bench.Id, 1000, kg.Id));
        var id = await _sut.CreateFromNodeAsync(bench.Id);
        await _db.Content.RemoveElementAsync(kg.Id);

        var made = await _sut.InstantiateAsync(id, null);

        (await GoalAsync(made)).Should().BeNull();
        (await ContentAsync(made)).Blocks.Single().Elements.Select(e => e.Id).Should().Equal(reps.Id);
    }

    /// <summary>Un obiettivo su ciò che l'abitudine ha perso è chiuso, o con «Unisci» resta aperto su niente: il modello prende quello dopo.</summary>
    [Fact]
    public async Task Only_an_open_goal_on_something_that_is_there_is_saved()
    {
        var (kg, reps) = (Field.Number("Peso", Kilos), Field.Number("Ripetizioni"));
        var bench = await _db.AddAsync(HabitRecipe.Measures("Panca", kg, reps));
        async Task<decimal?> SavedAsync() => (await GoalAsync(await _sut.InstantiateAsync(await _sut.CreateFromNodeAsync(bench.Id), null)))?.TargetValue;
        await _db.WriteAsync(db => db.AddGoal(bench.Id, 1000, reps.Id, g => g.IsClosed = true));
        (await SavedAsync()).Should().BeNull("chiuso");

        await _db.WriteAsync(db => { db.Elements.Single(e => e.Id == kg.Id).RemovedAt = DateTime.UnixEpoch; db.AddGoal(bench.Id, 500, kg.Id); });
        var template = TemplatePayloadJson.Read((await _sut.GetAsync(await _sut.CreateFromNodeAsync(bench.Id)))!.PayloadJson);
        template.Node.Goal.Should().BeNull("il peso non c'è più");

        await _db.WriteAsync(db => db.AddGoal(bench.Id, 80, reps.Id));
        (await SavedAsync()).Should().Be(80);
    }

    /// <summary>I posti delle abitudini che contano, in un file scritto male: quelli che non ci sono si saltano.</summary>
    [Fact]
    public async Task A_group_goal_skips_the_habits_that_are_not_there()
    {
        var id = await _sut.CreateAsync(new HabitTemplate
        {
            Name = "Gruppo",
            PayloadJson = TemplatePayloadJson.Write(new TemplatePayload
            {
                Node = new() { Name = "Gruppo", Children = [new() { Name = "Una" }], Goal = new() { Target = 1, Habits = [-1, 0, 7] } },
            }),
        });

        var goal = await GoalAsync(await _sut.InstantiateAsync(id, null));

        GroupGoalRule.ReadHabits(goal!.CountedHabitsJson).Should().ContainSingle();
    }

    // ---- unità e scale dell'utente ----

    private static TemplatePayload Tea(params TemplateScale[] scales) => new()
    {
        Node = new TemplateNode
        {
            Name = "Tè", Elements =
            [
                new TemplateElement(Guid.NewGuid(), ElementKind.Quantity, 0) { Name = "Tazze", Unit = "tazze" },
                new TemplateElement(Guid.NewGuid(), ElementKind.Rating, 1) { Name = "Energia", Scale = scales[0].Code },
            ],
        },
        Units = [new TemplateUnit("tazze", "Tazze", "tz", MeasureNature.Reads), new TemplateUnit("KG", "Non è il mio", null, MeasureNature.Adds)],
        Scales = scales,
    };

    [Fact]
    public async Task What_the_archive_does_not_have_is_created_once()
    {
        var energy = new TemplateScale("energia", "Energia", 0, 10, ScalePrecision.Decimal, [new TemplateAnchor(0, "Bassa"), new TemplateAnchor(10, null)]);
        var other = new TemplateScale("altra", "Altra", 1, 3, ScalePrecision.Integer, [new TemplateAnchor(1, "Bassa")]);
        var id = await SaveAsync(Tea(energy, other));

        var made = new[] { await _sut.InstantiateAsync(id, null), await _sut.InstantiateAsync(id, null) };

        var unit = await _db.ReadAsync(db => db.UnitsOfMeasure.AsNoTracking().SingleAsync(u => u.Code == "tazze"));
        (unit.Name, unit.Symbol, unit.Nature, unit.IsOfficial).Should().Be(("Tazze", "tz", MeasureNature.Reads, false));
        (await _db.ReadAsync(db => db.UnitsOfMeasure.SingleAsync(u => u.Code.ToUpper() == "KG"))).Name.Should().NotBe("Non è il mio", "quella che c'è già vince");
        var scale = await _db.ReadAsync(db => db.ScaleTemplates.AsNoTracking().Include(s => s.Anchors).SingleAsync(s => s.Code == "energia"));
        (scale.Name, scale.MinValue, scale.MaxValue, scale.Precision, scale.IsOfficial).Should().Be(("Energia", 0, 10, ScalePrecision.Decimal, false));
        scale.Anchors.OrderBy(a => a.Value).Select(a => (a.Value, a.Label, a.TagId is null)).Should().Equal((0, "Bassa", false), (10, null, true));
        (await _db.ReadAsync(db => db.Tags.CountAsync(t => t.Name == "bassa"))).Should().Be(1, "due scale con lo stesso nome usano lo stesso tag");
        foreach (var habit in made) (await ContentAsync(habit)).Loose.Select(e => (e.UnitId, e.ScaleId)).Should().Equal((unit.Id, null), (null, scale.Id));
    }

    [Fact]
    public async Task Only_what_it_uses_travels_with_it()
    {
        var mine = new UnitOfMeasure { Id = Guid.NewGuid(), Code = "dischi", Name = "Dischi", Nature = MeasureNature.Reads };
        await _db.WriteAsync(db => db.AddRange(mine, new UnitOfMeasure { Id = Guid.NewGuid(), Code = "vasche", Name = "Vasche" }));
        var bench = await _db.AddAsync(HabitRecipe.Measures("Panca", Field.Number("Peso", Kilos)).WithBlock("Serie", Field.Number("Carico", mine.Id), Field.Rating("Umore", Mood)));

        var saved = TemplatePayloadJson.Read((await _sut.GetAsync(await _sut.CreateFromNodeAsync(bench.Id)))!.PayloadJson);

        saved.Units.Should().Equal(new TemplateUnit("dischi", "Dischi", null, MeasureNature.Reads));
        saved.Scales.Should().BeEmpty("le ufficiali ci sono in ogni archivio");
    }

    // ---- quando non si può ----

    [Fact]
    public async Task Either_all_of_it_or_nothing()
    {
        var id = await SaveAsync(Of(new TemplateNode
        {
            Name = "Palestra",
            Children = [new TemplateNode { Name = "Panca" }, new TemplateNode { Name = "Rotta", Elements = [new TemplateElement(Guid.NewGuid(), ElementKind.Rating, 0) { Scale = "non c'è" }] }],
        }));

        (await _sut.Invoking(s => s.InstantiateAsync(id, null).AsTask()).Should().ThrowAsync<HabitContentException>()).Which.Problems.Should().Equal(ContentProblem.RatingWithoutScale);

        (await _db.ReadAsync(db => db.HabitNodes.IgnoreQueryFilters().CountAsync())).Should().Be(0);
        _db.Bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task What_it_cannot_find_or_read_is_an_error()
    {
        await _sut.Invoking(s => s.InstantiateAsync(Guid.NewGuid(), null).AsTask()).Should().ThrowAsync<HabitTemplateNotFoundException>();
        await _sut.Invoking(s => s.CreateFromNodeAsync(Guid.NewGuid()).AsTask()).Should().ThrowAsync<HabitNodeNotFoundException>();
        var old = await _sut.CreateAsync(new HabitTemplate { Name = "Di prima", PayloadJson = """{"node":{"name":"Acqua","habit_type":"Counter"}}""" });
        await _sut.Invoking(s => s.InstantiateAsync(old, null).AsTask()).Should().ThrowAsync<NotSupportedException>();
    }

    [Fact]
    public async Task A_template_remembers_the_plugin_that_made_it_and_can_be_deleted()
    {
        Guid id;
        using (_db.Fx.PluginContext.BeginScope("plug")) id = await _sut.CreateAsync(new HabitTemplate { Name = "t" });
        (await _sut.GetAsync(id))!.CreatedByPluginId.Should().Be("plug");

        await _sut.DeleteAsync(id);
        (await _sut.GetAsync(id)).Should().BeNull();
    }

    // ---- gli otto ufficiali ----

    /// <summary>La tabella del piano, letta nel database dopo averli usati.</summary>
    [Theory]
    [InlineData("Morning routine", "", "Daily")]
    [InlineData("Daily journal", "Entry Text", "Daily")]
    [InlineData("Workout log", "Round*(Work Time minutes, Rest Time minutes) + Sets*(Reps Quantity, Weight Quantity kg decimals)", "WeeklyX 3")]
    [InlineData("Water intake", "Water Quantity l decimals +0.25", "Daily", "2 in 1 on Water")]
    [InlineData("Sleep tracker", "Hours slept Quantity hours decimals + Sleep quality Rating sleep-quality", "Daily many Night,Nap")]
    [InlineData("Stop smoking", "Elapsed", "Daily")]
    [InlineData("Food diary", "Meal Text", "Daily many", null, "QuickNote")]
    [InlineData("Mood tracker", "Mood Rating mood-5", "Daily")]
    public async Task An_official_template_makes_what_it_promises(string name, string content, string rules, string? goal = null, string gesture = "")
    {
        var template = (await _sut.ListAsync()).Single(t => t.Name == name);
        (template.IsOfficial, template.UpdatedAt > new DateTime(2027, 1, 1)).Should().Be((true, true), "fra due dispositivi deve vincere quello nuovo");

        var made = await _sut.InstantiateAsync(template.Id, null);

        var (units, scales) = await _db.ReadAsync(async db => (await db.UnitsOfMeasure.ToDictionaryAsync(u => u.Id, u => u.Code), await db.ScaleTemplates.ToDictionaryAsync(s => s.Id, s => s.Code)));
        string One(ElementSpec e) => string.Join(' ', new[]
        {
            e.Name, e.Kind.ToString(), e.UnitId is { } u ? units[u] : null, e.ScaleId is { } s ? scales[s] : null, e.HasDecimals ? "decimals" : null,
            e.IsCounted ? "+" + e.Step!.Value.ToString("0.##", CultureInfo.InvariantCulture) : null,
        }.OfType<string>());
        var now = await ContentAsync(made);
        string.Join(" + ", now.Loose.Select(e => (e.SortOrder, Text: One(e)))
            .Concat(now.Blocks.Select(b => (b.SortOrder, Text: $"{b.Name}{(b.Repeat == BlockRepeat.Free ? "*" : "")}({string.Join(", ", b.Elements.Select(One))})"))).OrderBy(x => x.SortOrder).Select(x => x.Text))
            .Should().Be(content);

        var c = await _db.ReadAsync(db => db.HabitConfigs.AsNoTracking().SingleAsync(x => x.HabitNodeId == made));
        string.Join(' ', new[] { c.ScheduleType.ToString(), c.ScheduleWeeklyTarget?.ToString(CultureInfo.InvariantCulture), c.Repeatable ? "many" : null, c.SeriesLabelsJson?.Trim('[', ']').Replace("\"", "", StringComparison.Ordinal) }.OfType<string>())
            .Should().Be(rules);
        var counted = await _db.ReadAsync(db => db.Goals.AsNoTracking().Include(g => g.Element).SingleOrDefaultAsync(g => g.HabitNodeId == made));
        (counted is null ? null : $"{counted.TargetValue:0} in {counted.RollingDays} on {counted.Element?.Name}").Should().Be(goal);
        ((await new HabitUiPrefsService(_db.Fx.Factory).GetAsync(made)).JournalGesture?.ToString() ?? "").Should().Be(gesture == "" && name == "Daily journal" ? "Diary" : gesture);
    }

    [Fact]
    public async Task Two_workout_logs_share_their_blocks()
    {
        var id = (await _sut.ListAsync()).Single(t => t.Name == "Workout log").Id;

        await _sut.InstantiateAsync(id, null);
        await _sut.InstantiateAsync(id, null);

        (await Library.ListLibraryAsync()).Select(b => (b.Block.Name, b.Habits)).Should().Equal(("Round", 2), ("Sets", 2));
    }

    /// <summary>Scritti a mano, sono uguali a come li scriverebbe l'app.</summary>
    [Fact]
    public async Task The_official_templates_are_written_like_any_other()
    {
        foreach (var t in (await _sut.ListAsync()).Where(t => t.IsOfficial)) TemplatePayloadJson.Write(TemplatePayloadJson.Read(t.PayloadJson)).Should().Be(t.PayloadJson);
    }
}
