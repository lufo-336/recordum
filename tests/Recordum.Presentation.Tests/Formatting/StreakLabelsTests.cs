using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Tests.Fixtures;
using Xunit;

namespace Recordum.Presentation.Tests.Formatting;

/// <summary>«Giornaliera», «A occorrenze», «Retroattivo» dicevano come si chiama la regola, non che cosa succede ai giorni di fila.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class StreakLabelsTests
{
    [Theory]
    [InlineData("it-IT", StreakMode.Daily, "Giorni previsti")]
    [InlineData("it-IT", StreakMode.Weekly, "Settimane")]
    [InlineData("it-IT", StreakMode.Occurrences, "Giorni fatti")]
    [InlineData("it-IT", StreakMode.Both, "Giorni e settimane")]
    [InlineData("en-US", StreakMode.Weekly, "Weeks")]
    public void A_way_of_counting_is_called_by_what_it_counts(string culture, StreakMode mode, string words)
    {
        using var _ = new CultureScope(culture);
        StreakLabels.For(mode).Should().Be(words);
    }

    [Theory]
    [InlineData("it-IT", StreakRecovery.None, "Si riparte da zero")]
    [InlineData("it-IT", StreakRecovery.GraceDay, "Un giorno di grazia")]
    [InlineData("it-IT", StreakRecovery.Manual, "Non si riparte mai")]
    [InlineData("it-IT", StreakRecovery.Retroactive, "Vale anche registrato dopo")]
    [InlineData("en-US", StreakRecovery.None, "Start over")]
    public void What_happens_after_a_miss_is_said_as_it_happens(string culture, StreakRecovery recovery, string words)
    {
        using var _ = new CultureScope(culture);
        StreakLabels.For(recovery).Should().Be(words);
    }

    [Theory]
    [InlineData("it-IT")]
    [InlineData("en-US")]
    public void Every_choice_explains_itself(string culture)
    {
        using var _ = new CultureScope(culture);
        var said = Enum.GetValues<StreakMode>().Select(StreakLabels.Help).Concat(Enum.GetValues<StreakRecovery>().Select(StreakLabels.Help)).ToList();
        said.Should().OnlyHaveUniqueItems().And.OnlyContain(s => s.EndsWith('.') && s.Length < 140);
    }
}
