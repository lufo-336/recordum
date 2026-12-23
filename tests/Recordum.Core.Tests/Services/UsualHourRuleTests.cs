using Recordum.Core.Services;
using Xunit;

namespace Recordum.Core.Tests.Services;

/// <summary>«Di solito verso le …»: si dice solo quando c'è un «di solito», e con l'ora giusta.</summary>
public sealed class UsualHourRuleTests
{
    private static int At(int hour, int minute = 0) => hour * 60 + minute;

    private static int[] Times(int count, int minute) => [.. Enumerable.Repeat(minute, count)];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void A_few_records_are_not_a_habit_yet(int count) =>
        Assert.Null(UsualHourRule.Of(Times(count, At(21, 50))));

    [Theory]
    [InlineData(21, 50, 22, 0)]    // l'ora piena più vicina, non quella già passata
    [InlineData(8, 5, 8, 0)]
    [InlineData(8, 20, 8, 30)]
    [InlineData(23, 55, 0, 0)]     // e a mezzanotte si gira pagina
    public void The_nearest_half_hour(int hour, int minute, int expectedHour, int expectedMinute) =>
        Assert.Equal(new TimeOnly(expectedHour, expectedMinute), UsualHourRule.Of(Times(5, At(hour, minute))));

    [Fact]
    public void Around_midnight_the_two_sides_are_the_same_evening() =>
        Assert.Equal(new TimeOnly(0, 0), UsualHourRule.Of([At(23, 40), At(23, 50), At(0, 5), At(0, 10), At(23, 55), At(0, 15)]));

    [Fact]
    public void The_two_busiest_hours_must_hold_half_of_the_records()
    {
        int[] spread = [At(10), At(12), At(14), At(16), At(18)];
        Assert.Equal(new TimeOnly(7, 0), UsualHourRule.Of([.. Times(5, At(7)), .. spread]));
        Assert.Null(UsualHourRule.Of([.. Times(4, At(7)), .. spread]));
    }

    [Fact]
    public void A_glass_every_hour_has_no_usual_hour() =>
        Assert.Null(UsualHourRule.Of([.. Enumerable.Range(0, 24).Select(h => At(h, 30))]));

    /// <summary>Di due momenti buoni vince quello più frequente, ovunque sia nella giornata.</summary>
    [Fact]
    public void The_busier_of_two_moments_wins()
    {
        Assert.Equal(new TimeOnly(20, 0), UsualHourRule.Of([.. Times(5, At(7)), .. Times(6, At(20))]));
        Assert.Equal(new TimeOnly(7, 0), UsualHourRule.Of([.. Times(6, At(7)), .. Times(5, At(20))]));
    }
}
