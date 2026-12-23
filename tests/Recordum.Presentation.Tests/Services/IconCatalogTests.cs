using FluentAssertions;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Xunit;

namespace Recordum.Presentation.Tests.Services;

[Collection(ProcessGlobalCultureCollection.Name)]
public class IconCatalogTests
{
    /// <summary>Si cercava nel nome che l'icona ha nel codice («BookOpen»): in italiano «libro» non trovava niente.</summary>
    [Theory]
    [InlineData("it-IT", "libro", "Icon.BookOpen")]
    [InlineData("it-IT", "palestra", "Icon.Dumbbell")]
    [InlineData("it-IT", "caffe", "Icon.Coffee")]
    [InlineData("it-IT", "SIGARETTA", "Icon.Cigarette")]
    [InlineData("it-IT", "acqua", "Icon.GlassWater")]
    [InlineData("en-US", "book", "Icon.BookOpen")]
    [InlineData("en-US", "gym", "Icon.Dumbbell")]
    [InlineData("en-US", "water", "Icon.Droplet")]
    public void An_icon_is_found_by_the_words_of_the_language_in_use(string culture, string typed, string expected)
    {
        using var _ = new CultureScope(culture);

        IconCatalog.Search(typed).Should().Contain(expected);
    }

    /// <summary>Il nome è quello che si legge passandoci sopra: di ogni icona, uno solo, e mai quello del codice.</summary>
    [Theory]
    [InlineData("it-IT")]
    [InlineData("en-US")]
    public void Every_icon_has_a_name_of_its_own(string culture)
    {
        using var _ = new CultureScope(culture);

        var names = IconCatalog.All.Select(IconCatalog.NameOf).ToList();

        names.Should().OnlyHaveUniqueItems().And.OnlyContain(n => n.Length > 1 && char.IsUpper(n[0]) && !n.Skip(1).Any(char.IsUpper) || n == "T-shirt");
    }

    [Fact]
    public void All_is_non_empty()
        => IconCatalog.All.Should().NotBeEmpty();

    [Fact]
    public void Search_empty_returns_all()
        => IconCatalog.Search("").Should().Equal(IconCatalog.All);

    [Fact]
    public void Search_null_returns_all()
        => IconCatalog.Search(null).Should().Equal(IconCatalog.All);

    [Fact]
    public void Search_is_case_insensitive_substring_over_the_name()
    {
        using var _ = new CultureScope("en-US");
        // "Icon.Dumbbell" should match "dumb"
        IconCatalog.All.Should().Contain("Icon.Dumbbell");
        IconCatalog.Search("dumb").Should().Contain("Icon.Dumbbell");
        IconCatalog.Search("DUMB").Should().Contain("Icon.Dumbbell");
    }

    [Fact]
    public void Search_no_match_is_empty()
        => IconCatalog.Search("zzzznomatch").Should().BeEmpty();
}
