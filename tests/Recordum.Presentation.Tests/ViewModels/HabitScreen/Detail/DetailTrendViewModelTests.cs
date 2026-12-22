using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Data.SeedData;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Detail;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Detail;

/// <summary>L'andamento di un'abitudine: quanto indietro, raggruppato come, e detto in una frase. Oggi è martedì 22 dicembre 2026.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class DetailTrendViewModelTests : IDisposable
{
    private readonly CultureScope _italian = new("it-IT");
    public void Dispose() => _italian.Dispose();

    private static readonly DateOnly Today = new(2026, 12, 22);
    private readonly FakeHabitSeriesQueryService _series = new();
    private readonly Guid _habit = Guid.NewGuid();
    private readonly DetailTrendViewModel _vm;

    public DetailTrendViewModelTests() => _vm = new DetailTrendViewModel(_series);

    private static DateOnly Day(int month, int day, int year = 2026) => new(year, month, day);

    private static MetricDefinition Field(string name, string unit, MetricType type = MetricType.Decimal)
        => new() { Id = Guid.NewGuid(), Name = name, Type = type, UnitOfMeasureId = UnitOfMeasureSeed.All.First(u => u.Code == unit).Id };

    private DetailSubject Subject(HabitType type, HabitConfig? config = null, DateOnly? start = null, Goal? goal = null, params MetricDefinition[] fields) => new(
        new HabitNode { Id = _habit, HabitType = type, NodeType = NodeType.Habit, Name = "h" }, config, DayBoundary.Utc, start ?? Day(1, 1), Today,
        ChartMeasures.Of(type, config, fields, UnitOfMeasureSeed.All, []), goal);

    // ---- i giorni fatti ----

    [Fact]
    public async Task With_a_choice_the_name_of_the_chart_says_which_measure()
    {
        await _vm.LoadAsync(Subject(HabitType.Action));
        _vm.Chart!.Title.Should().Be("Andamento");
        await _vm.LoadAsync(Subject(HabitType.Counter, fields: Field("Distanza", "km")));
        _vm.Chart!.Title.Should().Be("Andamento, Distanza");
    }

    [Fact]
    public async Task What_is_done_or_not_is_counted_in_whole_weeks()
    {
        _series.Add(_habit, SeriesWhat.Days, Day(11, 23), 1);   // il lunedì della prima settimana: il 30° giorno indietro è martedì 24… e la settimana si vede intera
        _series.Add(_habit, SeriesWhat.Days, Day(12, 21), 1);
        _series.Add(_habit, SeriesWhat.Days, Day(12, 22), 1);
        await _vm.LoadAsync(Subject(HabitType.Action));

        var chart = _vm.Chart!;
        chart.Kind.Should().Be(ChartKind.Bar);
        (chart.XAxis.Scale, chart.XAxis.Step, chart.XAxis.From, chart.XAxis.To).Should().Be((ChartScale.Time, 7d, Day(11, 23).DayNumber, Day(12, 27).DayNumber));
        chart.YAxis.Label.Should().Be("giorni a settimana");
        chart.Series.Single().Points.Select(p => (p.Where, p.Reading)).Should().Equal(("23–29 nov 2026", "1 giorno"), ("21–27 dic 2026 (in corso)", "2 giorni"));
        chart.Series.Single().ColorHex.Should().BeNull("il colore è quello dell'abitudine sulla cui schermata sta");
    }

    [Theory]
    [InlineData(TrendRange.Days30, "2026-11-23", 7)]
    [InlineData(TrendRange.Days90, "2026-09-21", 7)]
    [InlineData(TrendRange.Year, "2025-12-22", 7)]
    [InlineData(TrendRange.All, "2023-02-27", 0)]
    public async Task Days_go_by_weeks_and_a_long_story_by_months(TrendRange range, string first, int step)
    {
        await _vm.LoadAsync(Subject(HabitType.Action, start: Day(3, 1, 2023)));
        await _vm.SetRangeAsync(range);
        var axis = _vm.Chart!.XAxis;
        axis.Step.Should().Be(step == 0 ? 30 : step);
        axis.From.Should().Be(range == TrendRange.All ? Day(3, 1, 2023).DayNumber : DateOnly.Parse(first, System.Globalization.CultureInfo.InvariantCulture).DayNumber);
    }

    // ---- le quantità ----

    [Theory]
    [InlineData(TrendRange.Days30, 1, "km al giorno")]
    [InlineData(TrendRange.Days90, 1, "km al giorno")]
    [InlineData(TrendRange.Year, 7, "km a settimana")]
    public async Task What_adds_up_goes_day_by_day_until_it_would_not_fit(TrendRange range, int step, string label)
    {
        var km = Field("Distanza", "km");
        await _vm.LoadAsync(Subject(HabitType.Counter, fields: km));
        await _vm.SetRangeAsync(range);
        _vm.Chart!.XAxis.Step.Should().Be(step);
        _vm.Chart.YAxis.Label.Should().Be(label);
        _vm.Chart.Kind.Should().Be(ChartKind.Bar);
        if (range == TrendRange.Days30) _vm.Chart.XAxis.From.Should().Be(Today.AddDays(-29).DayNumber);
    }

    [Fact]
    public async Task What_is_read_is_a_line_and_all_of_it_starts_with_the_habit()
    {
        var kg = Field("Peso", "kg");
        _series.Add(_habit, SeriesWhat.Measure, kg.Id, Day(12, 1), 72.4m);
        await _vm.LoadAsync(Subject(HabitType.Counter, start: Day(11, 30), fields: kg));
        await _vm.SetRangeAsync(TrendRange.All);
        _vm.Chart!.Kind.Should().Be(ChartKind.Line);
        (_vm.Chart.XAxis.Step, _vm.Chart.XAxis.From, _vm.Chart.XAxis.To).Should().Be((1d, Day(11, 30).DayNumber, Today.DayNumber));
        _vm.Chart.Series.Single().Points.Single().Reading.Should().Be("72,4 kg");
    }

    // ---- la frase ----

    [Fact]
    public async Task The_sentence_says_the_average_and_the_one_before()
    {
        for (var i = 0; i < 12; i++) _series.Add(_habit, SeriesWhat.Days, Today.AddDays(-2 * i), 1);           // 12 in 30 giorni
        for (var i = 0; i < 6; i++) _series.Add(_habit, SeriesWhat.Days, Today.AddDays(-30 - 2 * i), 1);       // 6 nei 30 prima
        await _vm.LoadAsync(Subject(HabitType.Action));
        _vm.Caption.Should().Be("In media 2,8 giorni a settimana. Nei 30 giorni prima: 1,4 giorni a settimana.");
        _vm.Chart!.Summary.Should().Be(_vm.Caption);
    }

    [Fact]
    public async Task The_average_starts_with_the_habit_and_there_is_no_before()
    {
        // Cominciata da due settimane e fatta quattro volte: due a settimana, non una ogni sette giorni e mezzo.
        foreach (var d in new[] { 9, 12, 16, 20 }) _series.Add(_habit, SeriesWhat.Days, Day(12, d), 1);
        await _vm.LoadAsync(Subject(HabitType.Action, start: Day(12, 9)));
        _vm.Caption.Should().Be("In media 2 giorni a settimana.");
    }

    [Fact]
    public async Task All_of_it_has_no_before_to_compare_with()
    {
        _series.Add(_habit, SeriesWhat.Days, Day(12, 9), 1);
        await _vm.LoadAsync(Subject(HabitType.Action));
        await _vm.SetRangeAsync(TrendRange.All);
        _vm.Caption.Should().StartWith("In media").And.NotContain("prima");
    }

    [Fact]
    public async Task With_nothing_in_the_period_it_says_so_and_draws_nothing()
    {
        _series.Add(_habit, SeriesWhat.Days, Day(8, 9), 1);
        await _vm.LoadAsync(Subject(HabitType.Action));
        _vm.Chart!.Series.Single().Points.Should().BeEmpty();
        _vm.Chart.EmptyText.Should().Be("Niente registrato in questo periodo.");
        _vm.Caption.Should().BeNull();
    }

    // ---- le righe di confronto ----

    [Fact]
    public async Task The_schedule_is_a_line_across_the_weeks()
    {
        await _vm.LoadAsync(Subject(HabitType.Action, new HabitConfig { ScheduleType = ScheduleType.WeeklyX, ScheduleWeeklyTarget = 3 }));
        _vm.Chart!.References.Should().Equal(new ChartReference(3, "3 volte a settimana"));
        await _vm.LoadAsync(Subject(HabitType.Action, new HabitConfig { ScheduleType = ScheduleType.SpecificDays, ScheduleDaysJson = """["Mon","Wed","Fri"]""" }));
        _vm.Chart!.References.Should().Equal(new ChartReference(3, "3 volte a settimana"));
        await _vm.LoadAsync(Subject(HabitType.Action, new HabitConfig { ScheduleType = ScheduleType.Daily }));
        _vm.Chart!.References.Should().BeEmpty("tutti i giorni è il bordo del grafico");
        await _vm.LoadAsync(Subject(HabitType.Action, new HabitConfig { ScheduleType = ScheduleType.WeeklyX, ScheduleWeeklyTarget = 1 }));
        _vm.Chart!.References.Should().Equal(new ChartReference(1, "1 volta a settimana"));
    }

    [Fact]
    public async Task A_goal_is_a_line_when_its_days_are_those_of_a_bar()
    {
        var km = Field("Distanza", "km");
        var weekly = new Goal { TargetValue = 20, PeriodType = GoalPeriodType.Rolling, RollingDays = 7, MetricDefinitionId = km.Id };
        await _vm.LoadAsync(Subject(HabitType.Counter, goal: weekly, fields: km));
        _vm.Chart!.References.Should().BeEmpty("un obiettivo a settimana non si confronta con un giorno");
        await _vm.SetRangeAsync(TrendRange.Year);
        _vm.Chart!.References.Should().Equal(new ChartReference(20, "Obiettivo: 20 km"));

        var daily = new Goal { TargetValue = 5, PeriodType = GoalPeriodType.Rolling, RollingDays = 1, MetricDefinitionId = km.Id };
        await _vm.LoadAsync(Subject(HabitType.Counter, goal: daily, fields: km));
        await _vm.SetRangeAsync(TrendRange.Days30);
        _vm.Chart!.References.Should().Equal(new ChartReference(5, "Obiettivo: 5 km"));
    }

    [Fact]
    public async Task A_goal_typed_in_hours_meets_values_kept_in_seconds()
    {
        var study = Field("Studio", "hours", MetricType.Seconds);
        var goal = new Goal { TargetValue = 1.5m, PeriodType = GoalPeriodType.Rolling, RollingDays = 1, MetricDefinitionId = study.Id };
        await _vm.LoadAsync(Subject(HabitType.Counter, goal: goal, fields: study));
        _vm.Chart!.References.Should().Equal(new ChartReference(5400, "Obiettivo: 1 h 30 min"));
    }

    // ---- quale misura ----

    [Fact]
    public async Task With_more_than_one_measure_one_chooses_and_the_choice_stays()
    {
        var (kg, reps) = (Field("Carico", "kg"), Field("Ripetizioni", "reps", MetricType.Integer));
        reps.SortOrder = 1;
        var workout = Subject(HabitType.Counter, new HabitConfig { Repeatable = true }, fields: [kg, reps]);
        await _vm.LoadAsync(workout);
        _vm.HasSeveralMeasures.Should().BeTrue();
        _vm.Measures.Select(m => m.Name).Should().Equal("Carico, il più alto", "Ripetizioni", "Serie");
        _vm.SelectedMeasure!.Name.Should().Be("Carico, il più alto");

        await _vm.SetMeasureAsync(_vm.Measures[1]);
        _vm.Chart!.YAxis.Label.Should().Be("ripetizioni al giorno");

        // Dopo una registrazione tutto si rilegge: chi guardava le ripetizioni continua a guardarle.
        await _vm.LoadAsync(Subject(HabitType.Counter, new HabitConfig { Repeatable = true }, fields: [kg, reps]));
        _vm.SelectedMeasure!.Name.Should().Be("Ripetizioni");
        _vm.Measures.Should().Contain(_vm.SelectedMeasure);
    }

    [Fact]
    public async Task An_empty_selection_from_the_picker_changes_nothing()
    {
        // Cambiando elenco, la casella scrive null nella scelta prima di rileggerla.
        await _vm.LoadAsync(Subject(HabitType.Action));
        var before = _vm.SelectedMeasure;
        _vm.SelectedMeasure = null;
        _vm.SelectedMeasure.Should().Be(before);
    }

    [Fact]
    public async Task Of_two_loads_the_last_one_wins()
    {
        _series.Add(_habit, SeriesWhat.Days, Day(12, 9), 1);
        var gate = new TaskCompletionSource();
        _series.Gate = () => gate.Task;
        var slow = _vm.LoadAsync(Subject(HabitType.Action));
        _series.Gate = null;
        await _vm.SetRangeAsync(TrendRange.Year);
        gate.SetResult();
        await slow;
        _vm.Range.Should().Be(TrendRange.Year);
        _vm.Chart!.XAxis.From.Should().Be(Day(12, 22, 2025).DayNumber);
    }
}
