using FluentAssertions;
using Recordum.Core.Content;
using Recordum.Core.Services;
using Xunit;

namespace Recordum.Core.Tests.Content;

/// <summary>I vincoli del contenuto, una volta sola (spec §4.2 e §6). Ogni regola ha un caso che la viola e uno vicino che no.</summary>
public sealed class ContentRulesTests
{
    private static ElementSpec Element(ElementKind kind, int order = 0) => new(Guid.NewGuid(), kind, order)
    {
        ScaleId = kind == ElementKind.Rating ? Guid.NewGuid() : null,
    };

    private static BlockSpec Block(string name = "Serie", params ElementSpec[] elements) => new(Guid.NewGuid(), name, BlockRepeat.Free, null, 0, elements);
    private static HabitContent Loose(params ElementSpec[] elements) => new(elements, []);
    private static IEnumerable<ContentProblem> Of(HabitContent content) => ContentRules.Problems(content);

    [Fact]
    public void An_empty_habit_and_one_of_everything_are_fine()
    {
        Of(HabitContent.Empty).Should().BeEmpty();
        Of(new HabitContent(
            [Element(ElementKind.Time) with { UnitId = Guid.NewGuid() }, Element(ElementKind.Rating, 1) with { Look = ElementLook.Slider }, Element(ElementKind.Text, 2)],
            [Block("Serie", Element(ElementKind.Quantity) with { IsCounted = true, Step = 0.25m, HasDecimals = true, UnitId = Guid.NewGuid(), UnitNature = MeasureNature.Adds })]))
            .Should().BeEmpty();
    }

    [Fact]
    public void How_long_it_has_been_going_stands_alone()
    {
        Of(Loose(Element(ElementKind.Elapsed))).Should().BeEmpty();
        Of(Loose(Element(ElementKind.Elapsed), Element(ElementKind.Text, 1))).Should().Equal(ContentProblem.ElapsedNotAlone);
        Of(new HabitContent([Element(ElementKind.Elapsed)], [Block()])).Should().Equal(ContentProblem.ElapsedNotAlone);
        Of(Loose(Element(ElementKind.Elapsed), Element(ElementKind.Elapsed, 1))).Should().Equal(ContentProblem.ElapsedNotAlone);
    }

    [Fact]
    public void A_block_cannot_hold_how_long_it_has_been_going() =>
        Of(new HabitContent([], [Block("Serie", Element(ElementKind.Elapsed))])).Should().Equal(ContentProblem.ElapsedInBlock);

    [Fact]
    public void The_same_block_is_there_once()
    {
        var block = Block("Serie", Element(ElementKind.Quantity));
        Of(new HabitContent([], [block, block with { SortOrder = 1 }])).Should().Equal(ContentProblem.BlockTwice);
        Of(new HabitContent([], [block, Block("Serie", Element(ElementKind.Quantity))])).Should().BeEmpty("due blocchi diversi possono chiamarsi uguale");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_block_has_a_name(string name) =>
        Of(new HabitContent([], [Block(name, Element(ElementKind.Text))])).Should().Equal(ContentProblem.BlockWithoutName);

    [Theory]
    [InlineData(BlockRepeat.Usual, null, false)]
    [InlineData(BlockRepeat.Usual, 0, false)]
    [InlineData(BlockRepeat.Usual, 1, true)]
    [InlineData(BlockRepeat.Free, null, true)]
    [InlineData(BlockRepeat.Free, 3, false)]
    [InlineData(BlockRepeat.Once, null, true)]
    [InlineData(BlockRepeat.Once, 1, false)]
    public void Only_a_block_repeated_a_usual_number_of_times_says_how_many(BlockRepeat repeat, int? count, bool fine)
    {
        var content = new HabitContent([], [Block("Serie", Element(ElementKind.Text)) with { Repeat = repeat, RepeatCount = count }]);
        Of(content).Should().Equal(fine ? [] : [ContentProblem.RepeatCountMissing]);
    }

    [Fact]
    public void A_rating_needs_its_scale() =>
        Of(Loose(Element(ElementKind.Rating) with { ScaleId = null })).Should().Equal(ContentProblem.RatingWithoutScale);

    public static TheoryData<string, ElementSpec> Misplaced => new()
    {
        { "scala su un tempo", Element(ElementKind.Time) with { ScaleId = Guid.NewGuid() } },
        { "unità su un voto", Element(ElementKind.Rating) with { UnitId = Guid.NewGuid() } },
        { "unità su un testo", Element(ElementKind.Text) with { UnitId = Guid.NewGuid() } },
        { "contato su un tempo", Element(ElementKind.Time) with { IsCounted = true } },
        { "passo su un voto", Element(ElementKind.Rating) with { Step = 1 } },
        { "decimali su un tempo", Element(ElementKind.Time) with { HasDecimals = true } },
        { "aspetto su una quantità", Element(ElementKind.Quantity) with { Look = ElementLook.Steps } },
    };

    [Theory]
    [MemberData(nameof(Misplaced))]
    public void A_setting_stays_on_the_kind_it_belongs_to(string what, ElementSpec element)
    {
        Of(Loose(element)).Should().Equal([ContentProblem.FieldOnWrongKind], what);
        Of(new HabitContent([], [Block("Serie", element)])).Should().Equal([ContentProblem.FieldOnWrongKind], "vale anche dentro un blocco: {0}", what);
    }

    [Fact]
    public void Counting_needs_a_positive_step()
    {
        var counted = Element(ElementKind.Quantity) with { IsCounted = true };
        Of(Loose(counted with { Step = 0.25m })).Should().BeEmpty();
        Of(Loose(counted with { Step = null })).Should().Equal(ContentProblem.StepNotPositive);
        Of(Loose(counted with { Step = 0 })).Should().Equal(ContentProblem.StepNotPositive);
        Of(Loose(counted with { Step = -1 })).Should().Equal(ContentProblem.StepNotPositive);
    }

    [Fact]
    public void Every_problem_is_said_once() =>
        Of(Loose(Element(ElementKind.Rating) with { ScaleId = null }, Element(ElementKind.Rating, 1) with { ScaleId = null }, Element(ElementKind.Elapsed, 2)))
            .Should().BeEquivalentTo([ContentProblem.RatingWithoutScale, ContentProblem.ElapsedNotAlone]);
}
