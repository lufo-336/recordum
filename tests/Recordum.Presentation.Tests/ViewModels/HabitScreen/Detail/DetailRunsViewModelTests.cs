using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Detail;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Detail;

/// <summary>I periodi di un'abitudine: di fila, o senza ricadute. Oggi è martedì 22 dicembre 2026, mezzogiorno.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class DetailRunsViewModelTests : IDisposable
{
    private readonly CultureScope _italian = new("it-IT");
    public void Dispose() => _italian.Dispose();

    private static readonly DateOnly Today = new(2026, 12, 22);
    private readonly FakeStreakAggregator _streaks = new();
    private readonly FakeAbstinenceService _abstinence = new();
    private readonly Guid _habit = Guid.NewGuid();
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly ManualTickSourceFactory _ticks = new();
    private readonly DetailRunsViewModel _vm;

    public DetailRunsViewModelTests() => _vm = new DetailRunsViewModel(_streaks, _abstinence, _clock, _ticks);

    private DetailSubject Subject(HabitType type = HabitType.Action, HabitConfig? config = null) => new(
        new HabitNode { Id = _habit, HabitType = type, NodeType = NodeType.Habit, Name = "h" }, config, DayBoundary.Utc, new DateOnly(2026, 1, 1), Today,
        ChartMeasures.Of(type, config, [], [], []), null);

    private void Run(int month, int day, int length, bool current = false)
    {
        var start = new DateOnly(2026, month, day);
        _streaks.Runs.Add(new StreakRun(start, start.AddDays(length - 1), length, current));
    }

    private void Period(DateTime start, DateTime? end)
    {
        if (!_abstinence.Periods.TryGetValue(_habit, out var list)) _abstinence.Periods[_habit] = list = [];
        static long Ms(DateTime t) => new DateTimeOffset(t, TimeSpan.Zero).ToUnixTimeMilliseconds();
        list.Add(new AbstinencePeriod { Id = Guid.NewGuid(), HabitNodeId = _habit, StartedAtMs = Ms(start), EndedAtMs = end is { } e ? Ms(e) : null });
    }

    // ---- giorni di fila ----

    [Fact]
    public async Task The_five_longest_from_the_longest_down()
    {
        foreach (var (month, length) in new[] { (1, 3), (2, 9), (3, 4), (4, 20), (5, 2), (6, 6), (7, 5) }) Run(month, 1, length);
        await _vm.LoadAsync(Subject());
        _vm.Title.Should().Be("I periodi più lunghi");
        _vm.Items.Select(i => i.Length).Should().Equal("20 giorni", "9 giorni", "6 giorni", "5 giorni", "4 giorni");
        _vm.Items[0].When.Should().Be("1–20 apr 2026");
        _vm.Items[0].Fraction.Should().Be(1);
        _vm.Items[1].Fraction.Should().BeApproximately(0.45, 0.001);
        _streaks.LastRange.Should().Be((new DateOnly(2026, 1, 1), Today));
    }

    [Fact]
    public async Task The_one_going_on_is_there_even_if_it_is_short_and_says_it()
    {
        foreach (var (month, length) in new[] { (1, 13), (2, 9), (3, 14), (4, 20), (5, 12) }) Run(month, 1, length);
        Run(12, 20, 3, current: true);
        await _vm.LoadAsync(Subject());
        _vm.Items.Should().HaveCount(6);
        _vm.Items[^1].Should().Match<DetailRun>(i => i.IsCurrent && i.Length == "3 giorni" && i.When == "dal 20 dic 2026, in corso");
        _vm.Items.Count(i => i.IsCurrent).Should().Be(1);
    }

    [Fact]
    public async Task Of_two_as_long_the_latest_comes_first()
    {
        Run(3, 1, 5);
        Run(8, 1, 5);
        await _vm.LoadAsync(Subject());
        _vm.Items.Select(i => i.When).Should().Equal("1–5 ago 2026", "1–5 mar 2026");
    }

    [Fact]
    public async Task A_day_alone_is_not_in_a_row()
    {
        Run(3, 1, 1);
        Run(8, 1, 1);
        await _vm.LoadAsync(Subject());
        _vm.Items.Should().BeEmpty();
        _vm.EmptyText.Should().Be("Ancora nessun giorno di fila.");
    }

    [Fact]
    public async Task Counted_by_weeks_it_says_weeks_and_whole_ones()
    {
        // Contando a settimane il motore segna la domenica in cui la settimana si chiude: il periodo comincia il lunedì prima.
        _streaks.Runs.Add(new StreakRun(new DateOnly(2026, 11, 8), new DateOnly(2026, 11, 22), 3));
        await _vm.LoadAsync(Subject(config: new HabitConfig { StreakMode = StreakMode.Weekly }));
        _vm.Items.Single().Should().Match<DetailRun>(i => i.Length == "3 settimane" && i.When == "2–22 nov 2026");
        _streaks.Runs.Clear();
        await _vm.LoadAsync(Subject(config: new HabitConfig { StreakMode = StreakMode.Weekly }));
        _vm.EmptyText.Should().Be("Ancora nessuna settimana di fila.");
    }

    // ---- astinenza ----

    [Fact]
    public async Task Of_an_abstinence_every_period_the_latest_first()
    {
        Period(new(2026, 9, 1, 8, 0, 0), new(2026, 10, 12, 14, 0, 0));
        Period(new(2026, 10, 12, 14, 0, 0), new(2026, 10, 22, 14, 0, 0));
        Period(new(2026, 12, 20, 6, 0, 0), null);
        await _vm.LoadAsync(Subject(HabitType.Resistance));
        _vm.Title.Should().Be("Periodi");
        _vm.Items.Select(i => (i.When, i.Length, i.IsCurrent)).Should().Equal(
            ("dal 20 dic 2026, in corso", "2g 6h", true), ("12–22 ott 2026", "10g 0h", false), ("1 set – 12 ott 2026", "41g 6h", false));
        _vm.Items[2].Fraction.Should().Be(1);
        _vm.Caption.Should().Be("In media 17g 20h. Il più lungo: 41g 6h.");
    }

    [Fact]
    public async Task A_period_of_no_length_is_a_repair_and_stays_out()
    {
        Period(new(2026, 9, 1, 8, 0, 0), new(2026, 9, 1, 8, 0, 0));
        Period(new(2026, 10, 12, 14, 0, 0), null);
        await _vm.LoadAsync(Subject(HabitType.Resistance));
        _vm.Items.Should().ContainSingle();
        _vm.Caption.Should().BeNull("di un periodo solo la media è lui");
    }

    [Fact]
    public async Task Many_periods_keep_the_latest_and_say_how_many_there_are()
    {
        for (var i = 0; i < 14; i++) Period(new DateTime(2026, 1, 1).AddDays(20 * i), new DateTime(2026, 1, 1).AddDays(20 * i + 10));
        await _vm.LoadAsync(Subject(HabitType.Resistance));
        _vm.Items.Should().HaveCount(10);
        _vm.Items[0].When.Should().Be("18–28 set 2026");
        _vm.Title.Should().Be("Periodi, gli ultimi 10 di 14");
    }

    [Fact]
    public async Task Not_started_yet()
    {
        await _vm.LoadAsync(Subject(HabitType.Resistance));
        _vm.Items.Should().BeEmpty();
        _vm.EmptyText.Should().Be("Non avviata");
    }

    [Fact]
    public async Task The_one_going_on_grows_while_you_look()
    {
        Period(new(2026, 10, 12, 14, 0, 0), new(2026, 10, 22, 14, 0, 0));
        Period(new(2026, 12, 20, 6, 0, 0), null);
        await _vm.LoadAsync(Subject(HabitType.Resistance));
        var rewritten = 0;
        _vm.PropertyChanged += (_, e) => rewritten += e.PropertyName == nameof(_vm.Items) ? 1 : 0;

        _clock.Advance(TimeSpan.FromMinutes(1));
        _ticks.FireAll();
        rewritten.Should().Be(0, "a ore e giorni un minuto non cambia niente");
        _clock.Advance(TimeSpan.FromHours(1));
        _ticks.FireAll();
        _vm.Items.Select(i => i.Length).Should().Equal("2g 7h", "10g 0h");
        rewritten.Should().Be(1);

        _vm.Dispose();
        _ticks.Sources.Should().OnlyContain(t => t.IsDisposed);
    }
}
