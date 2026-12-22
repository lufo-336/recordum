using FluentAssertions;
using Recordum.Core.Services;

namespace Recordum.Core.Tests.Services;

/// <summary>Come i giorni di un'abitudine diventano le barre o i punti di un grafico. Il 7 dicembre 2026 è un lunedì.</summary>
public sealed class SeriesBucketsTests
{
    private static SeriesDay Day(int day, params decimal[] values) => new(new DateOnly(2026, 12, day), values.Length, values.Sum(), values.Max(), values[^1]);

    private static (int Day, decimal Value)[] By(SeriesSpan span, SeriesRule rule, params SeriesDay[] days)
        => [.. SeriesBuckets.Of(days, span, rule).Select(b => (b.Start.Day, b.Value))];

    [Fact]
    public void A_day_is_worth_what_the_rule_says()
    {
        var day = Day(9, 60, 80, 70);
        By(SeriesSpan.Day, SeriesRule.Sum, day).Should().Equal((9, 210));
        By(SeriesSpan.Day, SeriesRule.Mean, day).Should().Equal((9, 70));
        By(SeriesSpan.Day, SeriesRule.Highest, day).Should().Equal((9, 80));
        By(SeriesSpan.Day, SeriesRule.Last, day).Should().Equal((9, 70));
        By(SeriesSpan.Day, SeriesRule.Days, day).Should().Equal((9, 1));
    }

    [Fact]
    public void A_week_goes_from_monday_to_sunday()
        => By(SeriesSpan.Week, SeriesRule.Sum, Day(6, 1), Day(7, 10), Day(13, 20), Day(14, 5)).Should().Equal((30, 1), (7, 30), (14, 5));

    [Fact]
    public void In_a_week_what_is_read_is_averaged_day_by_day()
        // Tre letture il lunedì non pesano più della lettura del giovedì: è la stessa media che la testa dell'abitudine fa sui giorni.
        => By(SeriesSpan.Week, SeriesRule.Last, Day(7, 1, 1, 2), Day(10, 4)).Should().Equal((7, 3));

    [Fact]
    public void The_best_of_a_week_is_the_best_of_its_days()
        => By(SeriesSpan.Week, SeriesRule.Highest, Day(7, 60, 80), Day(10, 70)).Should().Equal((7, 80));

    [Fact]
    public void Days_are_counted_not_records()
        => By(SeriesSpan.Week, SeriesRule.Days, Day(7, 1, 1, 1), Day(10, 1)).Should().Equal((7, 2));

    [Fact]
    public void A_month_starts_on_its_first_day()
        => SeriesBuckets.Of([Day(1, 2), Day(31, 3)], SeriesSpan.Month, SeriesRule.Sum).Should().Equal(new SeriesBucket(new DateOnly(2026, 12, 1), 5, 2));

    [Fact]
    public void Where_nothing_was_recorded_there_is_no_bucket()
        => By(SeriesSpan.Day, SeriesRule.Sum, Day(1, 2), Day(9, 3)).Should().HaveCount(2);

    [Theory]
    [InlineData(SeriesSpan.Day, 9, 9)]
    [InlineData(SeriesSpan.Week, 7, 13)]
    [InlineData(SeriesSpan.Month, 1, 31)]
    public void Every_span_knows_its_first_and_last_day(SeriesSpan span, int first, int last)
    {
        SeriesBuckets.StartOf(new DateOnly(2026, 12, 9), span).Day.Should().Be(first);
        SeriesBuckets.EndOf(new DateOnly(2026, 12, first), span).Day.Should().Be(last);
    }
}
