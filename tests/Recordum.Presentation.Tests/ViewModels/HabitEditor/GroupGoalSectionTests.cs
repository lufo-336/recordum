using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Goals;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitEditor.Sections;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitEditor;

/// <summary>L'obiettivo di un gruppo in Configura: quali abitudini contano, quante ne servono, in quanto tempo.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class GroupGoalSectionTests : IDisposable
{
    private readonly CultureScope _italian = new("it-IT");
    private readonly FakeGoalService _goals = new();
    private readonly FakeGroupHistoryQueryService _habits = new();
    private readonly HabitNode _group = new() { Id = Guid.NewGuid(), NodeType = NodeType.Group, Name = "Mattina" };
    private readonly Guid _water, _reading, _run;

    public GroupGoalSectionTests() => (_water, _reading, _run) = (Add("Acqua"), Add("Lettura", depth: 1), Add("Corsa"));

    public void Dispose() => _italian.Dispose();

    private Guid Add(string name, int depth = 0, bool free = false)
    {
        var id = Guid.NewGuid();
        _habits.Children.Add(new GroupChildHistory(id, name, "#112233", HabitType.Action, depth, new DateOnly(2026, 1, 1), [], [], free));
        return id;
    }

    private async Task<GoalSectionViewModel> OpenAsync(Goal? goal = null)
    {
        if (goal is not null)
        {
            goal.HabitNodeId = _group.Id;
            await _goals.CreateAsync(goal);
        }
        var sut = new GoalSectionViewModel(_goals, new FakeMetricDefinitionService(), new FakeReferenceData(), _habits);
        await sut.LoadAsync(_group);
        return sut;
    }

    private async Task<Goal?> SavedAsync()
    {
        await Task.Delay(20);
        return await _goals.GetActiveAsync(_group.Id);
    }

    private static GoalHabitViewModel Of(GoalSectionViewModel sut, Guid id) => sut.Habits.Items.Single(h => h.HabitNodeId == id);

    private static void AtLeast(GoalSectionViewModel sut, int? n) => sut.Habits.HowMany = sut.Habits.HowManyOptions.Single(o => o.AtLeast == n);

    [Fact]
    public async Task Turned_on_it_asks_for_every_habit_every_day()
    {
        var sut = await OpenAsync();
        (sut.IsGroup, sut.IsOn, sut.ShowsFields, sut.Summary).Should().Be((true, false, false, Strings.Editor_Summary_NoGoal));

        sut.IsOn = true;

        var saved = (await SavedAsync())!;
        (saved.Name, saved.TargetValue, saved.PeriodType, saved.RollingDays).Should().Be(("Mattina", 1m, GoalPeriodType.Rolling, 1));
        (saved.CountedHabitsJson, saved.RequiredCount).Should().Be((null, null));
        (sut.ShowsFields, sut.Status, sut.Period, sut.AsksTargetDays).Should().Be((true, EditorStatus.Saved, GoalPeriodChoice.EachDay, false));
        sut.Habits.Items.Select(h => (h.Name, h.Subgroup, h.Counts)).Should().Equal(("Acqua", "", true), ("Lettura", "Sera", true), ("Corsa", "", true));
        sut.Habits.HowMany!.Label.Should().Be("Tutte");
        sut.Habits.NewOnesHelp.Should().Be("Conteranno anche le abitudini che aggiungerai.");
        sut.Summary.Should().Be("Ogni giorno · tutte le abitudini");
    }

    [Fact]
    public async Task Unticking_a_habit_leaves_it_out_and_ticking_it_again_means_all_of_them()
    {
        var sut = await OpenAsync();
        sut.IsOn = true;

        Of(sut, _run).Counts = false;
        GroupGoalRule.ReadHabits((await SavedAsync())!.CountedHabitsJson).Should().BeEquivalentTo([_water, _reading]);
        sut.Habits.NewOnesHelp.Should().Be("Quelle che aggiungerai restano fuori finché non le spunti.");
        sut.Summary.Should().Be("Ogni giorno · 2 abitudini scelte");

        Of(sut, _reading).Counts = false;
        await SavedAsync();
        sut.Summary.Should().Be("Ogni giorno · Acqua");
        sut.Habits.ShowsHowMany.Should().BeFalse("una sola: non c'è un «quante»");

        Of(sut, _run).Counts = true;
        Of(sut, _reading).Counts = true;
        (await SavedAsync())!.CountedHabitsJson.Should().BeNull();
        sut.Habits.TakesNewOnes.Should().BeTrue();
    }

    [Fact]
    public async Task At_least_two_of_three()
    {
        var sut = await OpenAsync();
        sut.IsOn = true;
        sut.Habits.HowManyOptions.Select(o => o.Label).Should().Equal("Tutte", "Almeno 2", "Almeno 1");

        AtLeast(sut, 2);
        (await SavedAsync())!.RequiredCount.Should().Be(2);
        sut.Summary.Should().Be("Ogni giorno · almeno 2 di 3");

        Of(sut, _run).Counts = false;   // due su due: è «tutte»
        await SavedAsync();
        sut.Habits.HowManyOptions.Select(o => o.Label).Should().Equal("Tutte", "Almeno 1");
        sut.Habits.HowMany!.AtLeast.Should().BeNull();
        sut.Summary.Should().Be("Ogni giorno · 2 abitudini scelte");

        Of(sut, _run).Counts = true;    // e il due scelto non si è perso
        (await SavedAsync())!.RequiredCount.Should().Be(2);
        sut.Habits.HowMany!.AtLeast.Should().Be(2);

        AtLeast(sut, 1);
        Of(sut, _water).Counts = false;
        await SavedAsync();
        sut.Summary.Should().Be("Ogni giorno · almeno 1 delle 2 scelte");
        AtLeast(sut, null);
        (await SavedAsync())!.RequiredCount.Should().BeNull();
    }

    [Fact]
    public async Task With_nothing_ticked_it_says_so_and_the_goal_stays_as_it_was()
    {
        var sut = await OpenAsync();
        sut.IsOn = true;
        Of(sut, _run).Counts = false;
        Of(sut, _reading).Counts = false;
        var before = (await SavedAsync())!.CountedHabitsJson;

        Of(sut, _water).Counts = false;

        (await SavedAsync())!.CountedHabitsJson.Should().Be(before);
        (sut.Status, sut.ErrorMessage).Should().Be((EditorStatus.Error, "Spunta almeno un'abitudine."));
        Of(sut, _run).Counts = true;
        GroupGoalRule.ReadHabits((await SavedAsync())!.CountedHabitsJson).Should().Equal(_run);
        sut.Status.Should().Be(EditorStatus.Saved);
    }

    [Fact]
    public async Task Over_a_window_the_target_is_a_number_of_days()
    {
        var sut = await OpenAsync();
        sut.IsOn = true;

        sut.Period = GoalPeriodChoice.LastDays;
        var saved = (await SavedAsync())!;
        (saved.TargetValue, saved.PeriodType, saved.RollingDays).Should().Be((7m, GoalPeriodType.Rolling, 7), "nasce già valido: ogni giorno di una settimana");
        (sut.AsksTargetDays, sut.TargetUnit).Should().Be((true, "giorni"));

        sut.RollingDays = 30;
        sut.TargetValue = 20m;
        saved = (await SavedAsync())!;
        (saved.TargetValue, saved.RollingDays).Should().Be((20m, 30));
        sut.Summary.Should().Be("20 giorni completi · ultimi 30 giorni");
        AtLeast(sut, 2);
        sut.Summary.Should().Be("20 giorni · ultimi 30 giorni · almeno 2 di 3");
        sut.TargetValue = 1m;
        (sut.TargetUnit, sut.Summary).Should().Be(("giorno", "1 giorno · ultimi 30 giorni · almeno 2 di 3"));

        sut.TargetValue = null;
        await SavedAsync();
        (sut.Status, sut.ErrorMessage).Should().Be((EditorStatus.Error, Strings.Editor_Error_RollingDaysPositive));
        (await SavedAsync())!.TargetValue.Should().Be(1m, "svuotare la casella non toglie l'obiettivo: lo toglie la spunta");

        sut.TargetValue = 20m;
        sut.Period = GoalPeriodChoice.EachDay;
        saved = (await SavedAsync())!;
        (saved.TargetValue, saved.RollingDays, sut.Status).Should().Be((1m, 1, EditorStatus.Saved));
        sut.Period = GoalPeriodChoice.AllTime;
        (await SavedAsync())!.TargetValue.Should().Be(20m, "il numero di giorni scritto prima torna");
    }

    [Fact]
    public async Task Turned_off_the_goal_goes_away_and_turned_on_again_it_is_what_it_was()
    {
        var sut = await OpenAsync();
        sut.IsOn = true;
        Of(sut, _run).Counts = false;
        sut.GoalName = "Risveglio";
        await SavedAsync();

        sut.IsOn = false;
        (await SavedAsync()).Should().BeNull();
        (sut.HasGoal, sut.ShowsFields, sut.Summary).Should().Be((false, false, Strings.Editor_Summary_NoGoal));

        sut.IsOn = true;
        var saved = (await SavedAsync())!;
        saved.Name.Should().Be("Risveglio");
        GroupGoalRule.ReadHabits(saved.CountedHabitsJson).Should().BeEquivalentTo([_water, _reading]);
        sut.Summary.Should().Be("Risveglio · Ogni giorno · 2 abitudini scelte");
    }

    [Fact]
    public async Task A_goal_written_before_opens_with_all_of_them_and_opening_writes_nothing()
    {
        var sut = await OpenAsync(new Goal { Name = "Mattina", TargetValue = 20, PeriodType = GoalPeriodType.Rolling, RollingDays = 30, UpdatedAtMs = 7 });

        (sut.IsOn, sut.Period, sut.RollingDays, sut.TargetValue).Should().Be((true, GoalPeriodChoice.LastDays, 30, 20m));
        sut.Habits.Items.Should().OnlyContain(h => h.Counts);
        sut.Status.Should().Be(EditorStatus.Idle);
        sut.Summary.Should().Be("20 giorni completi · ultimi 30 giorni");
        (await SavedAsync())!.UpdatedAtMs.Should().Be(7);
    }

    [Fact]
    public async Task Without_a_plan_a_habit_waits_to_be_ticked()
    {
        var walk = Add("Passeggiata", free: true);
        var sut = await OpenAsync();
        sut.IsOn = true;
        (Of(sut, walk).Counts, sut.Habits.TakesNewOnes, sut.Summary).Should().Be((false, true, "Ogni giorno · tutte le abitudini"));
        sut.Habits.HowManyOptions.Should().HaveCount(3);

        Of(sut, walk).Counts = true;

        GroupGoalRule.ReadHabits((await SavedAsync())!.CountedHabitsJson).Should().BeEquivalentTo([_water, _reading, _run, walk]);
        sut.Habits.HowManyOptions.Should().HaveCount(4);
    }

    [Fact]
    public async Task A_chosen_habit_that_is_away_is_not_forgotten()
    {
        var binned = Guid.NewGuid();
        var sut = await OpenAsync(new Goal
        {
            Name = "Mattina", TargetValue = 1, PeriodType = GoalPeriodType.Rolling, RollingDays = 1, RequiredCount = 2,
            CountedHabitsJson = GroupGoalRule.WriteHabits([_water, _run, binned]),
        });
        sut.Habits.Items.Where(h => h.Counts).Select(h => h.HabitNodeId).Should().BeEquivalentTo([_water, _run]);

        Of(sut, _run).Counts = false;

        GroupGoalRule.ReadHabits((await SavedAsync())!.CountedHabitsJson).Should().BeEquivalentTo([_water, binned], "dal cestino si torna");
        (await SavedAsync())!.RequiredCount.Should().Be(2);
    }

    [Fact]
    public async Task When_the_chosen_ones_are_all_gone_it_says_so()
    {
        var sut = await OpenAsync(new Goal
        {
            Name = "Mattina", TargetValue = 1, PeriodType = GoalPeriodType.Rolling, RollingDays = 1, CountedHabitsJson = GroupGoalRule.WriteHabits([Guid.NewGuid()]),
        });
        sut.IsOn.Should().BeTrue();
        sut.Habits.Items.Should().OnlyContain(h => !h.Counts);
        sut.Summary.Should().Be("Ogni giorno · nessuna abitudine scelta");
    }

    [Fact]
    public async Task The_list_follows_the_group_without_writing_anything()
    {
        var sut = await OpenAsync();
        sut.IsOn = true;
        await SavedAsync();
        var kept = Of(sut, _water);
        await sut.RefreshHabitsAsync();
        Of(sut, _water).Should().BeSameAs(kept, "se non è cambiato niente le caselle restano dove sono, col fuoco");

        var fourth = Add("Yoga");
        await sut.RefreshHabitsAsync();
        Of(sut, fourth).Counts.Should().BeTrue("contano tutte, anche le nuove");
        sut.Habits.HowManyOptions.Should().HaveCount(4);

        Of(sut, _run).Counts = false;
        var written = (await SavedAsync())!.CountedHabitsJson;
        var fifth = Add("Stretching");
        await sut.RefreshHabitsAsync();
        Of(sut, fifth).Counts.Should().BeFalse("con una scelta fatta le nuove aspettano");
        (await SavedAsync())!.CountedHabitsJson.Should().Be(written);

        _habits.Children[0] = _habits.Children[0] with { Name = "Bere" };
        await sut.RefreshHabitsAsync();
        (Of(sut, _water).Name, Of(sut, _water).Counts, Of(sut, _run).Counts).Should().Be(("Bere", true, false));
    }

    [Fact]
    public async Task When_turning_it_off_does_not_work_it_stays_on()
    {
        var sut = await OpenAsync();
        sut.IsOn = true;
        await SavedAsync();
        _goals.NextException = new InvalidOperationException("raw internal text");

        sut.IsOn = false;

        (await SavedAsync()).Should().NotBeNull();
        (sut.IsOn, sut.HasGoal, sut.Status, sut.ErrorMessage).Should().Be((true, true, EditorStatus.Error, Strings.Save_Error_Unexpected));
    }

    /// <summary>«Ogni giorno» si salva come uno su uno: passando a una settimana non diventa «un giorno su sette».</summary>
    [Fact]
    public async Task From_every_day_to_a_window_the_target_starts_from_the_whole_week()
    {
        var sut = await OpenAsync(new Goal { Name = "Mattina", TargetValue = 1m, PeriodType = GoalPeriodType.Rolling, RollingDays = 1 });

        sut.Period = GoalPeriodChoice.LastDays;

        var saved = (await SavedAsync())!;
        (saved.TargetValue, saved.RollingDays).Should().Be((7m, 7));
    }

    /// <summary>Fra il gesto e il salvataggio si può passare a un'altra scheda: ciò che era in fila va al gruppo di prima.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_write_still_waiting_belongs_to_the_group_it_was_made_on(bool turnedOff)
    {
        var sut = await OpenAsync(turnedOff ? new Goal { Name = "Mattina", TargetValue = 1m, PeriodType = GoalPeriodType.Rolling, RollingDays = 1 } : null);
        var other = new HabitNode { Id = Guid.NewGuid(), NodeType = NodeType.Group, Name = "Sera" };
        await _goals.CreateAsync(new Goal { HabitNodeId = other.Id, Name = "Sera", TargetValue = 1m, PeriodType = GoalPeriodType.Rolling, RollingDays = 1, RequiredCount = 1 });
        var gate = new TaskCompletionSource();
        _goals.Gate = gate.Task;
        sut.IsOn = true;
        Of(sut, _run).Counts = false;
        if (turnedOff) sut.IsOn = false;
        _goals.Waiting.Should().Be(1, "una scrittura alla volta: due insieme creerebbero due obiettivi");

        await sut.LoadAsync(other);
        gate.SetResult();

        var mine = await SavedAsync();
        if (turnedOff) mine.Should().BeNull();
        else GroupGoalRule.ReadHabits(mine!.CountedHabitsJson).Should().BeEquivalentTo([_water, _reading]);
        var theirs = (await _goals.GetActiveAsync(other.Id))!;
        (theirs.RequiredCount, theirs.CountedHabitsJson).Should().Be((1, null));
        (sut.HasGoal, sut.IsOn, sut.Habits.HowMany!.AtLeast).Should().Be((true, true, 1), "la sezione mostra l'altro gruppo, che un obiettivo ce l'ha");
    }

    /// <summary>Due modifiche al gruppo di fila: vale l'elenco chiesto per ultimo, anche se arriva per primo.</summary>
    [Fact]
    public async Task An_older_list_that_arrives_late_is_dropped()
    {
        var sut = await OpenAsync();
        var slow = new TaskCompletionSource();
        _habits.NextListWaits = slow.Task;
        var first = sut.RefreshHabitsAsync();
        var yoga = Add("Yoga");
        await sut.RefreshHabitsAsync();
        Of(sut, yoga).Counts.Should().BeTrue();

        slow.SetResult();
        await first;

        sut.Habits.Items.Select(h => h.Name).Should().Equal("Acqua", "Lettura", "Corsa", "Yoga");
    }

    /// <summary>Un cambio nel gruppo vecchio mentre si apre il nuovo: il suo elenco non finisce sotto l'altro.</summary>
    [Fact]
    public async Task A_list_asked_for_the_previous_group_does_not_land_on_the_next()
    {
        var sut = await OpenAsync();
        var (opening, late) = (new TaskCompletionSource(), new TaskCompletionSource());
        _habits.NextListWaits = opening.Task;
        var load = sut.LoadAsync(new HabitNode { Id = Guid.NewGuid(), NodeType = NodeType.Group, Name = "Sera" });
        Add("Yoga");
        _habits.NextListWaits = late.Task;
        var refresh = sut.RefreshHabitsAsync();   // l'aperto è ancora «Mattina»

        opening.SetResult();
        await load;
        late.SetResult();
        await refresh;

        sut.Habits.Items.Select(h => h.Name).Should().Equal("Acqua", "Lettura", "Corsa");
    }

    [Fact]
    public async Task The_choice_box_cannot_empty_how_many()
    {
        var sut = await OpenAsync();
        sut.IsOn = true;
        AtLeast(sut, 2);
        sut.Habits.HowMany = null;   // una casella a cui cambia l'elenco
        sut.Habits.HowMany!.AtLeast.Should().Be(2);
        (await SavedAsync())!.RequiredCount.Should().Be(2);
    }

    [Fact]
    public async Task An_empty_group_can_already_have_a_goal()
    {
        _habits.Children.Clear();
        var sut = await OpenAsync();
        sut.IsOn = true;
        (await SavedAsync()).Should().NotBeNull();
        sut.Status.Should().Be(EditorStatus.Saved);
        sut.Habits.NewOnesHelp.Should().Be("Il gruppo non ha ancora abitudini: conteranno quelle che aggiungerai.");
    }

    [Fact]
    public async Task A_habit_has_neither_the_switch_nor_the_list()
    {
        var sut = await OpenAsync();
        await sut.LoadAsync(new HabitNode { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Acqua" });
        (sut.IsGroup, sut.ShowsFields, sut.AsksTargetDays).Should().Be((false, true, false));
        sut.TargetValue = 8m;
        sut.Summary.Should().Be("8 volte al giorno");
    }
}
