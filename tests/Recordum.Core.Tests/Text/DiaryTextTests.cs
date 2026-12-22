using FluentAssertions;
using Recordum.Core.Text;

namespace Recordum.Core.Tests.Text;

public sealed class DiaryTextTests
{
    private static readonly Guid Photo = Guid.Parse("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

    [Fact]
    public void Runs_carry_the_style_without_the_marks()
        => DiaryText.Runs("Al **lago** con *Anna* e #amici").Should().Equal(
            new DiaryRun("Al "), new DiaryRun("lago", Bold: true), new DiaryRun(" con "), new DiaryRun("Anna", Italic: true),
            new DiaryRun(" e "), new DiaryRun("#amici", IsTag: true));

    [Fact]
    public void The_mark_that_opens_a_line_is_not_text()
    {
        DiaryText.Runs("## Mattina").Should().Equal(new DiaryRun("Mattina"));
        DiaryText.Runs("- **latte**").Should().Equal(new DiaryRun("latte", Bold: true));
        DiaryText.Runs("3. pane").Should().Equal(new DiaryRun("pane"));
        DiaryText.Runs("> sera").Should().Equal(new DiaryRun("sera"));
    }

    [Fact]
    public void A_photo_is_a_run_of_its_own()
        => DiaryText.Runs($"ecco {PhotoRefs.Format(Photo, "lago *blu*.jpg")}!").Should().Equal(
            new DiaryRun("ecco "), new DiaryRun("lago *blu*.jpg", Photo: Photo), new DiaryRun("!"));

    [Fact]
    public void A_tag_inside_bold_is_both()
        => DiaryText.Runs("**oggi #mare**").Should().Equal(new DiaryRun("oggi ", Bold: true), new DiaryRun("#mare", Bold: true, IsTag: true));

    [Fact]
    public void An_empty_line_has_no_runs() => DiaryText.Runs("").Should().BeEmpty();

    [Fact]
    public void Arithmetic_is_not_emphasis()
        // «2 * 3 * 4» e i nomi col trattino basso sono testo dell'utente: togliendo i segni cambierebbe che cosa dice.
        => DiaryText.Plain("snake_case_name e 5 _ 6", _ => "").Should().Be("snake_case_name e 5 _ 6");

    [Fact]
    public void Plain_text_keeps_the_lines_and_says_where_a_photo_was()
        => DiaryText.Plain($"# Titolo\r\n- **uno**\n2. due\n> tre\n{PhotoRefs.Format(Photo, "a.jpg")}\n", _ => "[foto]")
            .Should().Be("Titolo\n• uno\n2. due\ntre\n[foto]");
}
