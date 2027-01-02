using FluentAssertions;
using Recordum.Core.Bridge;
using Recordum.Core.Composition;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Xunit;

namespace Recordum.Core.Tests.Bridge;

/// <summary>Le due traduzioni del ponte: la tabella D1 del piano, nei due versi, e il giro completo per tutto ciò che il creatore di oggi sa comporre.</summary>
public sealed class OldCompositionTests
{
    private static readonly Guid Habit = Guid.NewGuid();
    private static readonly Guid Scale = Guid.NewGuid();
    private static readonly UnitOfMeasure Kg = new() { Id = Guid.NewGuid(), Code = "kg", IsOfficial = true, Nature = MeasureNature.Reads };
    private static readonly UnitOfMeasure Km = new() { Id = Guid.NewGuid(), Code = "km", IsOfficial = true };

    private static HabitConfig Timer(TimerMode mode) => new() { HasIntegratedTimer = true, TimerMode = mode };
    private static SegmentDefinition Segment(string name, int order) => new() { Id = Guid.NewGuid(), HabitNodeId = Habit, Name = name, SortOrder = order };
    private static MetricDefinition Field(string name, MetricType type, int order = 0, UnitOfMeasure? unit = null, Guid? scale = null) => new()
    {
        Id = Guid.NewGuid(),
        HabitNodeId = Habit,
        Name = name,
        Type = type,
        SortOrder = order,
        UnitOfMeasureId = unit?.Id,
        UnitOfMeasure = unit,
        ScaleTemplateId = scale,
    };

    private static HabitContent ToContent(HabitType type, HabitConfig? config = null, MetricDefinition[]? fields = null, SegmentDefinition[]? segments = null) =>
        OldComposition.ToContent(type, config, fields ?? [], segments ?? [], "Giro", Guid.NewGuid);

    private static OldView ToOld(HabitContent content, bool repeatable = false) => OldComposition.ToOld(Habit, content, repeatable);

    // ── Da oggi al contenuto ────────────────────────────────────────────────

    [Fact]
    public void An_action_is_empty() => ToContent(HabitType.Action).Should().BeEquivalentTo(HabitContent.Empty);

    [Theory]
    [InlineData(HabitType.Resistance, ElementKind.Elapsed)]
    [InlineData(HabitType.Journal, ElementKind.Text)]
    public void An_abstinence_and_a_diary_are_one_element(HabitType type, ElementKind kind)
    {
        var element = ToContent(type).Loose.Should().ContainSingle().Subject;
        (element.Kind, element.Name).Should().Be((kind, null));
        element.Id.Should().NotBeEmpty();
    }

    [Fact]
    public void A_counter_without_fields_counts_one_at_a_time()
    {
        var content = ToContent(HabitType.Counter);

        content.Loose.Should().ContainSingle().Which.Should().Match<ElementSpec>(
            e => e.Kind == ElementKind.Quantity && e.IsCounted && e.Step == 1 && e.UnitId == null && !e.HasDecimals);
        HabitShape.Of(content, repeatable: false).Way.Should().Be(RecordingWay.CountUp);
    }

    [Fact]
    public void Every_field_becomes_an_element_with_its_own_id()
    {
        MetricDefinition[] fields =
        [
            Field("Ripetizioni", MetricType.Integer), Field("Peso", MetricType.Decimal, 1, Kg), Field("Durata", MetricType.Seconds, 2, Km),
            Field("Fatica", MetricType.Decimal, 3, scale: Scale), Field("Com'è andata", MetricType.Text, 4),
        ];

        var content = ToContent(HabitType.Counter, fields: fields);

        content.Blocks.Should().BeEmpty();
        content.Loose.Select(e => (e.Id, e.Name, e.SortOrder)).Should().Equal(fields.Select(f => (f.Id, (string?)f.Name, f.SortOrder)));
        content.Loose.Select(e => (e.Kind, e.HasDecimals, e.UnitId, e.UnitNature, e.ScaleId)).Should().Equal(
            (ElementKind.Quantity, false, null, null, null), (ElementKind.Quantity, true, Kg.Id, MeasureNature.Reads, null),
            (ElementKind.Time, false, Km.Id, MeasureNature.Adds, null), (ElementKind.Rating, false, null, null, Scale), (ElementKind.Text, false, null, null, null));
        content.Loose.Should().OnlyContain(e => !e.IsCounted);
    }

    /// <summary>Il tempo di una sessione si riconosce perché non ha unità: un campo che non ce l'ha prende i minuti.</summary>
    [Fact]
    public void A_time_field_without_a_unit_takes_minutes() =>
        ToContent(HabitType.Counter, fields: [Field("Durata", MetricType.Seconds)]).Loose.Single().UnitId.Should().Be(OldComposition.MinutesId);

    [Theory]
    [InlineData(TimerMode.Stopwatch)]
    [InlineData(TimerMode.Countdown)]
    [InlineData(TimerMode.Primary)]
    [InlineData(TimerMode.Session)]   // a intervalli, ma senza nessun intervallo: è un cronometro
    public void A_session_is_a_time_before_the_fields(TimerMode mode)
    {
        var effort = Field("Fatica", MetricType.Decimal, 0, scale: Scale);

        var content = ToContent(HabitType.Counter, Timer(mode), [effort]);

        content.InOrder().Select(e => (e.Kind, e.UnitId)).Should().Equal((ElementKind.Time, null), (ElementKind.Rating, null));
        content.InOrder().Last().Id.Should().Be(effort.Id);
    }

    [Fact]
    public void Intervals_are_a_block_of_times()
    {
        SegmentDefinition[] segments = [Segment("Riposo", 1), Segment("Lavoro", 0)];

        var content = ToContent(HabitType.Counter, Timer(TimerMode.Session), [Field("Ripetizioni", MetricType.Integer)], segments);

        var block = content.Blocks.Should().ContainSingle().Subject;
        (block.Name, block.Repeat, block.RepeatCount).Should().Be(("Giro", BlockRepeat.Free, null));
        content.InOrder().Select(e => (e.Id, e.Name, e.Kind)).Should().Equal(
            (segments[1].Id, "Lavoro", ElementKind.Time), (segments[0].Id, "Riposo", ElementKind.Time),
            (content.Loose.Single().Id, "Ripetizioni", ElementKind.Quantity));
    }

    /// <summary>La modalità resta scritta quando il cronometro si spegne: senza il suo interruttore non vale.</summary>
    [Fact]
    public void A_timer_that_is_off_is_not_a_session()
    {
        ToContent(HabitType.Counter, new HabitConfig { TimerMode = TimerMode.Stopwatch }).Loose.Single().IsCounted.Should().BeTrue();
        ToContent(HabitType.Counter, new HabitConfig { HasIntegratedTimer = true }).Loose.Single().IsCounted.Should().BeTrue();
        ToContent(HabitType.Journal, Timer(TimerMode.Stopwatch)).Loose.Single().Kind.Should().Be(ElementKind.Text, "solo un contatore ha il cronometro");
    }

    // ── Dal contenuto a oggi ────────────────────────────────────────────────

    private static ElementSpec Element(ElementKind kind, int order = 0, string? name = null) =>
        new(Guid.NewGuid(), kind, order) { Name = name, ScaleId = kind == ElementKind.Rating ? Scale : null };

    private static BlockSpec Block(int order, params ElementSpec[] elements) => new(Guid.NewGuid(), "Blocco", BlockRepeat.Free, null, order, elements);

    public static TheoryData<string, HabitContent, HabitType> Types => new()
    {
        { "vuota", HabitContent.Empty, HabitType.Action },
        { "da quanto va avanti", new([Element(ElementKind.Elapsed)], []), HabitType.Resistance },
        { "due testi", new([Element(ElementKind.Text), Element(ElementKind.Text, 1)], []), HabitType.Journal },
        { "due voti", new([Element(ElementKind.Rating), Element(ElementKind.Rating, 1)], []), HabitType.State },
        { "una quantità", new([Element(ElementKind.Quantity)], []), HabitType.Counter },
        { "un voto accanto a un blocco", new([Element(ElementKind.Rating)], [Block(1, Element(ElementKind.Quantity))]), HabitType.Counter },
        { "un testo accanto a un blocco", new([Element(ElementKind.Text)], [Block(1, Element(ElementKind.Quantity))]), HabitType.Counter },
        { "un blocco di voti", new([], [Block(0, Element(ElementKind.Rating))]), HabitType.Counter },
    };

    [Theory]
    [MemberData(nameof(Types))]
    public void The_type_comes_from_the_content(string what, HabitContent content, HabitType type) => ToOld(content).Type.Should().Be(type, what);

    /// <summary>Quello che oggi non si può comporre si vede come un contatore, coi campi che le schermate di oggi sanno mostrare.</summary>
    [Fact]
    public void Content_that_cannot_be_made_today_shows_what_it_can()
    {
        var (mood, text) = (Element(ElementKind.Rating, 0, "Umore"), Element(ElementKind.Text, 1, "Oggi"));
        var mixed = ToOld(new HabitContent([text, mood], []));
        (mixed.Type, mixed.HasTimer, mixed.CountedElementId, mixed.SessionElementId).Should().Be((HabitType.Counter, false, null, null));
        mixed.Metrics.Select(m => (m.Id, m.Name, m.Type, m.ScaleTemplateId, m.HabitNodeId)).Should().Equal(
            (mood.Id, "Umore", MetricType.Decimal, Scale, Habit), (text.Id, "Oggi", MetricType.Text, null, Habit));

        // «Registro allenamento»: gli intervalli da una parte, le serie dall'altra
        var (work, reps, weight) = (Element(ElementKind.Time, 0, "Lavoro"), Element(ElementKind.Quantity), Element(ElementKind.Quantity, 1));
        var twoBlocks = ToOld(new HabitContent([], [Block(0, weight, reps), Block(1, work, Element(ElementKind.Time, 1, "Riposo"))]));
        (twoBlocks.Type, twoBlocks.HasTimer, twoBlocks.Mode).Should().Be((HabitType.Counter, true, TimerMode.Session));
        twoBlocks.Segments.Select(s => s.Name).Should().Equal("Lavoro", "Riposo");
        (twoBlocks.Segments[0].Id, twoBlocks.Segments[0].HabitNodeId).Should().Be((work.Id, Habit));
        twoBlocks.Metrics.Select(m => m.Id).Should().Equal(reps.Id, weight.Id);

        ToOld(new HabitContent([], [Block(0)])).Should().Match<OldView>(v => v.Type == HabitType.Counter && !v.HasTimer, "un blocco vuoto non è un cronometro");
    }

    /// <summary>Un blocco di quantità è quello che oggi sono i campi ripetibili: le serie di un allenamento.</summary>
    [Fact]
    public void A_block_of_quantities_reads_as_fields_that_repeat()
    {
        var (reps, mood) = (Element(ElementKind.Quantity, 0, "Ripetizioni"), Element(ElementKind.Rating, 1, "Umore"));
        var sets = Block(0, reps);

        var old = ToOld(new HabitContent([mood], [sets, Block(2, Element(ElementKind.Quantity, 0, "Un altro blocco"))]));

        old.Metrics.Select(m => (m.Id, m.Name)).Should().Equal((reps.Id, "Ripetizioni"), (mood.Id, "Umore"));
        (old.Type, old.Repeatable, old.HasTimer, old.CountedElementId).Should().Be((HabitType.Counter, true, false, null));
        ToOld(new HabitContent([], [sets with { Repeat = BlockRepeat.Once }])).Repeatable.Should().BeFalse("si segna una volta sola");
        ToOld(new HabitContent([], [Block(0, Element(ElementKind.Time))])).Repeatable.Should().BeFalse("i giri del cronometro non sono serie");

        var counted = ToOld(new HabitContent([], [Block(0, reps with { IsCounted = true, Step = 1 })]));
        (counted.CountedElementId, counted.Metrics.Count).Should().Be((null, 1), "dentro un blocco è un campo come gli altri");
    }

    /// <summary>Fino al Task 14 il tipo scritto nel database comanda ancora: un contatore a cui restano solo voti li mostra come campi di un contatore.</summary>
    [Fact]
    public void The_type_can_still_be_told_from_outside()
    {
        var content = new HabitContent([Element(ElementKind.Text, 0, "Com'è andata")], []);

        OldComposition.ToOld(Habit, HabitType.Counter, content, repeatable: false).Should().Match<OldView>(v => v.Type == HabitType.Counter && v.Metrics.Count == 1);
        ToOld(content).Metrics.Should().BeEmpty("da solo un testo è un diario");
    }

    [Fact]
    public void Counting_is_the_tap_counter_only_when_it_is_alone()
    {
        var tap = Element(ElementKind.Quantity) with { Name = null, IsCounted = true, Step = 5 };

        var alone = ToOld(new HabitContent([tap], []));
        (alone.CountedElementId, alone.Metrics.Count).Should().Be((tap.Id, 0));

        var withOthers = ToOld(new HabitContent([tap, Element(ElementKind.Rating, 1)], []));
        (withOthers.CountedElementId, withOthers.Metrics.Count).Should().Be((null, 2));
    }

    /// <summary>Di un tocco le schermate di oggi contano le volte: con «Acqua» direbbero 4 su un obiettivo di 2 litri dopo averne bevuto uno.</summary>
    [Fact]
    public void A_counted_quantity_with_a_name_or_a_unit_is_a_field()
    {
        var tap = Element(ElementKind.Quantity) with { Name = null, IsCounted = true, Step = 0.25m, HasDecimals = true };

        foreach (var water in new[] { tap with { Name = "Acqua" }, tap with { UnitId = Kg.Id } })
        {
            var seen = ToOld(new HabitContent([water], []));
            (seen.Type, seen.CountedElementId).Should().Be((HabitType.Counter, null));
            seen.Metrics.Single().Should().Match<MetricDefinition>(m => m.Id == water.Id && m.Type == MetricType.Decimal && m.UnitOfMeasureId == water.UnitId);
        }
    }

    [Fact]
    public void The_time_of_a_session_is_not_a_field()
    {
        var (session, field) = (Element(ElementKind.Time), Element(ElementKind.Time, 1, "Riscaldamento") with { UnitId = OldComposition.MinutesId });

        var old = ToOld(new HabitContent([session, field], []));

        (old.HasTimer, old.Mode, old.SessionElementId).Should().Be((true, TimerMode.Stopwatch, session.Id));
        old.Metrics.Select(m => (m.Id, m.Type)).Should().Equal((field.Id, MetricType.Seconds));
    }

    // ── Il giro completo ────────────────────────────────────────────────────

    private sealed record Built(HabitType Type, HabitConfig Config, MetricDefinition[] Fields, SegmentDefinition[] Segments);

    /// <summary>Tutto ciò che <c>HabitBuilderViewModel.BuildRequest</c> può produrre con al più tre campi, chiedendo alla sua stessa grammatica che cosa si può
    /// aggiungere: tipo × campi × cronometro × ripetibile.</summary>
    private static IEnumerable<Built> EverythingTheBuilderCanMake()
    {
        FieldNature[] natures = [FieldNature.Quantity, FieldNature.Time, FieldNature.Scale, FieldNature.Text];
        foreach (var start in new[] { HabitComposition.Empty, HabitComposition.Empty with { CountsOccurrences = true }, HabitComposition.Empty with { Sessions = true }, HabitComposition.Empty with { Abstinence = true } })
        {
            var level = new List<HabitComposition> { start };
            for (var size = 0; size <= 3; size++)
            {
                foreach (var made in level.SelectMany(Variants)) yield return made;
                level = [.. level.SelectMany(c => natures.Where(n => HabitCompositionRules.CanAddField(c, n)).Select(n => c with { Fields = [.. c.Fields, n] }))];
            }
        }
    }

    /// <summary>Le regole con cui il creatore decideva il tipo fino ai dati nuovi, riscritte qui per confronto.</summary>
    private static HabitType TypeBefore(HabitComposition c) =>
        c.Fields.Contains(FieldNature.Text) ? HabitType.Journal
        : c.Abstinence ? HabitType.Resistance
        : c.CountsOccurrences || c.Sessions || c.Fields.Any(f => f is FieldNature.Quantity or FieldNature.Time) ? HabitType.Counter
        : c.Fields.Count > 0 ? HabitType.State
        : HabitType.Action;

    private static IEnumerable<Built> Variants(HabitComposition c)
    {
        var type = TypeBefore(c);
        var intervals = type == HabitType.Counter && !c.CountsOccurrences && !c.Sessions;   // SessionBrick.IsAvailable
        foreach (var repeatable in new[] { false, true })
            foreach (var withIntervals in intervals ? new[] { false, true } : [false])
            {
                var config = c.Sessions ? Timer(TimerMode.Stopwatch) : withIntervals ? Timer(TimerMode.Session) : new HabitConfig();
                config.Repeatable = repeatable;
                var fields = c.Fields.Where(f => f != FieldNature.Text).Select((f, i) => f switch
                {
                    FieldNature.Scale => Field($"Campo {i}", MetricType.Decimal, i, scale: Scale),
                    FieldNature.Time => Field($"Campo {i}", MetricType.Seconds, i, Km),
                    _ => i % 2 == 0 ? Field($"Campo {i}", MetricType.Integer, i) : Field($"Campo {i}", MetricType.Decimal, i, Kg),
                }).ToArray();
                yield return new Built(type, config, fields, withIntervals ? [Segment("Lavoro", 0), Segment("Riposo", 1)] : []);
            }
    }

    [Fact]
    public void Whatever_the_builder_makes_today_comes_back_the_same()
    {
        var all = EverythingTheBuilderCanMake().ToList();
        all.Count.Should().BeGreaterThan(150, "l'elenco non deve svuotarsi senza che nessuno se ne accorga");
        all.Select(b => b.Type).Distinct().Should().BeEquivalentTo(Enum.GetValues<HabitType>());

        foreach (var (type, config, fields, segments) in all)
        {
            var what = $"{type}, {config.TimerMode}, [{string.Join(", ", fields.Select(f => f.ScaleTemplateId is null ? f.Type.ToString() : "Scale"))}]";
            var content = ToContent(type, config, fields, segments);
            ContentRules.Problems(content).Should().BeEmpty(what);

            var back = ToOld(content, config.Repeatable);

            (back.Type, back.HasTimer, back.Mode, back.Repeatable).Should().Be((type, config.HasIntegratedTimer, config.TimerMode, config.Repeatable), what);
            // L'unica cosa che il creatore sa comporre e che si perde: i campi di un'astinenza, che nessuna schermata mostra.
            back.Metrics.Select(Show).Should().Equal(type == HabitType.Resistance ? [] : fields.Select(Show), what);
            back.Segments.Select(s => (s.Id, s.Name, s.SortOrder, s.HabitNodeId)).Should().Equal(segments.Select(s => (s.Id, s.Name, s.SortOrder, s.HabitNodeId)), what);
            (back.CountedElementId is not null).Should().Be(type == HabitType.Counter && !config.HasIntegratedTimer && fields.Length == 0, what);
            (back.SessionElementId is not null).Should().Be(config.TimerMode == TimerMode.Stopwatch, what);
        }

        static (Guid, string, MetricType, Guid?, Guid?, int, Guid) Show(MetricDefinition m) => (m.Id, m.Name, m.Type, m.UnitOfMeasureId, m.ScaleTemplateId, m.SortOrder, m.HabitNodeId);
    }

    /// <summary>Le altre perdite del §7 del piano, una per una: se ne compare una nuova, qui non c'è.</summary>
    [Fact]
    public void What_is_lost_on_the_way_is_known()
    {
        var rest = Segment("Riposo", 0);
        (rest.IsRest, rest.DurationSeconds, rest.Color) = (true, 90, "#123456");
        var segment = ToOld(ToContent(HabitType.Counter, Timer(TimerMode.Session), segments: [rest])).Segments.Single();
        (segment.IsRest, segment.DurationSeconds, segment.Color).Should().Be((false, null, null));

        ToOld(ToContent(HabitType.Counter, Timer(TimerMode.Countdown))).Mode.Should().Be(TimerMode.Stopwatch);
        ToOld(ToContent(HabitType.Counter, fields: [Field("Fatica", MetricType.Decimal, scale: Scale)])).Type.Should().Be(HabitType.State);
        ToOld(ToContent(HabitType.Counter, fields: [Field("Com'è andata", MetricType.Text)])).Type.Should().Be(HabitType.Journal);
        ToOld(ToContent(HabitType.State)).Type.Should().Be(HabitType.Action);
    }
}
