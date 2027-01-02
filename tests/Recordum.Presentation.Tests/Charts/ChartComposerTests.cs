using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Data.SeedData;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Tests.Fixtures;
using Xunit;

namespace Recordum.Presentation.Tests.Charts;

/// <summary>Un grafico dell'utente, dalle sue scelte a ciò che si disegna. Oggi è martedì 22 dicembre 2026.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class ChartComposerTests : IDisposable
{
    private readonly CultureScope _italian = new("it-IT");
    public void Dispose() => _italian.Dispose();

    private static readonly DateOnly Today = new(2026, 12, 22);
    private readonly FakeHabitNodeService _nodes = new();
    private readonly FakeHabitConfigService _configs = new();
    private readonly FakeMetricDefinitionService _metrics = new();
    private readonly FakeReferenceData _refData = new();
    private readonly FakeHabitSeriesQueryService _series = new();
    private readonly FakeHabitStartQueryService _starts = new() { Start = new DateOnly(2026, 1, 1) };
    private readonly FakeResetTimeResolver _days = new();
    private readonly ScaleTemplate _mood = new() { Id = Guid.NewGuid(), Name = "Umore", MinValue = 1, MaxValue = 5 };

    public ChartComposerTests()
    {
        _refData.Units.Clear();
        _refData.Units.AddRange(UnitOfMeasureSeed.All);
        _refData.Scales.Add(_mood);
    }

    private ChartComposer Composer(FakeClock? clock = null) => new(_nodes, _configs, _metrics, _refData, _series, _starts, _days,
        clock ?? new FakeClock(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero)));

    private HabitNode Habit(string name, HabitType type = HabitType.Action, string color = "#3B82F6")
    {
        var node = new HabitNode { Id = Guid.NewGuid(), Name = name, NodeType = NodeType.Habit, HabitType = type, Color = color };
        _nodes.Store[node.Id] = node;
        return node;
    }

    private HabitNode Measured(string name) => Habit(name, HabitType.Counter);

    private MetricDefinition Field(HabitNode habit, string name, string? unit = null, ScaleTemplate? scale = null)
    {
        var field = new MetricDefinition
        {
            Id = Guid.NewGuid(), HabitNodeId = habit.Id, Name = name, Type = MetricType.Decimal, SortOrder = _metrics.Store.Count,
            UnitOfMeasureId = unit is null ? null : UnitOfMeasureSeed.All.First(u => u.Code == unit).Id, ScaleTemplateId = scale?.Id,
        };
        _metrics.Store[field.Id] = field;
        return field;
    }

    private static ChartSeries Line(HabitNode habit, MetricDefinition? field = null, string? label = null, string? color = null)
        => new() { Id = Guid.NewGuid(), HabitNodeId = habit.Id, ElementId = field?.Id, Label = label, Color = color };

    private Task<ChartPicture> ComposeAsync(ChartKind kind, ChartConfig config, params ChartSeries[] lines)
        => Composer().ComposeAsync(new Chart { Name = "g", ChartType = ChartKindParser.ToToken(kind), ConfigJson = config.ToJson() }, [.. lines.Select((l, i) => { l.SortOrder = i; return l; })]);

    private static readonly ChartConfig Weekly = new(Bucket: "weekly");

    // ---- da quando a quando ----

    [Fact]
    public async Task The_period_ends_on_the_day_of_the_app()
    {
        // Le 22:30 UTC del 18 sono già il 19 in fuso +2: «oggi» è il 19.
        var plus2 = TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");
        _days.Boundary = new DayBoundary(plus2, TimeOnly.MinValue);
        var chart = new Chart { ChartType = "line", ConfigJson = new ChartConfig(Range: "30d").ToJson() };
        var picture = await Composer(new FakeClock(new DateTimeOffset(2026, 8, 18, 22, 30, 0, TimeSpan.Zero), plus2)).ComposeAsync(chart, [Line(Measured("Acqua"))]);
        var axis = picture.Panels.Single().XAxis;
        axis.Should().Match<ChartAxisModel>(a => a.Scale == ChartScale.Time && a.From == new DateOnly(2026, 7, 21).DayNumber && a.To == new DateOnly(2026, 8, 19).DayNumber);
        _series.Asked.Single().Last.Should().Be(new DateOnly(2026, 8, 19));
    }

    [Theory]
    [InlineData("30d", "daily", "2026-11-23", "2026-12-22", 1)]
    [InlineData("90d", "weekly", "2026-09-21", "2026-12-27", 7)]
    [InlineData("1y", "monthly", "2025-12-01", "2026-12-31", 30)]
    [InlineData("all", "daily", "2026-01-01", "2026-12-22", 1)]
    [InlineData("boh", "boh", "2026-09-24", "2026-12-22", 1)]     // un periodo che questa versione non conosce: 90 giorni
    public async Task Weeks_and_months_are_whole(string range, string bucket, string first, string last, int step)
    {
        var picture = await ComposeAsync(ChartKind.Bar, new ChartConfig(range, Bucket: bucket), Line(Measured("Acqua")));
        static int Day(string iso) => DateOnly.Parse(iso, System.Globalization.CultureInfo.InvariantCulture).DayNumber;
        var axis = picture.Panels.Single().XAxis;
        (axis.From, axis.To, axis.Step).Should().Be((Day(first), Day(last), step));
        _series.Asked.Single().First.DayNumber.Should().Be(Day(first));
    }

    [Fact]
    public async Task Everything_starts_with_the_oldest_and_dates_written_backwards_still_work()
    {
        var (young, old) = (Measured("a"), Measured("b"));
        _starts.PerHabit[old.Id] = new DateOnly(2024, 5, 3);
        (await ComposeAsync(ChartKind.Line, new ChartConfig("all"), Line(young), Line(old))).Panels.Single().XAxis.From.Should().Be(new DateOnly(2024, 5, 3).DayNumber);
        (await ComposeAsync(ChartKind.Line, new ChartConfig("custom", "2026-08-31", "2026-06-01"), Line(young))).Panels.Single()
            .XAxis.Should().Match<ChartAxisModel>(a => a.From == new DateOnly(2026, 6, 1).DayNumber && a.To == new DateOnly(2026, 8, 31).DayNumber);
    }

    [Theory]
    [InlineData(ChartKind.Bar, "30d", "daily", "23 nov – 22 dic 2026, giorno per giorno")]
    [InlineData(ChartKind.Line, "90d", "weekly", "24 set – 22 dic 2026, settimana per settimana")]
    [InlineData(ChartKind.Area, "1y", "monthly", "23 dic 2025 – 22 dic 2026, mese per mese")]
    [InlineData(ChartKind.Pie, "90d", "weekly", "24 set – 22 dic 2026")]
    public async Task The_period_is_written_out(ChartKind kind, string range, string bucket, string caption)
        => (await ComposeAsync(kind, new ChartConfig(range, Bucket: bucket), Line(Measured("Acqua")))).Caption.Should().Be(caption);

    [Fact]
    public async Task A_picture_with_nothing_to_draw_says_why()
    {
        (await ComposeAsync(ChartKind.Bar, Weekly, Line(Measured("Acqua")))).Problem.Should().BeNull("un periodo vuoto è comunque un grafico");

        var mood = Habit("Umore", HabitType.State);
        var level = Field(mood, "Umore", scale: _mood);
        (await ComposeAsync(ChartKind.Pie, Weekly, Line(mood, level))).Problem.Should().Be("Quello che hai scelto non si somma: prova con linee, barre, area o punti.");

        _nodes.Store.Remove(mood.Id);
        (await ComposeAsync(ChartKind.Pie, Weekly, Line(mood, level))).Problem.Should().StartWith("Le abitudini di questo grafico non ci sono più.");
        (await ComposeAsync(ChartKind.Bar, Weekly)).Problem.Should().StartWith("Le abitudini di questo grafico non ci sono più.");
    }

    // ---- i riquadri ----

    [Fact]
    public async Task What_has_a_different_unit_has_its_own_panel_and_the_same_days()
    {
        var (run, sleep, bike) = (Measured("Corsa"), Habit("Umore", HabitType.State), Measured("Bici"));
        var (km, mood, km2) = (Field(run, "Distanza", "km"), Field(sleep, "Umore", scale: _mood), Field(bike, "Distanza", "km"));
        _series.Add(run.Id, SeriesWhat.Measure, km.Id, Today, 5m);
        _series.Add(sleep.Id, SeriesWhat.Measure, mood.Id, Today, 4m);
        _series.Add(bike.Id, SeriesWhat.Measure, km2.Id, Today, 20m);

        var picture = await ComposeAsync(ChartKind.Line, Weekly, Line(run, km), Line(sleep, mood), Line(bike, km2));

        picture.Panels.Select(p => p.YAxis.Label).Should().Equal("km a settimana", null);
        picture.Panels[0].Series.Select(s => s.Label).Should().Equal("Corsa · Distanza", "Bici · Distanza");
        picture.Panels[1].Series.Select(s => s.Label).Should().Equal("Umore");
        picture.Panels[1].XAxis.Should().Be(picture.Panels[0].XAxis);
        picture.Panels[0].AlignedWith.Single().YAxis.Should().Be(picture.Panels[1].YAxis, "gli stessi giorni stanno in colonna");
        picture.Panels[1].AlignedWith.Single().YAxis.Should().Be(picture.Panels[0].YAxis);
        picture.Panels.Should().OnlyContain(p => p.Kind == ChartKind.Line && !p.ShowLegend);
    }

    /// <summary>Di un'unità inventata si dava anche la media: un grafico salvato così si apre sulla somma.</summary>
    [Fact]
    public async Task A_saved_average_of_a_made_up_unit_opens_on_the_sum()
    {
        var euro = new UnitOfMeasure { Id = Guid.NewGuid(), Code = "euro", Name = "Euro", Symbol = "€" };
        _refData.Units.Add(euro);
        var shop = Measured("Spesa");
        var field = Field(shop, "Importo");
        field.UnitOfMeasureId = euro.Id;
        _series.Add(shop.Id, SeriesWhat.Measure, field.Id, Today, 10m, 20m);
        var picture = await ComposeAsync(ChartKind.Line, Weekly with { Measures = ["mean"] }, Line(shop, field));
        picture.Panels.Select(p => (p.YAxis.Label, p.Series.Single().Points.Single().Y)).Should().Equal(("€ a settimana", 30d));
        picture.Lines.Select(l => l.Name).Should().Equal("Spesa · Importo");
    }

    [Fact]
    public async Task Stacked_bars_are_as_tall_as_they_need()
    {
        var (a, b) = (Habit("a"), Habit("b"));
        foreach (var h in new[] { a, b }) for (var d = 0; d < 6; d++) _series.Add(h.Id, SeriesWhat.Days, new DateOnly(2026, 12, 14).AddDays(d), 1);
        var week = (await ComposeAsync(ChartKind.StackedBar, Weekly, Line(a), Line(b))).Panels.Single();
        week.YAxis.Should().Match<ChartAxisModel>(y => y.To == null && y.Ticks == null && y.Label == "giorni a settimana" && y.WholeNumbers);
        (await ComposeAsync(ChartKind.Bar, Weekly, Line(a), Line(b))).Panels.Single().YAxis.To.Should().Be(7);
    }

    [Fact]
    public async Task Done_or_not_done_day_by_day_is_said_with_a_word()
    {
        var habit = Habit("Meditazione");
        _series.Add(habit.Id, SeriesWhat.Days, Today, 1);
        var panel = (await ComposeAsync(ChartKind.Bar, new ChartConfig("30d"), Line(habit))).Panels.Single();
        panel.YAxis.Label.Should().BeNull();
        panel.YAxis.Ticks!.Select(t => t.Text).Should().Equal("", "fatto");
        panel.Series.Single().Points.Single().Reading.Should().Be("fatto");
    }

    // ---- la torta ----

    [Fact]
    public async Task A_pie_compares_the_totals_and_leaves_out_what_does_not_add_up()
    {
        var (a, b, mood) = (Measured("Lettura"), Measured("Corsa"), Habit("Umore", HabitType.State));
        var level = Field(mood, "Umore", scale: _mood);
        _series.Add(a.Id, SeriesWhat.Times, Today, 1, 1);
        _series.Add(a.Id, SeriesWhat.Times, Today.AddDays(-40), 1);
        _series.Add(b.Id, SeriesWhat.Times, Today, 1);
        _series.Add(mood.Id, SeriesWhat.Measure, level.Id, Today, 4m);

        var picture = await ComposeAsync(ChartKind.Pie, new ChartConfig("90d"), Line(a), Line(b), Line(mood, level));

        var pie = picture.Panels.Should().ContainSingle().Subject;
        pie.Series.Select(s => (s.Label, s.Points.Single().Y, s.Points.Single().Reading)).Should().Equal(("Lettura", 3d, "3 volte"), ("Corsa", 1d, "1 volta"));
        picture.Lines.Take(2).Select(l => l.Text).Should().Equal("75% · in tutto 3 volte", "25% · in tutto 1 volta");
        picture.Lines[2].Should().Match<ChartLine>(l => l.Name == "Umore" && !l.IsDrawn && l.Text == "non si somma: in questo tipo di grafico non c'è");
    }

    // ---- le righe sotto il grafico ----

    [Fact]
    public async Task Under_the_chart_each_line_has_its_numbers()
    {
        var run = Measured("Corsa");
        var (km, weight) = (Field(run, "Distanza", "km"), Field(run, "Peso", "kg"));
        _series.Add(run.Id, SeriesWhat.Measure, km.Id, Today, 30m);
        _series.Add(run.Id, SeriesWhat.Measure, km.Id, Today.AddDays(-9), 60m);
        _series.Add(run.Id, SeriesWhat.Measure, weight.Id, Today, 72m);
        _series.Add(run.Id, SeriesWhat.Measure, weight.Id, Today.AddDays(-9), 74m);
        var lines = (await ComposeAsync(ChartKind.Line, new ChartConfig("90d"), Line(run, km), Line(run, weight))).Lines;
        lines[0].Text.Should().Be("in media 1 km al giorno · in tutto 90 km");
        lines[1].Text.Should().Be("in media 73 kg · da 72 kg a 74 kg");
        lines.Should().OnlyContain(l => l.IsDrawn);
    }

    [Fact]
    public async Task Of_a_habit_born_yesterday_there_is_the_total_and_no_made_up_average()
    {
        _starts.Start = Today.AddDays(-1);
        var habit = Measured("Acqua");
        _series.Add(habit.Id, SeriesWhat.Times, Today, 1, 1, 1);
        (await ComposeAsync(ChartKind.Bar, Weekly, Line(habit))).Lines.Single().Text.Should().Be("in tutto 3 volte");
    }

    [Fact]
    public async Task What_has_nothing_in_the_period_says_it_and_takes_no_room()
    {
        var (a, b) = (Measured("a"), Habit("b"));
        _series.Add(a.Id, SeriesWhat.Times, Today, 1);
        _series.Add(b.Id, SeriesWhat.Days, Today.AddDays(-200), 1);
        var picture = await ComposeAsync(ChartKind.Line, Weekly, Line(a), Line(b));
        picture.Panels.Should().ContainSingle("il riquadro vuoto di b non serve a niente");
        picture.Lines[1].Should().Match<ChartLine>(l => l.Text == "niente in questo periodo" && !l.IsDrawn);
    }

    /// <summary>La prima settimana si legge intera, quindi può portare giorni di prima del periodo: da soli non sono una linea.</summary>
    [Fact]
    public async Task What_was_recorded_just_before_the_period_is_not_drawn_as_if_it_were_in_it()
    {
        var habit = Measured("Corsa");
        _series.Add(habit.Id, SeriesWhat.Times, Today.AddDays(-91), 1);   // il periodo comincia due giorni dopo, nella stessa settimana
        var picture = await ComposeAsync(ChartKind.Bar, Weekly, Line(habit));
        picture.Lines.Single().Should().Match<ChartLine>(l => l.Text == "niente in questo periodo" && !l.IsDrawn);
        picture.Panels.Should().ContainSingle().Which.Series.Should().BeEmpty();
    }

    [Fact]
    public async Task With_nothing_at_all_one_panel_says_it()
    {
        var picture = await ComposeAsync(ChartKind.Line, Weekly, Line(Measured("a")), Line(Habit("b")));
        picture.Panels.Should().ContainSingle().Which.EmptyText.Should().Be("Niente registrato in questo periodo.");
        picture.Lines.Should().HaveCount(2);
        (await ComposeAsync(ChartKind.Line, Weekly)).Panels.Should().BeEmpty("senza niente da mostrare non c'è un grafico");
    }

    [Fact]
    public async Task A_habit_in_the_trash_is_named_and_not_drawn()
    {
        var habit = Measured("Corsa");
        var line = Line(habit, label: "La mia corsa");
        _nodes.Store.Remove(habit.Id);
        var picture = await ComposeAsync(ChartKind.Line, Weekly, line, new ChartSeries { HabitNodeId = Guid.NewGuid() });
        picture.Panels.Should().BeEmpty();
        picture.Lines.Select(l => (l.Name, l.Text)).Should().Equal(("La mia corsa", "la sua abitudine è nel cestino"), ("—", "la sua abitudine è nel cestino"));
    }

    /// <summary>I giri di un blocco e «in tutte le abitudini» arrivano con le schermate nuove: qui non si disegna un'altra cosa al loro posto.</summary>
    [Fact]
    public async Task A_line_that_these_screens_cannot_write_is_not_drawn_as_something_else()
    {
        var habit = Measured("Corsa");
        _series.Add(habit.Id, SeriesWhat.Times, Today, 1m);

        var picture = await ComposeAsync(ChartKind.Line, Weekly, new ChartSeries { HabitNodeId = habit.Id, BlockId = Guid.NewGuid() }, new ChartSeries { ElementId = Guid.NewGuid() }, Line(habit));

        picture.Lines.Select(l => l.IsDrawn).Should().Equal(false, false, true);
    }

    // ---- nomi e colori ----

    [Fact]
    public async Task The_name_and_the_color_are_those_of_the_habit_until_the_user_picks_others()
    {
        var habit = Habit("Corsa", HabitType.Counter, "#DC2626");
        var km = Field(habit, "Distanza", "km");
        _series.Add(habit.Id, SeriesWhat.Measure, km.Id, Today, 5m);
        var picture = await ComposeAsync(ChartKind.Line, Weekly, Line(habit, km));
        picture.Lines.Single().Should().Match<ChartLine>(l => l.Name == "Corsa · Distanza" && l.ColorHex == "#DC2626");
        picture = await ComposeAsync(ChartKind.Line, Weekly, Line(habit, km, "I miei km", "#0F766E"));
        picture.Lines.Single().Should().Match<ChartLine>(l => l.Name == "I miei km" && l.ColorHex == "#0F766E");
        picture.Panels.Single().Series.Single().Should().Match<ChartSeriesModel>(s => s.Label == "I miei km" && s.ColorHex == "#0F766E");
    }

    [Fact]
    public async Task Two_lines_of_the_same_color_are_told_apart_and_the_legend_agrees()
    {
        var lines = Enumerable.Range(0, 4).Select(i => Habit($"h{i}", HabitType.Counter)).ToList();
        foreach (var h in lines) _series.Add(h.Id, SeriesWhat.Times, Today, 1);
        var picture = await ComposeAsync(ChartKind.Line, Weekly, [.. lines.Select(h => Line(h))]);
        var colors = picture.Panels.Single().Series.Select(s => s.ColorHex).ToList();
        colors[0].Should().Be("#3B82F6");
        colors.Should().OnlyHaveUniqueItems().And.OnlyContain(c => c!.Length == 7);
        picture.Lines.Select(l => l.ColorHex).Should().Equal(colors);
    }

    // ---- che cosa ----

    [Fact]
    public async Task Without_a_choice_it_is_the_first_thing_worth_showing()
    {
        var session = Measured("Studio");
        _configs.Store[session.Id] = new HabitConfig { HabitNodeId = session.Id, HasIntegratedTimer = true, TimerMode = TimerMode.Stopwatch };
        await ComposeAsync(ChartKind.Bar, Weekly, Line(session));
        await ComposeAsync(ChartKind.Bar, Weekly with { Measures = ["times"] }, Line(session));
        await ComposeAsync(ChartKind.Bar, Weekly with { Measures = ["una cosa di domani"] }, Line(session));
        _series.Asked.Select(a => a.What).Should().Equal(SeriesWhat.Duration, SeriesWhat.Times, SeriesWhat.Duration);
    }

    /// <summary>Eliminata per sempre un'abitudine, la sua riga sparisce dai grafici: le altre mostrano ancora ciò che mostravano.</summary>
    [Fact]
    public async Task When_a_line_is_gone_for_good_the_others_keep_what_they_showed()
    {
        var study = Measured("Studio");
        _configs.Store[study.Id] = new HabitConfig { HabitNodeId = study.Id, HasIntegratedTimer = true, TimerMode = TimerMode.Stopwatch };
        var second = Line(study);
        second.SortOrder = 1;
        await Composer().ComposeAsync(new Chart { Name = "g", ChartType = "bar", ConfigJson = (Weekly with { Measures = ["days", "times"] }).ToJson() }, [second]);
        _series.Asked.Single().What.Should().Be(SeriesWhat.Times);
    }

    [Fact]
    public async Task An_abstinence_is_told_in_free_days()
    {
        var smoke = Habit("Fumo", HabitType.Resistance);
        _series.Add(smoke.Id, SeriesWhat.Days, Today, 1);
        var picture = await ComposeAsync(ChartKind.Bar, Weekly, Line(smoke));
        picture.Panels.Single().YAxis.Label.Should().Be("giorni liberi a settimana");
        picture.Lines.Single().Text.Should().Be("in media 0,1 giorni liberi a settimana · in tutto 1 giorno libero");
    }

    [Fact]
    public async Task A_line_on_a_field_taken_away_still_shows_it()
    {
        var run = Measured("Corsa");
        Field(run, "Battiti");
        var km = Field(run, "Distanza", "km");
        _metrics.Store.Remove(km.Id);
        _metrics.Removed.Add(km);
        _series.Add(run.Id, SeriesWhat.Measure, km.Id, Today, 5m);

        var picture = await ComposeAsync(ChartKind.Bar, Weekly, Line(run, km));

        picture.Lines.Single().Should().Match<ChartLine>(l => l.IsDrawn && l.Name == "Corsa · Distanza");
        (await Composer().MeasuresAsync(run.Id, km.Id)).Select(m => m.Name).Should().Equal("Battiti", "Volte", "Distanza");
        (await Composer().MeasuresAsync(run.Id)).Select(m => m.Name).Should().Equal(["Battiti", "Volte"], "per una linea nuova non si offre");
    }

    [Fact]
    public async Task What_a_habit_can_show()
    {
        var run = Measured("Corsa");
        Field(run, "Distanza", "km");
        (await Composer().MeasuresAsync(run.Id)).Select(m => m.Name).Should().Equal("Distanza", "Volte");
        (await Composer().MeasuresAsync(Guid.NewGuid())).Should().BeEmpty("l'abitudine non c'è più");
    }

    [Fact]
    public async Task Someone_who_does_not_see_it_hears_the_numbers()
    {
        var habit = Measured("Acqua");
        _series.Add(habit.Id, SeriesWhat.Times, Today, [.. Enumerable.Repeat(1m, 90)]);
        (await ComposeAsync(ChartKind.Bar, new ChartConfig("90d"), Line(habit))).Panels.Single().Summary.Should().Be("Acqua: in media 1 volta al giorno · in tutto 90 volte.");
    }
}
