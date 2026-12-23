using FluentAssertions;
using Recordum.Presentation.Formatting;
using Xunit;

namespace Recordum.Presentation.Tests.Formatting;

public class TextSearchTests
{
    [Theory]
    [InlineData("caffe", "Caffè", true)]
    [InlineData("CAFFÈ", "un caffe al giorno", true)]
    [InlineData("  acqua ", "Bere acqua", true)]
    [InlineData("umóre", "Umore", true)]
    [InlineData("", "qualunque cosa", true)]
    [InlineData("   ", "qualunque cosa", true)]
    [InlineData(null, "qualunque cosa", true)]
    [InlineData("nuoto", "Corsa", false)]
    [InlineData("nuoto", null, false)]
    public void A_person_is_not_asked_to_mind_capitals_or_accents(string? typed, string? text, bool found)
        => TextSearch.Finds(typed, text).Should().Be(found);

    [Fact]
    public void Any_of_the_texts_will_do()
        => TextSearch.Finds("corsa", null, "Mattina", "Corsa lenta").Should().BeTrue();
}
