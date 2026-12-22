using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using FluentAssertions;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.UI.Controls;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Controls;

/// <summary>Il diario come pagina: la misura del testo e l'interlinea le dice chi ospita l'editor, e la barra lavora sulla
/// selezione (spec §4.1, §7.5).</summary>
public class DiaryEditorPageTests
{
    private static (DiaryEditor Editor, TextEditor Inner, Window Window) Show(DiaryEditor control, double width = 700)
    {
        var window = new Window { Width = width, Height = 500, Content = control };
        window.Show();
        PrivateDbHost.Pump();
        return (control, control.GetLogicalDescendants().OfType<TextEditor>().Single(), window);
    }

    private static VisualLine Line(TextEditor editor, int number) =>
        editor.TextArea.TextView.GetOrConstructVisualLine(editor.Document.GetLineByNumber(number));

    private static double SizeAt(VisualLine line, int offset) =>
        line.Elements.First(e => e.RelativeTextOffset <= offset && offset < e.RelativeTextOffset + e.DocumentLength).TextRunProperties.FontRenderingEmSize;

    [AvaloniaTheory]
    [InlineData(16, 1.6)]
    [InlineData(18, 1.65)]
    public void The_text_is_as_big_and_as_airy_as_the_host_says(double size, double spacing)
    {
        var (_, inner, window) = Show(new DiaryEditor { FontSize = size, LineSpacing = spacing, Markdown = "uno\ndue\ntre" });

        SizeAt(Line(inner, 2), 0).Should().Be(size);
        (Line(inner, 2).VisualTop - Line(inner, 1).VisualTop).Should().BeApproximately(size * spacing, 0.1);
        window.Close();
    }

    [AvaloniaFact]
    public void Left_alone_it_writes_like_the_rest_of_the_window()
    {
        var (_, inner, window) = Show(new DiaryEditor { Markdown = "uno\ndue" });
        SizeAt(Line(inner, 2), 0).Should().Be(14, "FontSize.Body, come prima che la misura la dicesse l'ospite");
        window.Close();
    }

    [AvaloniaFact]
    public void The_size_can_change_while_writing_and_the_place_is_kept()
    {
        var (editor, inner, window) = Show(new DiaryEditor { FontSize = 16, LineSpacing = 1.6, Markdown = "uno\ndue\ntre" });
        inner.Select(4, 3);

        editor.FontSize = 18;
        editor.LineSpacing = 1.65;
        PrivateDbHost.Pump();

        SizeAt(Line(inner, 3), 0).Should().Be(18);
        (Line(inner, 3).VisualTop - Line(inner, 2).VisualTop).Should().BeApproximately(18 * 1.65, 0.1);
        (inner.SelectionStart, inner.SelectionLength).Should().Be((4, 3));
        window.Close();
    }

    /// <summary>26 px su un testo da 18 nel disegno: i titoli crescono col testo, non restano quelli della colonna.</summary>
    [AvaloniaTheory]
    [InlineData(14)]
    [InlineData(18)]
    public void Headings_are_in_proportion_to_the_text(double size)
    {
        var (_, inner, window) = Show(new DiaryEditor { FontSize = size, Markdown = "# Uno\n## Due\n### Tre\nquattro" });

        var sizes = Enumerable.Range(1, 4).Select(n => SizeAt(Line(inner, n), inner.Document.GetLineByNumber(n).Length - 1)).ToList();
        sizes.Should().BeInDescendingOrder().And.OnlyHaveUniqueItems();
        sizes[0].Should().BeApproximately(size * 26 / 18, 0.6);
        sizes[3].Should().Be(size);
        window.Close();
    }

    [AvaloniaFact]
    public void A_tag_takes_the_colour_of_the_habit_that_hosts_the_diary()
    {
        var control = new DiaryEditor { Markdown = "in riva al #lago\n" };
        var violet = new SolidColorBrush(Color.Parse("#A352A8"));
        control.Resources["Brush.HabitText"] = violet;
        var (_, inner, window) = Show(control);

        Line(inner, 1).Elements.Single(e => e.RelativeTextOffset == 11).TextRunProperties.ForegroundBrush
            .Should().BeAssignableTo<ISolidColorBrush>().Which.Color.Should().Be(violet.Color);
        window.Close();
    }

    // ---- La barra ----

    [AvaloniaFact]
    public void A_command_works_on_the_selection_and_keeps_it()
    {
        var (editor, inner, window) = Show(new DiaryEditor { Markdown = "acqua fredda" });
        inner.Select(6, 6);

        editor.Apply(MarkdownToolbarEditor.ToggleBold);
        editor.Markdown.Should().Be("acqua **fredda**");
        inner.SelectedText.Should().Be("fredda");

        editor.Apply(MarkdownToolbarEditor.ToggleBold);
        editor.Markdown.Should().Be("acqua fredda", "il secondo tocco toglie il grassetto");
        inner.SelectedText.Should().Be("fredda");
        window.Close();
    }

    [AvaloniaFact]
    public void A_command_touches_only_what_it_changes_and_goes_away_with_one_undo()
    {
        var (editor, inner, window) = Show(new DiaryEditor { Markdown = "uno\ndue\ntre" });
        editor.CaretOffset = 5;
        var changes = new List<(int Offset, int Removed, string Inserted)>();
        inner.Document.Changed += (_, e) => changes.Add((e.Offset, e.RemovalLength, e.InsertedText.Text));

        editor.Apply(MarkdownToolbarEditor.ToggleBullets);

        editor.Markdown.Should().Be("uno\n- due\ntre");
        editor.CaretOffset.Should().Be(7, "il cursore resta sulla stessa lettera");
        changes.Should().Equal([(4, 0, "- ")], "riscrivere tutto il testo farebbe saltare la pagina");
        inner.Undo();
        editor.Markdown.Should().Be("uno\ndue\ntre");
        window.Close();
    }

    [AvaloniaFact]
    public void A_command_does_nothing_on_a_text_to_read()
    {
        var (editor, _, window) = Show(new DiaryEditor { Markdown = "uno", IsReadOnly = true });
        editor.Apply(MarkdownToolbarEditor.ToggleBullets);
        editor.Markdown.Should().Be("uno");
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.B, "**ciao**")]
    [InlineData(PhysicalKey.I, "*ciao*")]
    public void The_shortcut_takes_back_what_it_gave(PhysicalKey key, string marked)
    {
        var (editor, inner, window) = Show(new DiaryEditor { Markdown = "ciao" });
        inner.TextArea.Focus();
        inner.Select(0, 4);

        window.KeyPressQwerty(key, RawInputModifiers.Control);
        editor.Markdown.Should().Be(marked);
        window.KeyPressQwerty(key, RawInputModifiers.Control);
        editor.Markdown.Should().Be("ciao");
        window.Close();
    }

    // ---- Il segnaposto ----

    [AvaloniaFact]
    public void An_empty_page_says_where_to_write_exactly_where_the_text_will_go()
    {
        var (editor, inner, window) = Show(new DiaryEditor { FontSize = 18, LineSpacing = 1.65, Placeholder = "Scrivi…" });
        var hint = editor.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Scrivi…");
        hint.IsEffectivelyVisible.Should().BeTrue();
        var place = hint.TranslatePoint(default, editor)!.Value;
        var caret = editor.CaretBounds()!.Value;
        place.X.Should().BeApproximately(caret.X, 0.6);
        place.Y.Should().BeApproximately(caret.Y, 0.6);
        hint.Bounds.Height.Should().BeApproximately(18 * 1.65, 0.6);

        inner.TextArea.Focus();
        window.KeyTextInput("c");
        PrivateDbHost.Pump();
        hint.IsVisible.Should().BeFalse();

        editor.Markdown = "";
        PrivateDbHost.Pump();
        hint.IsVisible.Should().BeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public void A_text_to_read_has_no_placeholder()
    {
        var (editor, _, window) = Show(new DiaryEditor { Placeholder = "Scrivi…", IsReadOnly = true });
        editor.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == "Scrivi…" && t.IsEffectivelyVisible).Should().BeEmpty();
        window.Close();
    }

    // ---- Citazioni ----

    private const string Long = "da rifare con calma, magari in settembre, quando non c'è nessuno e l'acqua è ancora tiepida fino a sera";

    /// <summary>La prima riga, quella a capo e il resto della pagina cominciano allo stesso punto: la barra sta nel margine.</summary>
    [AvaloniaFact]
    public void The_bar_of_a_quote_stands_in_the_margin_and_the_text_keeps_its_line()
    {
        var (editor, inner, window) = Show(new DiaryEditor { FontSize = 18, LineSpacing = 1.65, IsReadOnly = true, Markdown = "> " + Long }, width: 420);
        var quote = Line(inner, 1);
        quote.TextLines.Should().HaveCountGreaterThan(1);
        quote.GetTextLineVisualXPosition(quote.TextLines[0], quote.Elements[1].VisualColumn).Should().Be(0, "del segno non resta spazio");
        DiaryQuoteBars.Of(inner.TextArea.TextView, caretLine: -1).Single().Right.Should().BeLessThan(-3);

        // Fuori dal testo ma dentro l'editor: se fosse tagliata non se ne vedrebbe niente.
        var muted = ((ISolidColorBrush)editor.FindResource(editor.ActualThemeVariant, "Brush.TextMuted")!).Color;
        editor.Markdown = "> i";
        PrivateDbHost.Pump();
        Pixels.Of(window, editor).Count(muted).Should().BeGreaterThan(60);
        editor.Markdown = "i";
        PrivateDbHost.Pump();
        Pixels.Of(window, editor).Count(muted).Should().BeLessThan(20);
        window.Close();
    }

    /// <summary>Una citazione è alta come il testo: la barra non allarga più la sua prima riga.</summary>
    [AvaloniaFact]
    public void A_quote_has_the_same_airy_lines_as_the_rest()
    {
        var (_, inner, window) = Show(new DiaryEditor { FontSize = 18, LineSpacing = 1.65, IsReadOnly = true, Markdown = "> " + Long + "\ndopo" }, width: 420);
        var quote = Line(inner, 1);

        (quote.Height / quote.TextLines.Count).Should().BeApproximately(18 * 1.65, 0.1);
        (Line(inner, 2).VisualTop - quote.VisualTop).Should().BeApproximately(quote.TextLines.Count * 18 * 1.65, 0.1);
        window.Close();
    }

    /// <summary>La barra accompagna tutta la citazione, anche quella che va a capo o su più righe; un paragrafo in mezzo la
    /// interrompe, e la riga su cui si scrive resta grezza.</summary>
    [AvaloniaFact]
    public void The_bar_of_a_quote_is_as_tall_as_the_quote()
    {
        var (_, inner, window) = Show(new DiaryEditor { FontSize = 18, LineSpacing = 1.65, Markdown = "> " + Long + "\n> e poi basta\nun paragrafo\n> un'altra" }, width: 420);
        var view = inner.TextArea.TextView;
        view.EnsureVisualLines();

        var bars = DiaryQuoteBars.Of(view, caretLine: -1);
        bars.Should().HaveCount(2);
        bars[0].Top.Should().BeApproximately(Line(inner, 1).VisualTop, 0.1);
        bars[0].Bottom.Should().BeApproximately(Line(inner, 3).VisualTop, 0.1, "due righe di seguito sono una citazione sola");
        bars[0].Width.Should().Be(3);
        bars[1].Top.Should().BeApproximately(Line(inner, 4).VisualTop, 0.1);

        DiaryQuoteBars.Of(view, caretLine: 2)[0].Bottom.Should().BeApproximately(Line(inner, 2).VisualTop, 0.1);
        window.Close();
    }
}
