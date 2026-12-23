using FluentAssertions;
using Recordum.Presentation.Formatting;
using Xunit;

namespace Recordum.Presentation.Tests.Formatting;

/// <summary>TEL5-17: il campo durata dei fogli sessione. Un numero nudo sono minuti; ore e minuti con un separatore che la
/// tastiera numerica del telefono ha («.», «,», spazio) o con «:» dal computer; il campo mostra le parole di
/// <see cref="DurationFormat.FormatWords"/> e le rilegge.</summary>
public class SessionDurationTextTests
{
    [Theory]
    [InlineData("45", 45 * 60)]          // numero nudo = minuti (prima: 45 secondi)
    [InlineData("90", 90 * 60)]
    [InlineData("0", 0)]
    [InlineData(" 45 ", 45 * 60)]
    [InlineData("1.30", 90 * 60)]        // tastiera numerica: punto
    [InlineData("1,30", 90 * 60)]        // virgola
    [InlineData("1 30", 90 * 60)]        // spazio
    [InlineData("1:30", 90 * 60)]        // computer: h:mm
    [InlineData("1:05:09", 3909)]        // h:mm:ss
    [InlineData("1h30", 90 * 60)]
    [InlineData("1h", 3600)]
    [InlineData("1 h 05 min", 3900)]     // ciò che il campo mostra
    [InlineData("30 min", 1800)]
    [InlineData("20 min 30 s", 1230)]
    [InlineData("14 s", 14)]
    [InlineData("1g 2h", 93600)]
    [InlineData("1d 2h", 93600)]         // la stessa cosa in inglese
    public void Parses(string text, int expectedSeconds)
    {
        SessionDurationText.TryParse(text, out var s).Should().BeTrue();
        s.Should().Be(expectedSeconds);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("abc")]
    [InlineData("1.5")]                  // ambiguo (un'ora e mezza o 1:05?): i minuti dopo il separatore sono due cifre
    [InlineData("1.60")]                 // minuti oltre 59
    [InlineData("1:30:60")]
    [InlineData("-10")]
    [InlineData("1.2.3")]
    [InlineData("99999999999")]          // non deve lanciare
    [InlineData("99999999:00")]          // overflow silenzioso
    [InlineData("min")]
    public void Rejects(string text) => SessionDurationText.TryParse(text, out _).Should().BeFalse();

    [Theory]
    [InlineData(14)]
    [InlineData(1230)]
    [InlineData(1800)]
    [InlineData(3600)]
    [InlineData(3900)]
    [InlineData(93600)]                  // con la lettera dei giorni della lingua in uso
    public void What_the_field_shows_parses_back(int seconds)
    {
        var text = SessionDurationText.Format(seconds);
        SessionDurationText.TryParse(text, out var back).Should().BeTrue();
        back.Should().Be(seconds);
    }

    [Fact]
    public void Field_shows_words_not_a_clock() => SessionDurationText.Format(1800).Should().Be("30 min");
}
