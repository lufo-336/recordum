using System.Globalization;
using FluentAssertions;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Tests.Fixtures;
using Xunit;

namespace Recordum.Presentation.Tests.Formatting;

/// <summary>La stessa ora si leggeva «00:00» nelle Impostazioni, «0:00» in Configura e «12:00 AM» nella testa del gruppo; e scritta
/// come la mostrava la testa, «5:30 AM», nessuna casella la capiva.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class HourTextTests
{
    [Theory]
    [InlineData("it-IT", "05:30")]
    [InlineData("en-US", "5:30 AM")]
    public void An_hour_reads_as_in_the_rest_of_the_app(string culture, string shown)
    {
        using var _ = new CultureScope(culture);
        var time = new TimeOnly(5, 30);

        HourText.Shown(time).Replace('\u202f', ' ').Should().Be(shown);
        HourText.Shown(time).Should().Be(DayText.Time(time));
        HourText.Saved(time).Should().Be("05:30", "quella salvata non cambia col paese");
    }

    [Theory]
    [InlineData("it-IT", "5", 5, 0)]
    [InlineData("it-IT", "05.30", 5, 30)]
    [InlineData("it-IT", "17:30", 17, 30)]
    [InlineData("it-IT", "5:30 pm", 17, 30)]
    [InlineData("en-US", "17:30", 17, 30)]
    [InlineData("en-US", "5:30 AM", 5, 30)]
    [InlineData("en-US", "5:30\u202fAM", 5, 30)]
    [InlineData("en-US", " 5:30pm ", 17, 30)]
    [InlineData("en-US", "5 am", 5, 0)]
    [InlineData("en-US", "5.30 am", 5, 30)]
    [InlineData("en-US", "12 AM", 0, 0)]
    [InlineData("en-US", "12:15 PM", 12, 15)]
    public void An_hour_is_understood_however_it_is_written(string culture, string typed, int hour, int minute)
    {
        using var _ = new CultureScope(culture);
        HourText.TryParse(typed, out var time).Should().BeTrue();
        time.Should().Be(new TimeOnly(hour, minute));
    }

    [Theory]
    [InlineData("")]
    [InlineData("presto")]
    [InlineData("25:00")]
    [InlineData("5:99")]
    [InlineData("17:30 PM")]
    [InlineData("AM")]
    public void What_is_not_an_hour_is_not_understood(string typed)
    {
        using var _ = new CultureScope("en-US");
        HourText.TryParse(typed, out var _).Should().BeFalse();
    }

    /// <summary>La casella mostra l'ora capita: chi ne corregge una cifra parte da lì, anche dove si scrive in un altro modo.</summary>
    [Theory]
    [InlineData("it-IT")]
    [InlineData("en-US")]
    [InlineData("en-GB")]
    [InlineData("en-CA")]
    [InlineData("en-NZ")]
    [InlineData("de-DE")]
    [InlineData("fr-CA")]
    [InlineData("es-MX")]
    [InlineData("fi-FI")]
    [InlineData("da-DK")]
    [InlineData("bg-BG")]
    [InlineData("ko-KR")]
    [InlineData("ar-EG")]
    public void What_the_box_shows_can_be_read_back(string culture)
    {
        using var _ = new CultureScope(culture);
        foreach (var time in new TimeOnly[] { new(0, 0), new(4, 30), new(9, 5), new(12, 0), new(12, 45), new(17, 20), new(23, 59) })
            (HourText.TryParse(HourText.Shown(time), out var read), read).Should().Be((true, time), HourText.Shown(time));
    }
}
