using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Data.SeedData;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Tests.Fixtures;
using Xunit;

namespace Recordum.Presentation.Tests.Charts;

/// <summary>Che cosa di un'abitudine si può mettere in un grafico, e come si scrivono i suoi valori.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class ChartMeasuresTests : IDisposable
{
    private readonly CultureScope _italian = new("it-IT");
    public void Dispose() => _italian.Dispose();

    private static readonly DateOnly Today = new(2026, 12, 22);
    private static readonly UnitOfMeasure Euro = new() { Id = Guid.NewGuid(), Code = "euro", Name = "Euro", Symbol = "€" };
    private static readonly IReadOnlyList<UnitOfMeasure> Units = [.. UnitOfMeasureSeed.All, Euro];

    private static readonly ScaleTemplate Mood = new()
    {
        Id = Guid.NewGuid(), Name = "Umore", MinValue = 1, MaxValue = 5,
        Anchors = [new ScaleAnchor { Value = 1, Label = "Pessimo" }, new ScaleAnchor { Value = 3, Label = "Così così" }, new ScaleAnchor { Value = 4, Label = "Buono" }, new ScaleAnchor { Value = 5, Label = "Ottimo" }],
    };

    private static MetricDefinition Field(string name, MetricType type, string? unit = null, ScaleTemplate? scale = null, int order = 0) => new()
    {
        Id = Guid.NewGuid(), Name = name, Type = type, SortOrder = order, ScaleTemplateId = scale?.Id,
        UnitOfMeasureId = unit is null ? null : Units.First(u => u.Code == unit).Id,
    };

    private static IReadOnlyList<ChartMeasure> Of(HabitType type, HabitConfig? config, params MetricDefinition[] fields)
        => ChartMeasures.Of(type, config, fields, Units, [Mood]);

    private static readonly HabitConfig Timed = new() { HasIntegratedTimer = true, TimerMode = TimerMode.Stopwatch };
    private static readonly HabitConfig Sets = new() { Repeatable = true };

    private static string[] Names(IReadOnlyList<ChartMeasure> measures) => [.. measures.Select(m => m.Name)];

    // ---- che cosa ----

    [Fact]
    public void What_is_done_or_not_done_counts_its_days()
    {
        Of(HabitType.Action, null).Should().ContainSingle().Which.Should().Match<ChartMeasure>(m => m.Name == "Giorni" && m.What == SeriesWhat.Days);
        Of(HabitType.Journal, null).Should().ContainSingle().Which.What.Should().Be(SeriesWhat.Days);
        Names(Of(HabitType.Resistance, null)).Should().Equal("Giorni liberi");
    }

    [Fact]
    public void A_tap_counter_counts_its_taps() => Of(HabitType.Counter, null).Should().ContainSingle().Which.Should().Match<ChartMeasure>(m => m.Name == "Volte" && m.What == SeriesWhat.Times);

    [Fact]
    public void Steps_add_up_and_weight_is_read()
    {
        Of(HabitType.Counter, null, Field("Passi", MetricType.Integer, "steps"))[0].Rule.Should().Be(SeriesRule.Sum);
        Of(HabitType.Counter, null, Field("Peso", MetricType.Decimal, "kg"))[0].Rule.Should().Be(SeriesRule.Mean);
    }

    [Fact]
    public void Of_an_activity_also_how_many_times_of_a_reading_no()
    {
        Names(Of(HabitType.Counter, null, Field("Distanza", MetricType.Decimal, "km"), Field("Durata", MetricType.Seconds, "minutes", order: 1))).Should().Equal("Distanza", "Durata", "Volte");
        Names(Of(HabitType.Counter, null, Field("Peso", MetricType.Decimal, "kg"))).Should().Equal(["Peso"], "quante volte ci si pesa non interessa a nessuno");
        // Due campi letti insieme non sono un allenamento: di una pressione si guarda la media, non la più alta.
        Of(HabitType.Counter, null, Field("Peso", MetricType.Decimal, "kg"), Field("Grasso", MetricType.Decimal, "kg", order: 1)).Select(m => m.Rule).Should().Equal(SeriesRule.Mean, SeriesRule.Mean);
    }

    [Fact]
    public void Each_one_has_a_key_that_survives_a_rename()
    {
        Of(HabitType.Counter, null, Field("Spesa", MetricType.Decimal, "euro")).Select(m => m.Key).Should().Equal("sum", "mean", "times");
        Of(HabitType.Counter, Timed).Select(m => m.Key).Should().Equal("duration", "times");
        Of(HabitType.Action, null).Select(m => m.Key).Should().Equal("days");
    }

    [Fact]
    public void Two_things_with_the_same_yardstick_share_an_axis()
    {
        ChartMeasure One(string name, string unit) => Of(HabitType.Counter, null, Field(name, unit == "minutes" ? MetricType.Seconds : MetricType.Decimal, unit))[0];
        One("Corsa", "km").Yardstick.Should().Be(One("Bici", "km").Yardstick);
        One("Corsa", "km").Yardstick.Should().NotBe(One("Peso", "kg").Yardstick);
        One("Sonno", "minutes").Yardstick.Should().Be(Of(HabitType.Counter, Timed)[0].Yardstick, "un tempo è un tempo");
        One("Sonno", "minutes").Axis(SeriesSpan.Day).Label.Should().Be("tempo al giorno");
        var spend = Of(HabitType.Counter, null, Field("Spesa", MetricType.Decimal, "euro"));
        spend[0].Yardstick.Should().NotBe(spend[1].Yardstick, "quanto in un giorno e quanto per volta non si confrontano");
    }

    [Fact]
    public void Of_a_workout_the_best_load_the_repetitions_and_the_sets()
    {
        var measures = Of(HabitType.Counter, Sets, Field("Carico", MetricType.Decimal, "kg"), Field("Ripetizioni", MetricType.Integer, "reps", order: 1));
        Names(measures).Should().Equal("Carico, il più alto", "Ripetizioni", "Serie");
        measures.Select(m => m.Rule).Should().Equal(SeriesRule.Highest, SeriesRule.Sum, SeriesRule.Sum);
        // Notte e riposino, ognuno con la sua qualità: di un livello il più alto non è un primato.
        Of(HabitType.Counter, Sets, Field("Ore", MetricType.Decimal, "hours"), Field("Qualità", MetricType.Integer, scale: Mood, order: 1))
            .Select(m => (m.Name, m.Rule)).Should().Equal(("Ore", SeriesRule.Sum), ("Qualità", SeriesRule.Mean), ("Serie", SeriesRule.Sum));
    }

    [Fact]
    public void Of_sessions_the_time_first_and_then_how_many()
    {
        var measures = Of(HabitType.Counter, Timed);
        Names(measures).Should().Equal("Tempo", "Sessioni");
        measures[0].What.Should().Be(SeriesWhat.Duration);
        Names(Of(HabitType.Counter, Timed, Field("Pagine", MetricType.Integer, "pages"))).Should().Equal("Tempo", "Pagine", "Sessioni");
        // Il tempo scritto in un campo suo è lo stesso tempo: una volta sola nell'elenco. Un secondo tempo (la pausa) no.
        Names(Of(HabitType.Counter, Timed, Field("Durata", MetricType.Seconds), Field("Pausa", MetricType.Seconds, order: 1))).Should().Equal("Tempo", "Pausa", "Sessioni");
    }

    [Fact]
    public void Of_a_state_its_level_and_never_its_text()
    {
        var measures = Of(HabitType.State, null, Field("Perché", MetricType.Text), Field("Umore", MetricType.Integer, scale: Mood, order: 1));
        measures.Should().ContainSingle().Which.Should().Match<ChartMeasure>(m => m.Name == "Umore" && m.Rule == SeriesRule.Last);
    }

    [Fact]
    public void With_only_text_there_is_still_when()
    {
        Of(HabitType.State, null, Field("Perché", MetricType.Text)).Should().ContainSingle().Which.What.Should().Be(SeriesWhat.Days);
        Of(HabitType.Counter, null, Field("Cosa", MetricType.Text)).Should().ContainSingle().Which.What.Should().Be(SeriesWhat.Times);
    }

    // ---- come si scrive ----

    [Fact]
    public void Values_are_written_as_everywhere_else()
    {
        Of(HabitType.Action, null)[0].Write(1).Should().Be("1 giorno");
        Of(HabitType.Action, null)[0].Write(3.2m).Should().Be("3,2 giorni");
        Of(HabitType.Resistance, null)[0].Write(1).Should().Be("1 giorno libero");
        Of(HabitType.Resistance, null)[0].Write(5).Should().Be("5 giorni liberi");
        Of(HabitType.Counter, null)[0].Write(1).Should().Be("1 volta");
        Of(HabitType.Counter, null)[0].Write(8).Should().Be("8 volte");
        Of(HabitType.Counter, Timed)[0].Write(5400).Should().Be("1 h 30 min");
        Of(HabitType.Counter, Timed)[1].Write(2).Should().Be("2 sessioni");
        Of(HabitType.Counter, null, Field("Passi", MetricType.Integer, "steps"))[0].Write(12500).Should().Be("12.500 passi");
        Of(HabitType.Counter, null, Field("Peso", MetricType.Decimal, "kg"))[0].Write(72.455m).Should().Be("72,46 kg");
        Of(HabitType.Counter, null, Field("Spesa", MetricType.Decimal, "euro"))[0].Write(12).Should().Be("12 €");
        Of(HabitType.Counter, null, Field("Tempo", MetricType.Seconds, "minutes"))[0].Write(100 * 3600).Should().Be("100 h");
    }

    [Fact]
    public void A_level_is_read_with_its_name_and_an_average_keeps_its_decimals()
    {
        var mood = Of(HabitType.State, null, Field("Umore", MetricType.Integer, scale: Mood))[0];
        mood.Write(4).Should().Be("Buono");
        mood.Write(3.6m).Should().Be("Buono · 3,6");
    }

    // ---- l'asse ----

    [Fact]
    public void The_axis_says_once_what_the_numbers_are()
    {
        var steps = Of(HabitType.Counter, null, Field("Passi", MetricType.Integer, "steps"))[0];
        steps.Axis(SeriesSpan.Day).Label.Should().Be("passi al giorno");
        steps.Axis(SeriesSpan.Week).Label.Should().Be("passi a settimana");
        steps.Axis(SeriesSpan.Month).Label.Should().Be("passi al mese");
        Of(HabitType.Counter, null)[0].Axis(SeriesSpan.Day).Label.Should().Be("volte al giorno");
        Of(HabitType.Counter, Timed)[0].Axis(SeriesSpan.Day).Should().Match<ChartAxisModel>(a => a.Label == "tempo al giorno" && a.Scale == ChartScale.Duration);
        Of(HabitType.Counter, null, Field("Peso", MetricType.Decimal, "kg"))[0].Axis(SeriesSpan.Week).Label.Should().Be("kg");
        Of(HabitType.Counter, null, Field("Punti", MetricType.Integer))[0].Axis(SeriesSpan.Day).Label.Should().Be("punti al giorno");
    }

    [Fact]
    public void Days_a_week_go_from_none_to_seven()
    {
        var axis = Of(HabitType.Action, null)[0].Axis(SeriesSpan.Week);
        axis.Should().Match<ChartAxisModel>(a => a.Label == "giorni a settimana" && a.WholeNumbers && a.From == 0 && a.To == 7);
        axis.Ticks!.Select(t => t.Text).Should().Equal("0", "1", "2", "3", "4", "5", "6", "7");
    }

    [Fact]
    public void A_level_has_its_marks_on_the_axis_and_both_ends()
    {
        var axis = Of(HabitType.State, null, Field("Umore", MetricType.Integer, scale: Mood))[0].Axis(SeriesSpan.Day);
        axis.Label.Should().BeNull("i nomi si spiegano da soli");
        axis.Should().Match<ChartAxisModel>(a => a.From == 1 && a.To == 5);
        axis.Ticks!.Select(t => t.Text).Should().Equal("Pessimo", "Così così", "Buono", "Ottimo");

        var bare = new ScaleTemplate { Id = Guid.NewGuid(), Name = "Dolore", MinValue = 0, MaxValue = 10 };
        ChartMeasures.Of(HabitType.State, null, [new MetricDefinition { Id = Guid.NewGuid(), Name = "Dolore", ScaleTemplateId = bare.Id }], Units, [bare])[0]
            .Axis(SeriesSpan.Day).Should().Match<ChartAxisModel>(a => a.Ticks == null && a.From == 0 && a.To == 10 && a.WholeNumbers);
    }

    // ---- i punti ----

    private static SeriesDay Day(int month, int day, decimal value) => new(new DateOnly(2026, month, day), 1, value, value, value);

    [Fact]
    public void Each_point_says_its_day_and_its_value()
    {
        var steps = Of(HabitType.Counter, null, Field("Passi", MetricType.Integer, "steps"))[0];
        steps.Points([Day(12, 3, 9000)], SeriesSpan.Day, Today).Should().Equal(
            new ChartPoint(new DateOnly(2026, 12, 3).DayNumber, 9000, "giovedì 3 dicembre", "9.000 passi"));
        steps.Points([Day(12, 7, 9000), Day(12, 9, 1000)], SeriesSpan.Week, Today).Should().Equal(
            new ChartPoint(new DateOnly(2026, 12, 7).DayNumber, 10000, "7–13 dic 2026", "10.000 passi"));
    }

    [Fact]
    public void The_week_that_is_not_over_says_so()
        => Of(HabitType.Action, null)[0].Points([Day(12, 14, 1), Day(12, 21, 1), Day(12, 22, 1)], SeriesSpan.Week, Today)
            .Select(p => $"{p.Where}: {p.Reading}").Should().Equal("14–20 dic 2026: 1 giorno", "21–27 dic 2026 (in corso): 2 giorni");

    [Fact]
    public void The_month_that_is_not_over_says_so_too()
        => Of(HabitType.Action, null)[0].Points([Day(11, 14, 1), Day(12, 21, 1)], SeriesSpan.Month, Today)
            .Select(p => p.Where).Should().Equal("novembre 2026", "dicembre 2026 (in corso)");

    // ---- in media ----

    [Fact]
    public void The_average_is_told_in_the_measure_one_thinks_in()
    {
        var from = new DateOnly(2026, 12, 9);   // quattordici giorni
        SeriesDay[] four = [Day(12, 9, 1), Day(12, 12, 1), Day(12, 16, 1), Day(12, 20, 1)];
        Of(HabitType.Action, null)[0].Average(four, from, Today).Should().Be("2 giorni a settimana");
        Of(HabitType.Counter, null)[0].Average([Day(12, 10, 20), Day(12, 11, 22)], from, Today).Should().Be("3 volte al giorno");
        // Meno di una al giorno si dice a settimana: «0,3 volte al giorno» non lo pensa nessuno.
        Of(HabitType.Counter, null)[0].Average([Day(12, 10, 4)], from, Today).Should().Be("2 volte a settimana");
        Of(HabitType.Counter, Timed)[0].Average([Day(12, 10, 7 * 3600)], from, Today).Should().Be("30 min al giorno");
        // Le letture fanno la media dei giorni in cui ci sono: un giorno senza peso non pesa zero.
        Of(HabitType.Counter, null, Field("Peso", MetricType.Decimal, "kg"))[0].Average([Day(12, 10, 72), Day(12, 20, 73)], from, Today).Should().Be("72,5 kg");
        Of(HabitType.Action, null)[0].Average([], from, Today).Should().BeNull();
    }
}
