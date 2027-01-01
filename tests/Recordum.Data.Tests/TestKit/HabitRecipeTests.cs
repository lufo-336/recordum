using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Composition;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.TestKit;

/// <summary>Il costruttore di prova scrive nel database a mano: qui si controlla che i servizi veri leggano quello che la ricetta dice. Senza,
/// ogni prova che lo usa proverebbe un archivio che l'app non sa produrre.</summary>
public sealed class HabitRecipeTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 12, 20);
    private static readonly Guid Scale = Guid.Parse("00000002-0000-0000-0000-000000000001");

    private static DbFixture Fixture() => new(new FakeClock(Noon));
    private static CompletionService Records(DbFixture fx) => new(fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);

    private static async Task<T> SeedAsync<T>(DbFixture fx, Func<RecordumDbContext, T> seed)
    {
        await using var db = await fx.Factory.CreateDbContextAsync();
        var result = seed(db);
        await db.SaveChangesAsync();
        return result;
    }

    public static TheoryData<string, HabitRecipe, HabitType?, bool, bool, string, string> Recipes => new()
    {
        { "fatto", HabitRecipe.Done(), HabitType.Action, false, false, "", "" },
        { "conta", HabitRecipe.Tally(), HabitType.Counter, false, false, "", "" },
        { "sessione", HabitRecipe.Sessions(), HabitType.Counter, true, false, "", "" },
        { "sessione coi campi", HabitRecipe.Sessions("Corsa", Field.Number("Km", decimals: true)), HabitType.Counter, true, false, "Km:Decimal", "" },
        { "intervalli", HabitRecipe.Intervals("Studio", "Lavoro", "Riposo"), HabitType.Counter, true, false, "", "Lavoro,Riposo" },
        { "misure", HabitRecipe.Measures("Corpo", Field.Number("Peso", decimals: true), Field.Duration("Sonno")), HabitType.Counter, false, false, "Peso:Decimal,Sonno:Seconds", "" },
        { "serie", HabitRecipe.Sets("Panca", Field.Number("Ripetizioni"), Field.Number("Peso", decimals: true)), HabitType.Counter, false, true, "Ripetizioni:Integer,Peso:Decimal", "" },
        { "voto", HabitRecipe.Rated("Umore", Field.Rating("Umore", Scale)), HabitType.State, false, false, "Umore:Decimal*", "" },
        { "testo", HabitRecipe.Written(), HabitType.Journal, false, false, "", "" },
        { "da quanto", HabitRecipe.Abstaining(), HabitType.Resistance, false, false, "", "" },
        { "gruppo", HabitRecipe.Group(), null, false, false, "", "" },
    };

    [Theory]
    [MemberData(nameof(Recipes))]
    public async Task Every_recipe_is_read_back_by_the_real_services(
        string what, HabitRecipe recipe, HabitType? type, bool sessions, bool repeatable, string fields, string intervals)
    {
        await using var fx = Fixture();
        var habit = await SeedAsync(fx, recipe.AddTo);

        var node = await new HabitNodeService(fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, new RecordingEventBus()).GetAsync(habit.Id);
        var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new RecordingEventBus());
        var config = await configs.GetAsync(habit.Id);
        var metrics = await new MetricDefinitionService(fx.Factory, fx.Clock, NullLogger<MetricDefinitionService>.Instance, new RecordingEventBus()).ListByHabitAsync(habit.Id);

        node.Should().NotBeNull(what);
        node!.HabitType.Should().Be(type, what);
        SessionCounterRules.IsSessionCounter(node.HabitType, config, metrics).Should().Be(sessions, what);
        (config?.Repeatable ?? false).Should().Be(repeatable, what);
        string.Join(",", metrics.OrderBy(m => m.SortOrder).Select(m => $"{m.Name}:{m.Type}{(m.ScaleTemplateId is null ? "" : "*")}")).Should().Be(fields, what);
        string.Join(",", (await configs.ListSegmentsAsync(habit.Id)).OrderBy(s => s.SortOrder).Select(s => s.Name)).Should().Be(intervals, what);
        habit.Fields.Should().Equal(metrics.OrderBy(m => m.SortOrder).Select(m => m.Id), what);
    }

    [Fact]
    public async Task Id_group_appearance_and_rules_are_the_ones_asked_for()
    {
        await using var fx = Fixture();
        var (groupId, id) = (Guid.NewGuid(), Guid.NewGuid());
        await SeedAsync(fx, db =>
        {
            HabitRecipe.Group("Sport").WithId(groupId).AddTo(db);
            return HabitRecipe.Done("Corsa").WithId(id).Under(groupId).With(n => n.Color = "#123456").Configure(c => (c.ScheduleType, c.ScheduleEveryXDays) = (ScheduleType.EveryXDays, 3)).AddTo(db);
        });

        var node = await new HabitNodeService(fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, new RecordingEventBus()).GetAsync(id);
        var config = await new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new RecordingEventBus()).GetAsync(id);

        (node!.ParentId, node.Color, config!.ScheduleType).Should().Be((groupId, "#123456", ScheduleType.EveryXDays));
    }

    [Fact]
    public async Task A_record_keeps_each_value_where_its_field_wants_it()
    {
        await using var fx = Fixture();
        var (reps, kg, rest) = (Field.Number("Ripetizioni"), Field.Number("Peso", decimals: true), Field.Duration("Riposo"));
        var habit = await SeedAsync(fx, HabitRecipe.Measures("Panca", reps, kg, rest).AddTo);
        var id = await SeedAsync(fx, db => db.AddRecord(habit.Id, Noon, new RecordOptions(Note: "bene"), (reps.Id, 12), (kg.Id, 60.5m), (rest.Id, 90)));

        var record = await Records(fx).GetAsync(id);

        (record!.CompletedAtMs, record.Notes, record.IsRetroactive).Should().Be((Noon.ToUnixTimeMilliseconds(), "bene", false));
        (await Records(fx).GetDailySumAsync(habit.Id, reps.Id, Day, Day)).Should().ContainSingle().Which.Sum.Should().Be(12);
        (await Records(fx).GetDailySumAsync(habit.Id, kg.Id, Day, Day)).Should().ContainSingle().Which.Sum.Should().Be(60.5m);
        (await Records(fx).GetDailySumAsync(habit.Id, rest.Id, Day, Day)).Should().ContainSingle().Which.Sum.Should().Be(90);
    }

    [Fact]
    public async Task Three_sets_are_three_times()
    {
        await using var fx = Fixture();
        var reps = Field.Number("Ripetizioni");
        var habit = await SeedAsync(fx, HabitRecipe.Sets("Panca", reps).AddTo);
        await SeedAsync(fx, db => db.AddSets(habit.Id, Noon, [(reps.Id, 12)], [(reps.Id, 10)], [(reps.Id, 8)]));

        (await Records(fx).GetDailySumAsync(habit.Id, reps.Id, Day, Day)).Should().ContainSingle().Which.Sum.Should().Be(30);
        (await Records(fx).GetDailyMagnitudeAsync(habit.Id, 2026, 12)).Should().ContainSingle().Which.Magnitude.Should().Be(3);
    }

    [Fact]
    public async Task A_session_knows_how_long_it_was_and_when_if_it_was_timed()
    {
        await using var fx = Fixture();
        var habit = await SeedAsync(fx, HabitRecipe.Sessions().AddTo);
        var timed = await SeedAsync(fx, db => db.AddSession(habit.Id, Noon.AddMinutes(-45), Noon));
        var typed = await SeedAsync(fx, db => db.AddDuration(habit.Id, Noon, 600));

        var (a, b) = (await Records(fx).GetAsync(timed), await Records(fx).GetAsync(typed));

        (a!.DurationSeconds, a.StartedAtMs, a.EndedAtMs, a.CompletedAtMs).Should().Be((2700, Noon.AddMinutes(-45).ToUnixTimeMilliseconds(), Noon.ToUnixTimeMilliseconds(), Noon.ToUnixTimeMilliseconds()));
        (b!.DurationSeconds, b.StartedAtMs, b.EndedAtMs).Should().Be((600, null, null));
    }

    [Fact]
    public async Task A_diary_entry_is_a_text_with_its_record_and_a_note_is_not()
    {
        await using var fx = Fixture();
        var habit = await SeedAsync(fx, HabitRecipe.Written().AddTo);
        var entry = await SeedAsync(fx, db => db.AddEntry(habit.Id, Noon, Day, "una pagina"));
        var note = await SeedAsync(fx, db => db.AddNote(habit.Id, Noon, "un appunto", Day));

        var diary = new DiaryService(fx.Factory, fx.Clock, NullLogger<DiaryService>.Instance, new RecordingEventBus(), fx.ResetTimes);
        var notes = new NoteService(fx.Factory, fx.Clock, NullLogger<NoteService>.Instance, new RecordingEventBus(), fx.ResetTimes);

        var page = await diary.GetEntryByCompletionAsync(entry.RecordId);
        (page!.Id, page.BodyMd, page.TargetDate).Should().Be((entry.NoteId, "una pagina", Day));
        (await Records(fx).GetAsync(entry.RecordId))!.CompletedAtMs.Should().Be(Noon.ToUnixTimeMilliseconds());
        var loose = await notes.GetAsync(note);
        (loose!.BodyMd, loose.CompletionId, loose.TargetDate).Should().Be(("un appunto", null, Day));
    }

    [Fact]
    public async Task A_period_a_running_timer_and_a_goal_are_the_open_ones()
    {
        await using var fx = Fixture();
        var km = Field.Number("Km", decimals: true);
        var (smoke, run) = (await SeedAsync(fx, HabitRecipe.Abstaining().AddTo), await SeedAsync(fx, HabitRecipe.Sessions("Corsa", km).AddTo));
        await SeedAsync(fx, db => db.AddPeriod(smoke.Id, Noon.AddDays(-9), Noon.AddDays(-5)));
        var period = await SeedAsync(fx, db => db.AddPeriod(smoke.Id, Noon.AddDays(-4)));
        var timer = await SeedAsync(fx, db => db.AddRunningTimer(run.Id, Noon.AddMinutes(-30), Noon.AddMinutes(-10), TimeSpan.FromMinutes(5)));
        var goal = await SeedAsync(fx, db => db.AddGoal(run.Id, 42, km.Id));

        var open = await new AbstinenceService(fx.Factory, fx.Clock, new RecordingEventBus(), fx.ResetTimes).GetStateAsync(smoke.Id);
        var running = await new ActiveTimerService(fx.Factory, fx.Clock, Records(fx), new RecordingEventBus()).GetActiveAsync(run.Id);
        var target = await new GoalService(fx.Factory, fx.Clock, NullLogger<GoalService>.Instance, new RecordingEventBus()).GetActiveAsync(run.Id);

        (open.Status, open.CurrentStartedAtMs).Should().Be((AbstinenceStatus.Abstaining, Noon.AddDays(-4).ToUnixTimeMilliseconds()));
        period.Should().NotBeEmpty();
        (running!.Id, running.StartedAtMs, running.PausedAtMs, running.AccumulatedPausedMs).Should().Be(
            (timer, Noon.AddMinutes(-30).ToUnixTimeMilliseconds(), Noon.AddMinutes(-10).ToUnixTimeMilliseconds(), 300_000L));
        (target!.Id, target.TargetValue, target.MetricDefinitionId).Should().Be((goal, 42m, km.Id));
    }

    [Fact]
    public async Task A_chart_line_follows_its_field()
    {
        await using var fx = Fixture();
        var km = Field.Number("Km");
        var habit = await SeedAsync(fx, HabitRecipe.Measures("Corsa", km).AddTo);
        var chart = new Chart { Id = Guid.NewGuid(), Name = "c" };
        await SeedAsync(fx, db => { db.Charts.Add(chart); return db.AddChartLine(chart.Id, habit.Id, km.Id); });

        var usage = await new MetricDefinitionService(fx.Factory, fx.Clock, NullLogger<MetricDefinitionService>.Instance, new RecordingEventBus()).GetUsageAsync(km.Id);

        usage.ChartLines.Should().Be(1);
    }
}
