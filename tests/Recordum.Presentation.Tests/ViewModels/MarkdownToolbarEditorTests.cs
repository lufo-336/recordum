using FluentAssertions;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;

namespace Recordum.Presentation.Tests.ViewModels;

public sealed class MarkdownToolbarEditorTests
{
    [Fact]
    public void ToggleBold_empty_selection_inserts_pair_and_toggles_back()
    {
        var first = MarkdownToolbarEditor.ToggleBold(string.Empty, 0, 0);

        first.Text.Should().Be("****");
        first.SelectionStart.Should().Be(2);
        first.SelectionLength.Should().Be(0);

        var second = MarkdownToolbarEditor.ToggleBold(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().BeEmpty();
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ToggleBold_empty_selection_in_middle_of_text_round_trips()
    {
        var first = MarkdownToolbarEditor.ToggleBold("ciao mondo", 5, 0);

        first.Text.Should().Be("ciao ****mondo");
        first.SelectionStart.Should().Be(7);
        first.SelectionLength.Should().Be(0);

        var second = MarkdownToolbarEditor.ToggleBold(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("ciao mondo");
        second.SelectionStart.Should().Be(5);
        second.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ToggleBold_selected_word_wraps_keeps_inner_selected_and_toggles_back()
    {
        var first = MarkdownToolbarEditor.ToggleBold("ciao mondo", 5, 5);

        first.Text.Should().Be("ciao **mondo**");
        first.SelectionStart.Should().Be(7);
        first.SelectionLength.Should().Be(5);

        var second = MarkdownToolbarEditor.ToggleBold(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("ciao mondo");
        second.SelectionStart.Should().Be(5);
        second.SelectionLength.Should().Be(5);
    }

    [Fact]
    public void ToggleBold_selection_including_markers_unwraps()
    {
        var result = MarkdownToolbarEditor.ToggleBold("ciao **mondo**", 5, 9);

        result.Text.Should().Be("ciao mondo");
        result.SelectionStart.Should().Be(5);
        result.SelectionLength.Should().Be(5);
    }

    [Fact]
    public void ToggleBold_selection_spanning_two_separate_bold_spans_does_not_corrupt_inner_markers()
    {
        var result = MarkdownToolbarEditor.ToggleBold("**uno** e **due**", 0, 17);

        result.Text.Should().Be("****uno** e **due****");
        result.SelectionStart.Should().Be(2);
        result.SelectionLength.Should().Be(17);
    }

    [Fact]
    public void ToggleBold_selection_inside_outer_markers_spanning_two_bold_spans_does_not_corrupt_inner_markers()
    {
        var result = MarkdownToolbarEditor.ToggleBold("**uno** e **due**", 2, 13);

        result.Text.Should().Be("****uno** e **due****");
        result.SelectionStart.Should().Be(4);
        result.SelectionLength.Should().Be(13);
    }

    [Fact]
    public void ToggleBold_full_bold_word_selected_unwraps_cleanly()
    {
        var result = MarkdownToolbarEditor.ToggleBold("**parola**", 0, 10);

        result.Text.Should().Be("parola");
        result.SelectionStart.Should().Be(0);
        result.SelectionLength.Should().Be(6);
    }

    [Fact]
    public void ToggleItalic_selection_inside_outer_markers_spanning_two_italic_spans_does_not_corrupt_inner_markers()
    {
        var result = MarkdownToolbarEditor.ToggleItalic("*uno* e *due*", 1, 11);

        result.Text.Should().Be("**uno* e *due**");
        result.SelectionStart.Should().Be(2);
        result.SelectionLength.Should().Be(11);
    }

    [Fact]
    public void ToggleItalic_full_italic_word_selected_unwraps_cleanly()
    {
        var result = MarkdownToolbarEditor.ToggleItalic("*parola*", 0, 8);

        result.Text.Should().Be("parola");
        result.SelectionStart.Should().Be(0);
        result.SelectionLength.Should().Be(6);
    }

    [Theory]
    [InlineData("parola", 0, 0, "****parola", 2, 0)]
    [InlineData("parola", 6, 0, "parola****", 8, 0)]
    public void ToggleBold_at_text_edges_round_trips(
        string initial, int start, int length, string expectedText, int expectedStart, int expectedLength)
    {
        var first = MarkdownToolbarEditor.ToggleBold(initial, start, length);

        first.Text.Should().Be(expectedText);
        first.SelectionStart.Should().Be(expectedStart);
        first.SelectionLength.Should().Be(expectedLength);

        var second = MarkdownToolbarEditor.ToggleBold(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be(initial);
        second.SelectionStart.Should().Be(start);
        second.SelectionLength.Should().Be(length);
    }

    [Fact]
    public void ToggleItalic_empty_selection_inserts_pair_and_toggles_back()
    {
        var first = MarkdownToolbarEditor.ToggleItalic(string.Empty, 0, 0);

        first.Text.Should().Be("**");
        first.SelectionStart.Should().Be(1);
        first.SelectionLength.Should().Be(0);

        var second = MarkdownToolbarEditor.ToggleItalic(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().BeEmpty();
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ToggleItalic_selected_word_wraps_and_toggles_back()
    {
        var first = MarkdownToolbarEditor.ToggleItalic("ciao mondo", 0, 4);

        first.Text.Should().Be("*ciao* mondo");
        first.SelectionStart.Should().Be(1);
        first.SelectionLength.Should().Be(4);

        var second = MarkdownToolbarEditor.ToggleItalic(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("ciao mondo");
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(4);
    }

    [Fact]
    public void ToggleItalic_selection_including_markers_unwraps()
    {
        var result = MarkdownToolbarEditor.ToggleItalic("*ciao* mondo", 0, 6);

        result.Text.Should().Be("ciao mondo");
        result.SelectionStart.Should().Be(0);
        result.SelectionLength.Should().Be(4);
    }

    [Fact]
    public void ToggleItalic_does_not_mistake_bold_markers_for_italic_on_empty_pair()
    {
        var first = MarkdownToolbarEditor.ToggleItalic("****", 2, 0);

        first.Text.Should().Be("******");
        first.SelectionStart.Should().Be(3);
        first.SelectionLength.Should().Be(0);

        var second = MarkdownToolbarEditor.ToggleItalic(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("****");
        second.SelectionStart.Should().Be(2);
        second.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ToggleItalic_does_not_mistake_bold_markers_for_italic_around_selection()
    {
        var first = MarkdownToolbarEditor.ToggleItalic("**mondo**", 2, 5);

        first.Text.Should().Be("***mondo***");
        first.SelectionStart.Should().Be(3);
        first.SelectionLength.Should().Be(5);

        var second = MarkdownToolbarEditor.ToggleItalic(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("**mondo**");
        second.SelectionStart.Should().Be(2);
        second.SelectionLength.Should().Be(5);
    }

    [Fact]
    public void ToggleItalic_does_not_mistake_bold_markers_inside_selection()
    {
        var first = MarkdownToolbarEditor.ToggleItalic("**mondo**", 0, 9);

        first.Text.Should().Be("***mondo***");
        first.SelectionStart.Should().Be(1);
        first.SelectionLength.Should().Be(9);

        var second = MarkdownToolbarEditor.ToggleItalic(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("**mondo**");
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(9);
    }

    [Fact]
    public void ToggleItalic_at_start_of_word_round_trips()
    {
        var first = MarkdownToolbarEditor.ToggleItalic("mondo", 0, 0);

        first.Text.Should().Be("**mondo");
        first.SelectionStart.Should().Be(1);
        first.SelectionLength.Should().Be(0);

        var second = MarkdownToolbarEditor.ToggleItalic(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("mondo");
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ToggleHeading_empty_text_adds_hash_space_and_toggles_back()
    {
        var first = MarkdownToolbarEditor.ToggleHeading(string.Empty, 0, 0);

        first.Text.Should().Be("# ");
        first.SelectionStart.Should().Be(2);
        first.SelectionLength.Should().Be(0);

        var second = MarkdownToolbarEditor.ToggleHeading(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().BeEmpty();
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ToggleHeading_single_line_shifts_cursor_and_selection_round_trip()
    {
        var cursorFirst = MarkdownToolbarEditor.ToggleHeading("Titolo", 3, 0);
        cursorFirst.Text.Should().Be("# Titolo");
        cursorFirst.SelectionStart.Should().Be(5);
        cursorFirst.SelectionLength.Should().Be(0);

        var cursorSecond = MarkdownToolbarEditor.ToggleHeading(cursorFirst.Text, cursorFirst.SelectionStart, cursorFirst.SelectionLength);
        cursorSecond.Text.Should().Be("Titolo");
        cursorSecond.SelectionStart.Should().Be(3);
        cursorSecond.SelectionLength.Should().Be(0);

        var selFirst = MarkdownToolbarEditor.ToggleHeading("ciao mondo", 5, 5);
        selFirst.Text.Should().Be("# ciao mondo");
        selFirst.SelectionStart.Should().Be(7);
        selFirst.SelectionLength.Should().Be(5);

        var selSecond = MarkdownToolbarEditor.ToggleHeading(selFirst.Text, selFirst.SelectionStart, selFirst.SelectionLength);
        selSecond.Text.Should().Be("ciao mondo");
        selSecond.SelectionStart.Should().Be(5);
        selSecond.SelectionLength.Should().Be(5);
    }

    [Theory]
    [InlineData("# Titolo", 4, 0, "Titolo", 2, 0)]
    [InlineData("## Titolo", 5, 0, "Titolo", 2, 0)]
    [InlineData("### Titolo", 6, 0, "Titolo", 2, 0)]
    [InlineData("###### Titolo", 9, 0, "Titolo", 2, 0)]
    public void ToggleHeading_removes_any_markdown_heading_level_one_to_six(
        string initial, int start, int length, string expectedText, int expectedStart, int expectedLength)
    {
        var result = MarkdownToolbarEditor.ToggleHeading(initial, start, length);

        result.Text.Should().Be(expectedText);
        result.SelectionStart.Should().Be(expectedStart);
        result.SelectionLength.Should().Be(expectedLength);
    }

    [Fact]
    public void ToggleHeading_does_not_treat_inline_tag_at_line_start_as_heading()
    {
        var first = MarkdownToolbarEditor.ToggleHeading("#lavoro", 0, 0);

        first.Text.Should().Be("# #lavoro");
        first.SelectionStart.Should().Be(2);
        first.SelectionLength.Should().Be(0);

        var second = MarkdownToolbarEditor.ToggleHeading(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("#lavoro");
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ToggleHeading_multiline_selection_toggles_all_touched_lines_and_preserves_crlf()
    {
        var first = MarkdownToolbarEditor.ToggleHeading("prima\r\nseconda", 0, 14);

        first.Text.Should().Be("# prima\r\n# seconda");
        first.SelectionStart.Should().Be(2);
        first.SelectionLength.Should().Be(16);

        var second = MarkdownToolbarEditor.ToggleHeading(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("prima\r\nseconda");
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(14);
    }

    [Fact]
    public void ToggleHeading_at_trailing_empty_line_adds_prefix_on_that_line()
    {
        var first = MarkdownToolbarEditor.ToggleHeading("prima\n", 6, 0);

        first.Text.Should().Be("prima\n# ");
        first.SelectionStart.Should().Be(8);
        first.SelectionLength.Should().Be(0);

        var second = MarkdownToolbarEditor.ToggleHeading(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("prima\n");
        second.SelectionStart.Should().Be(6);
        second.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ToggleBulletList_empty_text_adds_bullet_and_toggles_back()
    {
        var first = MarkdownToolbarEditor.ToggleBulletList(string.Empty, 0, 0);

        first.Text.Should().Be("- ");
        first.SelectionStart.Should().Be(2);
        first.SelectionLength.Should().Be(0);

        var second = MarkdownToolbarEditor.ToggleBulletList(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().BeEmpty();
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ToggleBulletList_single_line_shifts_cursor_and_round_trips()
    {
        var first = MarkdownToolbarEditor.ToggleBulletList("voce", 4, 0);

        first.Text.Should().Be("- voce");
        first.SelectionStart.Should().Be(6);
        first.SelectionLength.Should().Be(0);

        var second = MarkdownToolbarEditor.ToggleBulletList(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("voce");
        second.SelectionStart.Should().Be(4);
        second.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ToggleBulletList_multiline_with_empty_line_in_middle_keeps_empty_line_empty_and_round_trips()
    {
        var first = MarkdownToolbarEditor.ToggleBulletList("uno\n\ndue", 0, 8);

        first.Text.Should().Be("- uno\n\n- due");
        first.SelectionStart.Should().Be(2);
        first.SelectionLength.Should().Be(10);

        var second = MarkdownToolbarEditor.ToggleBulletList(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("uno\n\ndue");
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(8);
    }

    [Fact]
    public void ToggleBulletList_mixed_lines_adds_only_where_missing_then_removes_from_all()
    {
        var first = MarkdownToolbarEditor.ToggleBulletList("- uno\ndue", 0, 9);

        first.Text.Should().Be("- uno\n- due");
        first.SelectionStart.Should().Be(0);
        first.SelectionLength.Should().Be(11);

        var second = MarkdownToolbarEditor.ToggleBulletList(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("uno\ndue");
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(7);
    }

    [Fact]
    public void ToggleBulletList_selection_ending_right_after_newline_does_not_touch_next_line()
    {
        var result = MarkdownToolbarEditor.ToggleBulletList("uno\ndue", 0, 4);

        result.Text.Should().Be("- uno\ndue");
        result.SelectionStart.Should().Be(2);
        result.SelectionLength.Should().Be(4);
    }

    [Fact]
    public void ToggleBulletList_preserves_crlf_line_endings()
    {
        var first = MarkdownToolbarEditor.ToggleBulletList("uno\r\n\r\ndue", 0, 10);

        first.Text.Should().Be("- uno\r\n\r\n- due");
        first.SelectionStart.Should().Be(2);
        first.SelectionLength.Should().Be(12);

        var second = MarkdownToolbarEditor.ToggleBulletList(first.Text, first.SelectionStart, first.SelectionLength);

        second.Text.Should().Be("uno\r\n\r\ndue");
        second.SelectionStart.Should().Be(0);
        second.SelectionLength.Should().Be(10);
    }

    [Theory]
    [InlineData("", 0, 0, "#", 1)]
    [InlineData("giornata", 0, 0, "#giornata", 1)]
    [InlineData("oggi", 4, 0, "oggi #", 6)]
    [InlineData("oggi ", 5, 0, "oggi #", 6)]
    [InlineData("oggi\n", 5, 0, "oggi\n#", 6)]
    [InlineData("oggi\r\n", 6, 0, "oggi\r\n#", 7)]
    [InlineData("oggi\t", 5, 0, "oggi\t#", 6)]
    [InlineData("ab", 1, 0, "a #b", 3)]
    public void InsertHash_inserts_hash_with_leading_space_only_when_needed(
        string initial, int start, int length, string expectedText, int expectedCaret)
    {
        var result = MarkdownToolbarEditor.InsertHash(initial, start, length);

        result.Text.Should().Be(expectedText);
        result.SelectionStart.Should().Be(expectedCaret);
        result.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void InsertHash_replaces_selection_and_keeps_space_rule()
    {
        var afterWord = MarkdownToolbarEditor.InsertHash("oggimattina", 4, 7);
        afterWord.Text.Should().Be("oggi #");
        afterWord.SelectionStart.Should().Be(6);
        afterWord.SelectionLength.Should().Be(0);

        var afterSpace = MarkdownToolbarEditor.InsertHash("oggi mattina", 5, 7);
        afterSpace.Text.Should().Be("oggi #");
        afterSpace.SelectionStart.Should().Be(6);
        afterSpace.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void All_helpers_handle_null_text_and_clamp_out_of_range_selection()
    {
        MarkdownToolbarEditor.ToggleBold(null, -5, 99).Should().Be(new TextEditResult("****", 2, 0));
        MarkdownToolbarEditor.ToggleItalic(null, 10, -3).Should().Be(new TextEditResult("**", 1, 0));
        MarkdownToolbarEditor.ToggleHeading(null, -1, 5).Should().Be(new TextEditResult("# ", 2, 0));
        MarkdownToolbarEditor.ToggleBulletList(null, 4, 4).Should().Be(new TextEditResult("- ", 2, 0));
        MarkdownToolbarEditor.InsertHash(null, 8, 2).Should().Be(new TextEditResult("#", 1, 0));

        var clamped = MarkdownToolbarEditor.ToggleBold("ciao", 2, 99);
        clamped.Text.Should().Be("ci**ao**");
        clamped.SelectionStart.Should().Be(4);
        clamped.SelectionLength.Should().Be(2);
    }

    [Fact]
    public void Caret_landing_between_cr_and_lf_never_splits_newline()
    {
        var hashResult = MarkdownToolbarEditor.InsertHash("prima\r\nseconda", 6, 0);
        hashResult.Text.Should().Be("prima #\r\nseconda");
        hashResult.SelectionStart.Should().Be(7);
        hashResult.SelectionLength.Should().Be(0);

        var headingResult = MarkdownToolbarEditor.ToggleHeading("prima\r\nseconda", 6, 0);
        headingResult.Text.Should().Be("# prima\r\nseconda");
        headingResult.SelectionStart.Should().Be(7);
        headingResult.SelectionLength.Should().Be(0);
    }

    // ---- La barra del computer: una riga ha un segno solo, e un altro pulsante lo cambia invece di aggiungersi. ----

    [Theory]
    [InlineData("Lago", 1, "# Lago")]
    [InlineData("Lago", 2, "## Lago")]
    [InlineData("# Lago", 1, "Lago")]      // lo stesso pulsante lo toglie
    [InlineData("# Lago", 2, "## Lago")]   // l'altro lo cambia
    [InlineData("### Lago", 1, "# Lago")]
    [InlineData("- Lago", 1, "# Lago")]
    [InlineData("12. Lago", 2, "## Lago")]
    [InlineData("> Lago", 1, "# Lago")]
    public void A_heading_button_sets_its_level_or_takes_it_away(string line, int level, string expected)
    {
        var r = MarkdownToolbarEditor.ToggleHeadingLevel(line, line.Length, 0, level);

        r.Should().Be(new TextEditResult(expected, expected.Length, 0));
    }

    [Theory]
    [InlineData("pane", "1. pane")]
    [InlineData("1. pane", "pane")]
    [InlineData("7. pane", "pane")]
    [InlineData("- pane", "1. pane")]
    [InlineData("# pane", "1. pane")]
    public void The_numbered_list_numbers_a_line_or_frees_it(string line, string expected)
        => MarkdownToolbarEditor.ToggleNumberedList(line, line.Length, 0).Should().Be(new TextEditResult(expected, expected.Length, 0));

    [Fact]
    public void A_numbered_selection_counts_up_and_skips_the_empty_lines()
    {
        var on = MarkdownToolbarEditor.ToggleNumberedList("pane\n\n- frutta\nvino", 0, 20);
        on.Text.Should().Be("1. pane\n\n2. frutta\n3. vino");

        MarkdownToolbarEditor.ToggleNumberedList(on.Text, 0, on.Text.Length).Text.Should().Be("pane\n\nfrutta\nvino");
    }

    [Fact]
    public void A_numbered_line_goes_on_from_the_one_above()
        => MarkdownToolbarEditor.ToggleNumberedList("4. pane\nfrutta", 14, 0).Text.Should().Be("4. pane\n5. frutta");

    [Theory]
    [InlineData("da rifare", "> da rifare")]
    [InlineData("> da rifare", "da rifare")]
    [InlineData(">da rifare", "da rifare")]
    [InlineData("- da rifare", "> da rifare")]
    public void The_quote_button_quotes_a_line_or_frees_it(string line, string expected)
        => MarkdownToolbarEditor.ToggleQuote(line, line.Length, 0).Should().Be(new TextEditResult(expected, expected.Length, 0));

    [Theory]
    [InlineData("voce", "- voce")]
    [InlineData("- voce", "voce")]
    [InlineData("* voce", "voce")]          // anche «*» e «+» aprono un elenco
    [InlineData("1. voce", "- voce")]
    [InlineData("# voce", "- voce")]
    public void The_bullet_button_changes_the_mark_of_the_line(string line, string expected)
        => MarkdownToolbarEditor.ToggleBullets(line, line.Length, 0).Should().Be(new TextEditResult(expected, expected.Length, 0));

    [Fact]
    public void Changing_the_mark_keeps_the_caret_on_its_word_and_the_line_endings()
    {
        // Il cursore sta prima di «due» (14): dopo il cambio sta ancora lì.
        var r = MarkdownToolbarEditor.ToggleHeadingLevel("uno\r\n12. due tre\r\nfine", 9, 0, 2);

        r.Text.Should().Be("uno\r\n## due tre\r\nfine");
        r.SelectionStart.Should().Be(8);
        r.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void A_tag_at_the_start_of_a_line_is_not_a_heading_to_take_away()
        => MarkdownToolbarEditor.ToggleHeadingLevel("#lago", 5, 0, 1).Text.Should().Be("# #lago");

    [Fact]
    public void The_line_buttons_work_on_an_empty_page()
    {
        MarkdownToolbarEditor.ToggleHeadingLevel(null, 0, 0, 1).Should().Be(new TextEditResult("# ", 2, 0));
        MarkdownToolbarEditor.ToggleNumberedList("", 9, 9).Should().Be(new TextEditResult("1. ", 3, 0));
        MarkdownToolbarEditor.ToggleQuote(null, -1, -1).Should().Be(new TextEditResult("> ", 2, 0));
        MarkdownToolbarEditor.ToggleBullets("", 0, 0).Should().Be(new TextEditResult("- ", 2, 0));
    }
}
