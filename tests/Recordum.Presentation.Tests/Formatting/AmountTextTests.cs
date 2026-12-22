using FluentAssertions;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Tests.Fixtures;
using Xunit;

namespace Recordum.Presentation.Tests.Formatting;

[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class AmountTextTests
{
    /// <summary>Poco non è niente, e quasi tutto non è tutto.</summary>
    [Theory]
    [InlineData(0, "0%")]
    [InlineData(0.004, "<1%")]
    [InlineData(0.125, "13%")]
    [InlineData(0.4, "40%")]
    [InlineData(0.997, ">99%")]
    [InlineData(1, "100%")]
    public void A_part_is_a_percentage(double part, string text)
    {
        using var italian = new CultureScope("it-IT");
        AmountText.Percent(part).Should().Be(text);
    }
}
