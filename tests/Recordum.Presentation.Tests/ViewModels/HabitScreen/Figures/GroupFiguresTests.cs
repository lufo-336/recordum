using System.Collections.Immutable;
using System.Globalization;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Time;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Detail;
using Recordum.Presentation.ViewModels.HabitScreen.Figures;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Figures;

/// <summary>I numeri della testa del gruppo. Orologio al 28/10/2026 alle 10:00 UTC, cultura it-IT.</summary>
public sealed class GroupFiguresTests : IDisposable
{
    private static readonly DayBoundary Boundary = DayBoundary.Utc;
    private static readonly DateOnly Today = new(2026, 10, 28);
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture, _uiCulture = CultureInfo.CurrentUICulture;
    private readonly FakeGroupHistoryQueryService _history = new();
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 10, 28, 10, 0, 0, TimeSpan.Zero));
    private readonly HabitNode _group = new()
    {
        Id = Guid.NewGuid(), NodeType = NodeType.Group, Name = "G",
        CreatedAt = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc),
    };

    public GroupFiguresTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("it-IT");
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
    }

    private static DateOnly D(int day) => new(2026, 10, day);

    private static ImmutableHashSet<DateOnly> Set(params int[] days) => days.Select(D).ToImmutableHashSet();

    private static ImmutableHashSet<DateOnly> Range(int from, int to) => Set(Enumerable.Range(from, to - from + 1).ToArray());

    private Guid Child(string name, int startsOn, ImmutableHashSet<DateOnly> scheduled, ImmutableHashSet<DateOnly> done, bool free = false)
    {
        var id = Guid.NewGuid();
        _history.Children.Add(new GroupChildHistory(id, name, "#112233", HabitType.Action, 0, D(startsOn), scheduled, done, free));
        return id;
    }

    /// <summary>La testa di un gruppo con questo obiettivo.</summary>
    private async Task<GroupFiguresViewModel> LoadWithAsync(Goal draft)
    {
        (draft.HabitNodeId, draft.Name) = (_group.Id, draft.Name.Length == 0 ? "G" : draft.Name);
        var goals = new FakeGoalService();
        await goals.CreateAsync(draft);
        var goal = new GoalProgressCardViewModel(goals, new FakeCompletionService(), new FakeMetricDefinitionService(), new FakeReferenceData(), _clock);
        await goal.LoadAsync(_group, Boundary);
        return await LoadAsync(goal);
    }

    private static Goal EveryDay(int? required, params Guid[] counted) => new()
    {
        TargetValue = 1, PeriodType = GoalPeriodType.Rolling, RollingDays = 1, RequiredCount = required,
        CountedHabitsJson = counted.Length == 0 ? null : GroupGoalRule.WriteHabits(counted),
    };

    private static Goal Last7(int? required, params Guid[] counted)
    {
        var goal = EveryDay(required, counted);
        (goal.TargetValue, goal.RollingDays) = (5, 7);
        return goal;
    }

    private static (string, string)[] Of(GroupFiguresViewModel vm) => [.. vm.Items.Select(f => (f.Value, f.Caption))];

    private async Task<GroupFiguresViewModel> LoadAsync(GoalProgressCardViewModel? goal = null)
    {
        var vm = new GroupFiguresViewModel(_history, _clock);
        await vm.LoadAsync(_group, Boundary, goal ?? new GoalProgressCardViewModel(
            new FakeGoalService(), new FakeCompletionService(), new FakeMetricDefinitionService(), new FakeReferenceData(), _clock) { IsEmpty = true });
        return vm;
    }

    [Fact]
    public async Task Complete_run_counts_back_from_today()
    {
        // 23–27 completi, oggi (28) a metà: la giornata è aperta, non interrompe.
        Child("a", 1, Range(20, 28), Range(23, 27));
        Child("b", 1, Range(20, 28), Range(23, 27));

        var vm = await LoadAsync();

        vm.Items[0].Value.Should().Be("5");
        vm.Items[0].Caption.Should().Be("giorni completi di fila");
    }

    [Fact]
    public async Task Complete_run_includes_today_and_stops_at_a_past_miss()
    {
        Child("a", 1, Range(20, 28), Set(22, 23, 24, 25, 26, 27, 28));

        var vm = await LoadAsync();

        vm.Items[0].Value.Should().Be("7");   // 22–28; il 21 è saltato
    }

    [Fact]
    public async Task A_day_without_scheduled_children_is_skipped()
    {
        // Nessuna figlia prevista il 25 e il 26: non interrompono né contano.
        Child("a", 1, Set(23, 24, 27, 28), Set(23, 24, 27));

        var vm = await LoadAsync();

        vm.Items[0].Value.Should().Be("3");
    }

    [Fact]
    public async Task Complete_days_ignore_days_before_a_child_existed()
    {
        // B parte il 25: il 20 è completo con la sola A.
        Child("a", 1, Range(20, 28), Range(20, 28));
        Child("b", 25, Range(25, 28), Range(25, 28));

        var vm = await LoadAsync();

        vm.Items[0].Value.Should().Be("9");
    }

    [Fact]
    public async Task Pct30_is_on_days_with_something_scheduled()
    {
        // Previsti 20, 21, 22, 27 e oggi (28); completi due. Oggi è ancora aperto: pesa solo quando è fatto.
        Child("a", 1, Set(20, 21, 22, 27, 28), Set(21, 27));

        var vm = await LoadAsync();

        vm.Items[1].Value.Should().Be("50%");
        vm.Items[1].Caption.Should().Be("30 giorni");
    }

    [Fact]
    public async Task Pct30_window_starts_at_the_group_start()
    {
        // Gruppo creato il 1/10: la finestra dei 30 giorni parte dal 29/9, ma niente è previsto prima dell'inizio.
        Child("a", 1, Range(1, 28), Range(1, 28));

        var vm = await LoadAsync();

        vm.Items[1].Value.Should().Be("100%");
    }

    [Fact]
    public async Task A_child_older_than_the_group_extends_the_start_with_a_second_read()
    {
        Child("a", 20, Set(20, 21), Set(20, 21));
        _history.Children[0] = _history.Children[0] with { StartsOn = new DateOnly(2026, 9, 20), Scheduled = Set(28), Done = Set(28) };
        _group.CreatedAt = new DateTime(2026, 10, 27, 12, 0, 0, DateTimeKind.Utc);

        await LoadAsync();

        _history.Calls.Should().HaveCount(2);
        _history.Calls[1].From.Should().Be(new DateOnly(2026, 9, 20));
    }

    /// <summary>Un gruppo nato oggi, mercoledì, con dentro un'abitudine di lunedì e venerdì: la sua storia c'è già, non arriva venerdì.</summary>
    [Fact]
    public async Task A_child_not_planned_today_still_brings_its_days_to_a_new_group()
    {
        _group.CreatedAt = new DateTime(2026, 10, 28, 8, 0, 0, DateTimeKind.Utc);
        Child("a", 16, Set(16, 19, 23, 26), Set(19, 23, 26));

        var vm = await LoadAsync();

        vm.StartDay.Should().Be(D(16));
        Of(vm)[..2].Should().Equal(("3", "giorni completi di fila"), ("75%", "30 giorni"));
    }

    /// <summary>Un'astinenza mai cominciata non ha giorni da portare: comincia quando la si comincia.</summary>
    [Fact]
    public async Task An_abstinence_never_begun_does_not_move_the_start()
    {
        _group.CreatedAt = new DateTime(2026, 10, 28, 8, 0, 0, DateTimeKind.Utc);
        Child("a", 28, Set(28), []);
        Child("fumo", 10, [], []);
        _history.Children[1] = _history.Children[1] with { Type = HabitType.Resistance };

        (await LoadAsync()).StartDay.Should().Be(D(28));
    }

    [Fact]
    public async Task Goal_figure_only_with_a_goal()
    {
        Child("a", 1, Set(28), Set(28));
        var none = await LoadAsync();
        none.Items.Should().HaveCount(2);

        var goals = new FakeGoalService();
        await goals.CreateAsync(new Goal { HabitNodeId = _group.Id, Name = "Allenamenti", TargetValue = 5, PeriodType = GoalPeriodType.Open });
        var goal = new GoalProgressCardViewModel(goals, new FakeCompletionService(), new FakeMetricDefinitionService(), new FakeReferenceData(), _clock);
        await goal.LoadAsync(_group, Boundary);
        var with = await LoadAsync(goal);

        with.Items.Should().HaveCount(3);
        with.Items[2].Value.Should().Be("1 di 5");
        with.Items[2].Caption.Should().Be("Allenamenti · da sempre");
    }

    /// <summary>Contava le registrazioni fatte sul gruppo, che non esistono: diceva sempre «0 di N».</summary>
    [Theory]
    [InlineData(GoalPeriodType.Rolling, "4 di 5", "giorni completi · ultimi 7 giorni")]
    [InlineData(GoalPeriodType.Fixed, "2 di 5", null)]
    [InlineData(GoalPeriodType.Open, "6 di 5", "giorni completi · da sempre")]
    public async Task The_goal_of_a_group_counts_its_complete_days_in_the_period(GoalPeriodType period, string value, string? caption)
    {
        Child("a", 1, Range(18, 28), Set(20, 21, 23, 24, 26, 27, 28));
        Child("b", 1, Range(18, 28), Set(20, 21, 22, 23, 24, 26, 28));   // il 22 e il 27 a metà
        var goals = new FakeGoalService();
        await goals.CreateAsync(new Goal
        {
            HabitNodeId = _group.Id, Name = "G", TargetValue = 5, PeriodType = period, RollingDays = period == GoalPeriodType.Rolling ? 7 : null,
            PeriodStart = period == GoalPeriodType.Fixed ? D(19) : null, PeriodEnd = period == GoalPeriodType.Fixed ? D(22) : null,
        });
        var goal = new GoalProgressCardViewModel(goals, new FakeCompletionService(), new FakeMetricDefinitionService(), new FakeReferenceData(), _clock);
        await goal.LoadAsync(_group, Boundary);

        var vm = await LoadAsync(goal);

        vm.Items[2].Value.Should().Be(value);
        vm.Items[2].Caption.Should().Be(caption ?? $"giorni completi · {Recordum.Presentation.Formatting.DayText.Range(D(19), D(22))}",
            "il nome del gruppo sta già in testa: qui si dice che cosa conta e in quanto tempo");
    }

    /// <summary>Con un obiettivo di ogni giorno il giorno buono è quello dell'obiettivo: i giorni di fila, la percentuale e oggi
    /// parlano di lui, non del gruppo intero.</summary>
    [Fact]
    public async Task A_goal_of_every_day_sets_what_a_good_day_is()
    {
        Child("a", 20, Range(20, 28), Range(20, 28));
        Child("b", 20, Range(20, 28), Set(20, 23, 24, 25, 26, 27));
        Child("c", 20, Range(20, 28), Set(21));
        (await LoadAsync()).Items[0].Value.Should().Be("0", "il gruppo intero non l'ha mai fatto nessuno");

        var vm = await LoadWithAsync(EveryDay(2));

        Of(vm)[..3].Should().Equal(
            ("5", "giorni a obiettivo"),         // 23–27; il 22 una sola; oggi, a metà, non interrompe
            ("88%", "30 giorni"),                // sette giorni chiusi su otto
            ("1 di 2", "obiettivo di oggi"));
        Of(await LoadWithAsync(new Goal { Name = "Risveglio", TargetValue = 1, PeriodType = GoalPeriodType.Rolling, RollingDays = 1 }))[2]
            .Should().Be(("1 di 3", "Risveglio · oggi"));
    }

    [Fact]
    public async Task Only_the_chosen_habits_make_the_day()
    {
        var a = Child("a", 20, Range(20, 28), Range(20, 28));
        Child("b", 20, Range(20, 28), Set(20));

        var vm = await LoadWithAsync(EveryDay(null, a));

        Of(vm).Should().Equal(("9", "giorni a obiettivo"), ("100%", "30 giorni"), ("1 di 1", "obiettivo di oggi"), ("b", "la più saltata"));
    }

    /// <summary>Su un periodo la testa dice che cosa conta: «giorni completi» vale solo per l'obiettivo di tutto il gruppo.</summary>
    [Fact]
    public async Task Over_a_window_the_caption_says_what_makes_a_day_count()
    {
        var a = Child("Acqua", 20, Range(20, 28), Range(20, 28));
        var b = Child("Lettura", 20, Range(20, 28), Set(24, 25, 26));
        Child("Corsa", 20, Range(20, 28), Set(26, 27));

        Of(await LoadWithAsync(Last7(null)))[2].Should().Be(("1 di 5", "giorni completi · ultimi 7 giorni"));
        Of(await LoadWithAsync(Last7(2)))[2].Should().Be(("4 di 5", "giorni con almeno 2 fatte · ultimi 7 giorni"));
        Of(await LoadWithAsync(Last7(1)))[2].Should().Be(("7 di 5", "giorni con almeno una fatta · ultimi 7 giorni"));
        Of(await LoadWithAsync(Last7(null, a, b)))[2].Should().Be(("3 di 5", "giorni con le 2 scelte fatte · ultimi 7 giorni"));
        Of(await LoadWithAsync(Last7(2, a, b)))[2].Should().Be(("3 di 5", "giorni con le 2 scelte fatte · ultimi 7 giorni"), "due su due è «tutte»");
        Of(await LoadWithAsync(Last7(null, b)))[2].Should().Be(("3 di 5", "giorni con Lettura · ultimi 7 giorni"));
        Of(await LoadWithAsync(Last7(null)))[0].Item2.Should().Be("giorni completi di fila", "i giorni di fila restano del gruppo intero");
    }

    [Fact]
    public async Task A_day_with_nothing_planned_says_so_and_does_not_break_the_run()
    {
        Child("a", 20, Set(24, 25, 26, 27), Set(24, 25, 26, 27));
        Child("b", 20, Set(24, 26), Set(24, 26));

        var vm = await LoadWithAsync(EveryDay(2));

        Of(vm).Should().Equal(("4", "giorni a obiettivo"), ("100%", "30 giorni"), ("0", "in programma oggi"));
    }

    [Fact]
    public async Task Habits_without_a_plan_can_be_a_goal()
    {
        // Prima un gruppo di sole libere restava a zero qualunque cosa si facesse.
        Child("nuoto", 1, [], Set(24, 28), free: true);
        Child("corsa", 1, [], Set(25, 26), free: true);

        var vm = await LoadWithAsync(Last7(1));

        Of(vm)[2].Should().Be(("4 di 5", "giorni con almeno una fatta · ultimi 7 giorni"));
        Of(await LoadWithAsync(EveryDay(1)))[..3].Should().Equal(("1", "giorno a obiettivo"), ("14%", "30 giorni"), ("1 di 1", "obiettivo di oggi"));
    }

    /// <summary>Una libera non ha giorni previsti, quindi da sola non porta indietro l'inizio del gruppo; se conta per
    /// l'obiettivo sì, e i suoi giorni di prima contano.</summary>
    [Fact]
    public async Task A_chosen_habit_without_a_plan_can_be_older_than_the_group()
    {
        _group.CreatedAt = new DateTime(2026, 10, 27, 12, 0, 0, DateTimeKind.Utc);
        Child("a", 27, Range(27, 28), Range(27, 28));
        var swim = Child("nuoto", 20, [], Range(20, 28), free: true);

        await LoadAsync();
        _history.Calls.Should().ContainSingle().Which.From.Should().Be(D(27));

        Of(await LoadWithAsync(EveryDay(null, swim)))[..2].Should().Equal(("9", "giorni a obiettivo"), ("100%", "30 giorni"));
        _history.Calls[^1].From.Should().Be(D(20));
    }

    [Fact]
    public async Task A_goal_whose_habits_are_gone_does_not_pretend_to_count()
    {
        Child("a", 20, Range(20, 28), Range(20, 28));
        Of(await LoadWithAsync(EveryDay(null, Guid.NewGuid()))).Should().Equal(
            ("9", "giorni completi di fila"), ("100%", "30 giorni"), ("—", "obiettivo senza abitudini"));
        Of(await LoadWithAsync(Last7(1, Guid.NewGuid())))[2].Should().Be(("—", "obiettivo senza abitudini"));
    }

    [Fact]
    public async Task Most_skipped_is_the_child_with_most_misses()
    {
        Child("a", 1, Range(20, 28), Set(20, 21, 22, 23, 24, 25, 26, 27));
        Child("b", 1, Range(20, 28), Set(20, 21, 22, 23, 24));   // 25, 26, 27 mancati; oggi escluso
        Child("c", 1, Range(20, 28), Set(20, 21, 22, 23, 24, 25, 26));

        var vm = await LoadAsync();

        vm.Items.Should().HaveCount(3);
        vm.Items[2].Value.Should().Be("b");
        vm.Items[2].Caption.Should().Be("la più saltata");
    }

    [Fact]
    public async Task Most_skipped_absent_when_nothing_missed()
    {
        Child("a", 1, Range(20, 28), Range(20, 27));   // oggi mancante ma escluso

        var vm = await LoadAsync();

        vm.Items.Should().HaveCount(2);
    }

    [Fact]
    public async Task An_empty_group_has_no_figures()
    {
        var vm = await LoadAsync();

        vm.Items.Should().BeEmpty("«0 giorni completi» e «0%» giudicano un gruppo che non ha ancora niente da fare");
        vm.StartDay.Should().Be(D(1));
    }

    [Fact]
    public async Task A_group_whose_first_day_is_still_open_is_not_judged_yet()
    {
        Child("a", 28, Set(28), Set());

        Of(await LoadAsync()).Should().Equal(("0", "giorni completi di fila"), ("—", "30 giorni"));
    }
}
