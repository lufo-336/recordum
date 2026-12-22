using FluentAssertions;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Tests.Fixtures;
using Xunit;

namespace Recordum.Presentation.Tests.Formatting;

/// <summary>Le date scritte come nel paese di chi legge.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class DayTextTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);

    [Theory]
    [InlineData("it-IT", "giovedì 3 dicembre")]
    [InlineData("en-US", "Thursday, December 3")]
    [InlineData("en-GB", "Thursday, 3 December")]
    [InlineData("de-DE", "Donnerstag, 3. Dezember")]
    public void A_day_of_this_year(string culture, string expected)
    {
        using var _ = new CultureScope(culture);
        // La virgola inglese dopo il giorno della settimana va e viene con la versione di ICU del sistema.
        DayText.Long(new DateOnly(2026, 12, 3), Today).Replace("day 3", "day, 3", StringComparison.Ordinal).Should().Be(expected);
    }

    [Theory]
    [InlineData("it-IT", "giovedì 4 dicembre 2025")]
    [InlineData("en-US", "Thursday, December 4, 2025")]
    public void Of_another_year_it_says_which(string culture, string expected)
    {
        using var _ = new CultureScope(culture);
        DayText.Long(new DateOnly(2025, 12, 4), Today).Should().Be(expected);
    }

    [Theory]
    [InlineData("it-IT", "7–13 dic 2026", "30 nov – 6 dic 2026", "28 dic 2026 – 3 gen 2027", "7 dic 2026")]
    [InlineData("en-US", "Dec 7–13, 2026", "Nov 30 – Dec 6, 2026", "Dec 28, 2026 – Jan 3, 2027", "Dec 7, 2026")]
    public void A_stretch_does_not_repeat_what_both_ends_share(string culture, string week, string across, string years, string one)
    {
        using var _ = new CultureScope(culture);
        DayText.Range(new(2026, 12, 7), new(2026, 12, 13)).Should().Be(week);
        DayText.Range(new(2026, 11, 30), new(2026, 12, 6)).Should().Be(across);
        DayText.Range(new(2026, 12, 28), new(2027, 1, 3)).Should().Be(years);
        DayText.Range(new(2026, 12, 7), new(2026, 12, 7)).Should().Be(one);
    }

    [Fact]
    public void A_month_has_its_year()
    {
        using var _ = new CultureScope("it-IT");
        DayText.Month(new DateOnly(2026, 12, 1)).Should().Be("dicembre 2026");
    }
}
