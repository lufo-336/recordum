using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Goals;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitEditor.Sections;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitEditor;

[Collection(ProcessGlobalCultureCollection.Name)]
public class GoalSectionViewModelTests
{
    private readonly FakeGoalService _goals = new();
    private readonly FakeMetricDefinitionService _metrics = new();
    private readonly FakeReferenceData _refData = new();
    private readonly HabitNode _node = new() { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Acqua" };

    private GoalSectionViewModel CreateSut()
    {
        var sut = new GoalSectionViewModel(_goals, _metrics, _refData);
        sut.LoadAsync(_node).GetAwaiter().GetResult();
        return sut;
    }

    private async Task<Goal?> SavedAsync()
    {
        await Task.Delay(20);
        return await _goals.GetActiveAsync(_node.Id);
    }

    private async Task<MetricDefinition> FieldAsync(string name, MetricType type, UnitOfMeasure? unit = null, Guid? scale = null, int order = 0)
    {
        var field = new MetricDefinition
        {
            Id = Guid.NewGuid(), HabitNodeId = _node.Id, Name = name, Type = type, UnitOfMeasureId = unit?.Id, ScaleTemplateId = scale, SortOrder = order,
        };
        await _metrics.CreateAsync(field);
        return field;
    }

    private UnitOfMeasure Unit(string code, string? symbol, string name)
    {
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Code = code, Symbol = symbol, Name = name, IsOfficial = true };
        _refData.Units.Add(unit);
        return unit;
    }

    [Fact]
    public async Task A_target_is_enough_for_a_goal_of_every_day()
    {
        var sut = CreateSut();
        sut.TargetValue = 8m;

        var saved = (await SavedAsync())!;
        (saved.TargetValue, saved.PeriodType, saved.RollingDays, saved.MetricDefinitionId).Should().Be((8m, GoalPeriodType.Rolling, 1, null));
        saved.Name.Should().Be("Acqua", "senza un nome suo prende quello dell'abitudine");
        sut.Status.Should().Be(EditorStatus.Saved);
        sut.Period.Should().Be(GoalPeriodChoice.EachDay);
    }

    [Fact]
    public async Task A_name_or_a_period_alone_do_not_make_a_goal()
    {
        // Prima bastava scrivere il nome: nasceva un obiettivo di zero, e il Dettaglio diceva «0 di 0 volte».
        var sut = CreateSut();
        sut.GoalName = "Bere di più";
        sut.Period = GoalPeriodChoice.AllTime;

        (await SavedAsync()).Should().BeNull();
        sut.Status.Should().Be(EditorStatus.Idle);
        sut.HasGoal.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public async Task Emptying_the_target_takes_the_goal_away(int? emptied)
    {
        await _goals.CreateAsync(new Goal { HabitNodeId = _node.Id, Name = "Bere", TargetValue = 8, PeriodType = GoalPeriodType.Open });
        var sut = CreateSut();
        sut.HasGoal.Should().BeTrue();

        sut.TargetValue = emptied;

        (await SavedAsync()).Should().BeNull();
        sut.HasGoal.Should().BeFalse();
        sut.Status.Should().Be(EditorStatus.Saved);
    }

    [Fact]
    public async Task The_remove_command_does_the_same_and_forgets_the_name()
    {
        await _goals.CreateAsync(new Goal { HabitNodeId = _node.Id, Name = "Bere", TargetValue = 8, PeriodType = GoalPeriodType.Open });
        var sut = CreateSut();

        await sut.RemoveGoalCommand.ExecuteAsync(null);

        (await SavedAsync()).Should().BeNull();
        (sut.TargetValue, sut.GoalName, sut.Period).Should().Be((null, "", GoalPeriodChoice.EachDay));
        sut.RemoveGoalCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task A_goal_of_zero_left_by_the_old_configura_reads_as_no_goal()
    {
        await _goals.CreateAsync(new Goal { HabitNodeId = _node.Id, Name = "", TargetValue = 0, PeriodType = GoalPeriodType.Open });
        var sut = CreateSut();

        sut.TargetValue.Should().BeNull();
        sut.Summary.Should().Be(Recordum.Presentation.Resources.Strings.Editor_Summary_NoGoal);
        sut.RemoveGoalCommand.CanExecute(null).Should().BeTrue("il Dettaglio la mostra ancora: si deve poter togliere");
    }

    [Fact]
    public async Task Negative_target_errors_and_does_not_persist()
    {
        var sut = CreateSut();
        sut.TargetValue = -1m;
        (await SavedAsync()).Should().BeNull();
        sut.Status.Should().Be(EditorStatus.Error);
    }

    [Theory]
    [InlineData(GoalPeriodChoice.EachDay, GoalPeriodType.Rolling, 1)]
    [InlineData(GoalPeriodChoice.LastDays, GoalPeriodType.Rolling, 7)]
    [InlineData(GoalPeriodChoice.AllTime, GoalPeriodType.Open, null)]
    public async Task Each_period_is_saved_as_soon_as_it_is_chosen(GoalPeriodChoice choice, GoalPeriodType type, int? days)
    {
        var sut = CreateSut();
        sut.Period = GoalPeriodChoice.Dates;
        sut.TargetValue = 30m;
        sut.Period = choice;

        var saved = (await SavedAsync())!;
        (saved.PeriodType, saved.RollingDays, saved.PeriodStart, saved.PeriodEnd).Should().Be((type, days, null, null));
        sut.Status.Should().Be(EditorStatus.Saved);
        sut.AsksDays.Should().Be(choice == GoalPeriodChoice.LastDays);
        sut.AsksDates.Should().BeFalse();
    }

    [Fact]
    public async Task The_last_days_need_a_number_above_zero()
    {
        var sut = CreateSut();
        sut.TargetValue = 30m;
        sut.Period = GoalPeriodChoice.LastDays;
        sut.RollingDays = 30;
        (await SavedAsync())!.RollingDays.Should().Be(30);

        foreach (var wrong in new int?[] { 0, null, -3 })
        {
            sut.RollingDays = wrong;
            (await SavedAsync())!.RollingDays.Should().Be(30, "una finestra impossibile non sostituisce quella salvata");
            sut.Status.Should().Be(EditorStatus.Error);
            sut.Period.Should().Be(GoalPeriodChoice.LastDays, "la casella dei giorni resta a schermo per correggere");
        }

        sut.RollingDays = 14;
        (await SavedAsync())!.RollingDays.Should().Be(14);
        sut.Status.Should().Be(EditorStatus.Saved);
    }

    [Fact]
    public async Task One_day_typed_among_the_last_days_keeps_the_box_until_the_section_is_reopened()
    {
        var sut = CreateSut();
        sut.TargetValue = 30m;
        sut.Period = GoalPeriodChoice.LastDays;
        sut.RollingDays = 1;

        (await SavedAsync())!.RollingDays.Should().Be(1);
        sut.Period.Should().Be(GoalPeriodChoice.LastDays, "la casella non sparisce sotto le dita");
        await sut.LoadAsync(_node);
        sut.Period.Should().Be(GoalPeriodChoice.EachDay);
    }

    [Fact]
    public async Task Two_dates_make_a_goal_and_one_alone_or_backwards_does_not()
    {
        var (from, to) = (new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var sut = CreateSut();
        sut.TargetValue = 12m;
        sut.Period = GoalPeriodChoice.Dates;
        sut.AsksDates.Should().BeTrue();
        sut.Status.Should().Be(EditorStatus.Error, "servono due date");

        sut.PeriodStart = from;
        sut.Status.Should().Be(EditorStatus.Error);
        (await SavedAsync())!.PeriodType.Should().Be(GoalPeriodType.Rolling, "finché mancano le date resta quello di prima");

        sut.PeriodEnd = to;
        var saved = (await SavedAsync())!;
        (saved.PeriodType, saved.PeriodStart, saved.PeriodEnd, saved.RollingDays).Should().Be((GoalPeriodType.Fixed, from, to, null));
        sut.Status.Should().Be(EditorStatus.Saved);

        sut.PeriodEnd = from.AddDays(-1);
        sut.Status.Should().Be(EditorStatus.Error, "la fine non viene prima dell'inizio");
        (await SavedAsync())!.PeriodEnd.Should().Be(to);
    }

    /// <summary>Un obiettivo nuovo contava quante volte si registra anche per un'abitudine a litri: «3 di 2 volte».</summary>
    [Fact]
    public async Task A_new_goal_counts_what_the_habit_measures()
    {
        var litres = await FieldAsync("Quantità", MetricType.Decimal, Unit("l", "l", "Liters"));
        var sut = CreateSut();
        sut.Measures.Select(m => m.MetricId).Should().Equal(litres.Id, null);
        sut.ShowsMeasures.Should().BeTrue();
        sut.TargetUnit.Should().Be("l");

        sut.TargetValue = 2m;
        (await SavedAsync())!.MetricDefinitionId.Should().Be(litres.Id);

        sut.Measure = sut.Measures[^1];
        (await SavedAsync())!.MetricDefinitionId.Should().BeNull();
    }

    [Fact]
    public async Task What_cannot_add_up_is_not_offered()
    {
        // Un livello, un peso e un testo non hanno un totale; il tempo e i chilometri sì.
        await FieldAsync("Qualità", MetricType.Integer, scale: Guid.NewGuid(), order: 0);
        await FieldAsync("Peso", MetricType.Decimal, Unit("kg", "kg", "Kilograms"), order: 1);
        await FieldAsync("Commento", MetricType.Text, order: 2);
        var time = await FieldAsync("Durata", MetricType.Seconds, Unit("minutes", "min", "Minutes"), order: 3);
        var km = await FieldAsync("Distanza", MetricType.Decimal, Unit("km", "km", "Kilometers"), order: 4);

        CreateSut().Measures.Select(m => m.MetricId).Should().Equal(time.Id, km.Id, null);
    }

    [Fact]
    public async Task Without_anything_to_measure_there_is_nothing_to_choose()
    {
        using var it = new CultureScope("it-IT");
        await FieldAsync("Commento", MetricType.Text);
        var sut = CreateSut();
        sut.ShowsMeasures.Should().BeFalse();
        sut.TargetUnit.Should().Be("volte");
        sut.TargetValue = 1m;
        sut.TargetUnit.Should().Be("volta");
    }

    [Fact]
    public async Task A_saved_goal_keeps_the_measure_it_was_made_with_even_when_it_would_not_be_offered()
    {
        var kilos = await FieldAsync("Peso", MetricType.Decimal, Unit("kg", "kg", "Kilograms"));
        await _goals.CreateAsync(new Goal { HabitNodeId = _node.Id, Name = "Sollevare", TargetValue = 1000, PeriodType = GoalPeriodType.Open, MetricDefinitionId = kilos.Id });
        var sut = CreateSut();
        sut.Measure!.MetricId.Should().Be(kilos.Id);

        sut.TargetValue = 2000m;
        (await SavedAsync())!.MetricDefinitionId.Should().Be(kilos.Id);
    }

    [Fact]
    public async Task A_field_added_meanwhile_can_be_chosen_and_does_not_change_the_goal()
    {
        var sut = CreateSut();
        sut.TargetValue = 3m;
        var saves = new List<string?>();
        sut.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(sut.Status)) saves.Add(e.PropertyName); };

        var km = await FieldAsync("Distanza", MetricType.Decimal, Unit("km", "km", "Kilometers"));
        await sut.RefreshMeasuresAsync();

        sut.Measures.Select(m => m.MetricId).Should().Equal(km.Id, null);
        sut.Measure!.MetricId.Should().BeNull("un obiettivo già scritto non cambia da solo");
        saves.Should().BeEmpty("rileggere i campi non salva");
        (await SavedAsync())!.MetricDefinitionId.Should().BeNull();
    }

    [Fact]
    public async Task With_the_field_it_counts_the_goal_goes_away_too()
    {
        var km = await FieldAsync("Distanza", MetricType.Decimal, Unit("km", "km", "Kilometers"));
        var sut = CreateSut();
        sut.TargetValue = 3m;
        await _metrics.DeleteAsync(km.Id);
        _goals.Store.Clear();   // lo toglie il servizio, insieme al campo

        await sut.RefreshMeasuresAsync();

        (sut.HasGoal, sut.TargetValue, sut.Measure!.MetricId).Should().Be((false, null, null));
        sut.TargetUnit.Should().NotBe("km");
    }

    /// <summary>L'obiettivo di un gruppo contava le registrazioni fatte sul gruppo, che non esistono: diceva sempre «0 di N».</summary>
    [Fact]
    public async Task A_group_counts_its_complete_days_over_a_window()
    {
        using var it = new CultureScope("it-IT");
        var group = new HabitNode { Id = Guid.NewGuid(), NodeType = NodeType.Group, Name = "Mattina" };
        var sut = new GoalSectionViewModel(_goals, _metrics, _refData);
        await sut.LoadAsync(group);

        sut.Periods.Should().Equal([GoalPeriodChoice.LastDays, GoalPeriodChoice.Dates, GoalPeriodChoice.AllTime], "un giorno completo «ogni giorno» non è un traguardo");
        sut.ShowsMeasures.Should().BeFalse();
        sut.TargetUnit.Should().Be("giorni completi");
        sut.TargetValue = 5m;

        await Task.Delay(20);
        var saved = (await _goals.GetActiveAsync(group.Id))!;
        (saved.PeriodType, saved.RollingDays, saved.MetricDefinitionId, saved.Name).Should().Be((GoalPeriodType.Rolling, 7, null, "Mattina"));
        sut.Summary.Should().Be("5 giorni completi · ultimi 7 giorni");

        saved.RollingDays = 1;
        await sut.LoadAsync(group);
        (sut.Period, sut.RollingDays).Should().Be((GoalPeriodChoice.LastDays, 1), "la voce «ogni giorno» per un gruppo non c'è");
        await sut.LoadAsync(_node);
        sut.Periods.Should().HaveCount(4);
        sut.Period.Should().Be(GoalPeriodChoice.EachDay);
    }

    [Fact]
    public void The_choice_box_cannot_empty_the_measure()
    {
        // Una ComboBox a cui cambia l'elenco scrive null nella proprietà legata.
        var sut = CreateSut();
        sut.TargetValue = 3m;
        var before = sut.Measure;
        sut.Measure = null;
        sut.Measure.Should().Be(before);
    }

    [Fact]
    public void Every_kind_of_node_can_have_a_goal_except_an_abstinence()
    {
        var sut = new GoalSectionViewModel(_goals);
        foreach (var type in Enum.GetValues<HabitType>())
            sut.IsApplicable(NodeType.Habit, type).Should().Be(type != HabitType.Resistance, $"{type}: di un'astinenza nessuna schermata mostra l'obiettivo");
        sut.IsApplicable(NodeType.Group, null).Should().BeTrue();
    }
}
