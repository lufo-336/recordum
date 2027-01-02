using FluentAssertions;
using Recordum.Core.Recordings;
using Xunit;

namespace Recordum.Core.Tests.Recordings;

public sealed class TimeSharesTests
{
    [Theory]
    [InlineData(new[] { 600, 300, 300 }, 1260, new[] { 600, 300, 360 })]   // più lungo: il resto va all'ultimo
    [InlineData(new[] { 600, 300, 300 }, 1100, new[] { 600, 300, 200 })]
    [InlineData(new[] { 600, 300, 300 }, 700, new[] { 600, 100, 0 })]      // l'ultimo non basta: si risale
    [InlineData(new[] { 600, 300, 300 }, 0, new[] { 0, 0, 0 })]
    [InlineData(new[] { 600, 300, 300 }, 1200, new[] { 600, 300, 300 })]
    [InlineData(new[] { 90 }, 45, new[] { 45 })]
    public void The_difference_goes_from_the_last_one_backwards(int[] seconds, int total, int[] expected)
    {
        var corrected = TimeShares.Correct(seconds, total);

        corrected.Should().Equal(expected);
        corrected.Sum().Should().Be(total, "il totale è quello scritto");
    }
}
