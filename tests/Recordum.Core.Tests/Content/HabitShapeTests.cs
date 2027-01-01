using FluentAssertions;
using Recordum.Core.Content;
using Recordum.Core.HomeRow;
using Recordum.Core.Services;
using Xunit;

namespace Recordum.Core.Tests.Content;

/// <summary>Le cinque domande che prima rispondeva il tipo (spec «Abitudini a elementi» §4.3), sui sei esempi di <c>modi.html</c> e sugli otto modelli
/// di <c>prova.html</c>.</summary>
public sealed class HabitShapeTests
{
    private static ElementSpec Time(string name, int order = 0) => new(Guid.NewGuid(), ElementKind.Time, order) { Name = name };
    private static ElementSpec Quantity(string name, int order = 0, MeasureNature? nature = null) =>
        new(Guid.NewGuid(), ElementKind.Quantity, order) { Name = name, UnitId = nature is null ? null : Guid.NewGuid(), UnitNature = nature };
    private static ElementSpec Counted(string name, int order = 0) => Quantity(name, order, MeasureNature.Adds) with { IsCounted = true, Step = 1 };
    private static ElementSpec Rating(string name, int order = 0) => new(Guid.NewGuid(), ElementKind.Rating, order) { Name = name, ScaleId = Guid.NewGuid() };
    private static ElementSpec Text(string name, int order = 0) => new(Guid.NewGuid(), ElementKind.Text, order) { Name = name };
    private static ElementSpec Elapsed() => new(Guid.NewGuid(), ElementKind.Elapsed, 0);
    private static BlockSpec Block(string name, int order, params ElementSpec[] elements) => new(Guid.NewGuid(), name, BlockRepeat.Free, null, order, elements);
    private static HabitContent Loose(params ElementSpec[] elements) => new(elements, []);

    /// <summary>nome, contenuto, come si segna, misura principale, striscia, è un diario.</summary>
    public static TheoryData<string, HabitContent, RecordingWay, string?, StripStyle, bool> Examples => new()
    {
        // modi.html, «Messi insieme»
        { "Corsa", Loose(Quantity("Distanza", 0, MeasureNature.Adds), Time("Tempo", 1), Rating("Fatica", 2)), RecordingWay.Form, "Distanza", StripStyle.Bars, false },
        { "Panca", new HabitContent([], [Block("Serie", 0, Quantity("Peso", 0, MeasureNature.Reads), Quantity("Ripetizioni", 1, MeasureNature.Adds))]), RecordingWay.Form, "Peso", StripStyle.Ramp, false },
        { "Studio", new HabitContent([], [Block("Giro", 0, Time("Lavoro"), Time("Riposo", 1))]), RecordingWay.Form, "Lavoro", StripStyle.Bars, false },
        { "Caffè", Loose(Counted("Oggi"), Text("Nota", 1)), RecordingWay.CountUp, "Oggi", StripStyle.Bars, false },
        { "Umore e testo", Loose(Rating("Umore"), Text("Oggi", 1)), RecordingWay.Form, "Umore", StripStyle.Ramp, false },
        { "Pressione", Loose(Quantity("Massima", 0, MeasureNature.Reads), Quantity("Minima", 1, MeasureNature.Reads)), RecordingWay.Form, "Massima", StripStyle.Ramp, false },
        // prova.html, gli otto modelli ufficiali
        { "Routine del mattino", HabitContent.Empty, RecordingWay.Done, null, StripStyle.Squares, false },
        { "Diario quotidiano", Loose(Text("Voce di oggi")), RecordingWay.Form, null, StripStyle.Dots, true },
        { "Registro allenamento", new HabitContent([], [Block("Serie", 1, Quantity("Ripetizioni", 0), Quantity("Peso", 1, MeasureNature.Reads)), Block("Giro", 0, Time("Lavoro"), Time("Riposo", 1))]), RecordingWay.Form, "Lavoro", StripStyle.Bars, false },
        { "Acqua bevuta", Loose(Counted("Acqua")), RecordingWay.CountUp, "Acqua", StripStyle.Bars, false },
        { "Monitor del sonno", Loose(Quantity("Ore dormite", 0, MeasureNature.Adds), Rating("Qualità", 1)), RecordingWay.Form, "Ore dormite", StripStyle.Bars, false },
        { "Smettere di fumare", Loose(Elapsed()), RecordingWay.Clock, null, StripStyle.Band, false },
        { "Diario del cibo", Loose(Text("Pasto")), RecordingWay.Form, null, StripStyle.Dots, true },
        { "Monitor dell'umore", Loose(Rating("Umore")), RecordingWay.Form, "Umore", StripStyle.Ramp, false },
    };

    [Theory]
    [MemberData(nameof(Examples))]
    public void The_content_says_everything_the_type_used_to_say(string what, HabitContent content, RecordingWay way, string? main, StripStyle strip, bool diary)
    {
        var shape = HabitShape.Of(content, repeatable: false);

        shape.Way.Should().Be(way, what);
        shape.MainMeasure?.Name.Should().Be(main, what);
        (shape.MainMeasure is null).Should().Be(main is null, what);
        shape.Strip.Should().Be(strip, what);
        shape.IsDiary.Should().Be(diary, what);
    }

    [Fact]
    public void Counting_is_always_many_times_a_day_and_the_rest_is_up_to_the_habit()
    {
        HabitShape.Of(Loose(Counted("Acqua")), repeatable: false).ManyTimesADay.Should().BeTrue();
        HabitShape.Of(Loose(Text("Pasto")), repeatable: false).ManyTimesADay.Should().BeFalse();
        HabitShape.Of(Loose(Text("Pasto")), repeatable: true).ManyTimesADay.Should().BeTrue();
    }

    /// <summary>La misura scelta non è la prima, e cambia anche la striscia: un parametro ignorato qui si vede.</summary>
    [Fact]
    public void The_measure_chosen_for_home_wins_over_the_first()
    {
        var (distance, effort) = (Quantity("Distanza", 0, MeasureNature.Adds), Rating("Fatica", 1));

        var shape = HabitShape.Of(Loose(distance, effort), repeatable: false, chosenMeasure: effort.Id);

        (shape.MainMeasure!.Name, shape.Strip).Should().Be(("Fatica", StripStyle.Ramp));
    }

    [Fact]
    public void A_choice_that_is_gone_or_cannot_be_measured_falls_back_to_the_first()
    {
        var (note, distance) = (Text("Nota"), Quantity("Distanza", 1));
        HabitShape.Of(Loose(note, distance), false, chosenMeasure: Guid.NewGuid()).MainMeasure!.Name.Should().Be("Distanza");
        HabitShape.Of(Loose(note, distance), false, chosenMeasure: note.Id).MainMeasure!.Name.Should().Be("Distanza");
    }

    [Fact]
    public void Elements_and_blocks_share_one_order()
    {
        var content = new HabitContent([Rating("Fatica", 2), Text("Nota", 0)], [Block("Serie", 1, Quantity("Peso", 1, MeasureNature.Reads), Quantity("Ripetizioni", 0))]);

        content.InOrder().Select(e => e.Name).Should().Equal("Nota", "Ripetizioni", "Peso", "Fatica");
        HabitShape.Of(content, false).MainMeasure!.Name.Should().Be("Ripetizioni");
    }

    /// <summary>Una quantità contata dentro un blocco è − numero +, e a salvare resta «Registra» (spec §5.2).</summary>
    [Fact]
    public void Counting_inside_a_block_does_not_make_the_habit_a_counter()
    {
        var content = new HabitContent([], [Block("Serie", 0, Counted("Ripetizioni"))]);
        HabitShape.Of(content, repeatable: false).Should().Match<HabitShape>(s => s.Way == RecordingWay.Form && !s.ManyTimesADay);
    }

    [Fact]
    public void A_block_left_without_elements_is_still_something_to_record()
    {
        var shape = HabitShape.Of(new HabitContent([], [Block("Serie", 0)]), repeatable: false);
        (shape.Way, shape.MainMeasure, shape.Strip, shape.IsDiary).Should().Be((RecordingWay.Form, null, StripStyle.Squares, false));
    }

    [Fact]
    public void A_quantity_without_a_unit_adds_up() =>
        HabitShape.Of(Loose(Quantity("Flessioni")), false).Strip.Should().Be(StripStyle.Bars);

    /// <summary>Un testo dentro un blocco non fa un diario: lì si scrive insieme ad altro, giro per giro.</summary>
    [Fact]
    public void Only_loose_texts_make_a_diary()
    {
        HabitShape.Of(Loose(Text("Mattina"), Text("Sera", 1)), false).IsDiary.Should().BeTrue();
        HabitShape.Of(new HabitContent([], [Block("Pasto", 0, Text("Che cosa"))]), false).IsDiary.Should().BeFalse();
    }
}
