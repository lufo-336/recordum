using FluentAssertions;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Templates;
using Xunit;

namespace Recordum.Core.Tests.Templates;

public class TemplatePayloadJsonTests
{
    private static readonly Guid Sets = Guid.NewGuid(), Kg = Guid.NewGuid(), Cups = Guid.NewGuid();

    /// <summary>Ogni proprietà con un valore diverso da quello di partenza.</summary>
    private static TemplatePayload Everything() => new()
    {
        Node = new TemplateNode
        {
            Name = "Palestra", Color = "#112233", Icon = "dumbbell", ResetTime = new TimeOnly(4, 30),
            Goal = new TemplateGoal { Name = "Tutte", Target = 5, Period = GoalPeriodType.Rolling, RollingDays = 7, Habits = [0, 2], Required = 1 },
            Children =
            [
                new TemplateNode
                {
                    Name = "Panca", Description = "Piana",
                    Elements = [new TemplateElement(Cups, ElementKind.Quantity, 1) { Name = "Caffè", Unit = "tazze", IsCounted = true, Step = 0.25m, HasDecimals = true }],
                    Blocks = [new TemplateBlockUse(Sets, 2)],
                    Rules = new TemplateRules
                    {
                        ScheduleType = ScheduleType.SpecificDays, ScheduleDaysJson = """["Mon"]""", ScheduleWeeklyTarget = 3, ScheduleEveryXDays = 2, ScheduleMonthlyDaysJson = "[1]",
                        StreakMode = StreakMode.Weekly, StreakRecovery = StreakRecovery.Manual, StreakToleranceMinutes = 90, NoteMarkerColor = "#00aa55", Repeatable = true, SeriesLabels = ["Mattina"],
                    },
                    Prefs = new HabitUiPrefs { KeyFigure = "streak", Strip = HomeStrip.None, JournalGesture = JournalPrimaryGesture.QuickNote },
                    Goal = new TemplateGoal { Target = 100.5m, Period = GoalPeriodType.Open, ElementId = Kg },
                },
                new TemplateNode { Name = "Gambe", Children = [new TemplateNode { Name = "Squat", Blocks = [new TemplateBlockUse(Sets, 0)], Goal = new TemplateGoal { Target = 3, BlockId = Sets } }] },
                new TemplateNode { Name = "Vuoto", Children = [] },
            ],
        },
        Blocks =
        [
            new TemplateBlock(Sets, "Serie", BlockRepeat.Usual, 4,
                [new TemplateElement(Kg, ElementKind.Quantity, 0) { Name = "Peso", Unit = "kg" }, new TemplateElement(Guid.NewGuid(), ElementKind.Rating, 1) { Scale = "sforzo", Look = ElementLook.Slider }]),
        ],
        Units = [new TemplateUnit("tazze", "Tazze", "tz", MeasureNature.Reads)],
        Scales = [new TemplateScale("sforzo", "Sforzo", 0, 10, ScalePrecision.Decimal, [new TemplateAnchor(0, "Niente"), new TemplateAnchor(10, null)])],
    };

    [Fact]
    public void What_is_written_reads_back_the_same()
    {
        var payload = Everything();
        var json = TemplatePayloadJson.Write(payload);

        json.Should().StartWith("""{"version":3,"node":{"name":"Palestra",""").And.Contain("Caffè").And.Contain("\"kind\":\"Quantity\"");
        TemplatePayloadJson.Read(json).Should().BeEquivalentTo(payload, o => o.WithStrictOrdering());
        TemplatePayloadJson.Read(json).Node.Children!.Select(c => c.IsGroup).Should().Equal(false, true, true);
    }

    [Fact]
    public void The_shortest_template_is_a_name()
    {
        var read = TemplatePayloadJson.Read("""{"version":3,"node":{"name":"Fatto"}}""");
        read.Should().BeEquivalentTo(new TemplatePayload { Node = new TemplateNode { Name = "Fatto" } });
        read.Node.IsGroup.Should().BeFalse();
    }

    /// <summary>I modelli di prima (senza versione, o 1 e 2), quelli di un'app più nuova, e ciò che non è un modello.</summary>
    [Theory]
    [InlineData("""{"node":{"name":"Acqua","habit_type":"Counter"},"metrics":[]}""")]
    [InlineData("""{"version":1,"node":{"name":"Acqua"}}""")]
    [InlineData("""{"version":2,"node":{"name":"Acqua"}}""")]
    [InlineData("""{"version":4,"node":{"name":"Acqua"}}""")]
    [InlineData("""{"version":"3","node":{"name":"Acqua"}}""")]
    [InlineData("""{"version":3}""")]
    [InlineData("""{"version":3,"node":{}}""")]
    [InlineData("""{"version":3,"node":{"name":"Acqua","elements":[{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","kind":"Smell","sort_order":0}]}}""")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("")]
    [InlineData("rotto")]
    public void What_it_cannot_read_it_says(string json) =>
        FluentActions.Invoking(() => TemplatePayloadJson.Read(json)).Should().Throw<NotSupportedException>();

    /// <summary>Un blocco che non c'è, che c'è due volte o usato due volte dalla stessa abitudine: anche in fondo a un gruppo.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 1)]
    [InlineData(1, 2)]
    public void Blocks_that_do_not_add_up_are_refused(int defined, int used)
    {
        var habit = new TemplateNode { Name = "Squat", Blocks = [.. Enumerable.Range(0, used).Select(i => new TemplateBlockUse(Sets, i))] };
        TemplatePayload With(TemplateNode node) => new() { Node = node, Blocks = [.. Enumerable.Range(0, defined).Select(_ => new TemplateBlock(Sets, "Serie", BlockRepeat.Free, null, []))] };

        foreach (var node in new[] { habit, new TemplateNode { Name = "Gambe", Children = [new TemplateNode { Name = "Vuoto" }, habit] } })
            FluentActions.Invoking(() => TemplatePayloadJson.Read(TemplatePayloadJson.Write(With(node)))).Should().Throw<NotSupportedException>();
    }

    /// <summary>Unità e scale hanno un id per archivio: nel modello va il codice, e chi legge lo trova nel suo.</summary>
    [Fact]
    public void Units_and_scales_travel_by_code()
    {
        var (kg, pain) = (new UnitOfMeasure { Id = Guid.NewGuid(), Code = "kg", Nature = MeasureNature.Reads }, Guid.NewGuid());
        var block = new BlockSpec(Sets, "Serie", BlockRepeat.Free, null, 2,
            [new ElementSpec(Kg, ElementKind.Quantity, 0) { Name = "Peso", UnitId = kg.Id, UnitNature = MeasureNature.Reads, HasDecimals = true }, new ElementSpec(Cups, ElementKind.Rating, 1) { ScaleId = pain, Look = ElementLook.List }]);

        var written = TemplateBlock.Of(block, id => id == kg.Id ? "kg" : null, id => id == pain ? "pain" : null);

        written.Elements.Select(e => (e.Unit, e.Scale)).Should().Equal(("kg", null), (null, "pain"));
        written.ToSpec(2, code => code == "kg" ? kg : null, code => code == "pain" ? pain : null).Should().BeEquivalentTo(block);
    }
}
