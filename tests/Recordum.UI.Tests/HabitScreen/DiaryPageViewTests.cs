using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Text;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.UI.Controls;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.Head;
using Recordum.UI.Views.HabitScreen.Journal;
using Xunit;

namespace Recordum.UI.Tests.HabitScreen;

/// <summary>Il diario nelle sue tre misure (spec §7.5): nella colonna, a tutta finestra, a schermo intero.</summary>
public sealed class DiaryPageViewTests : IDisposable
{
    private readonly List<Window> _windows = [];
    private readonly IDisposable _culture = TestCulture.Pin();
    public void Dispose()
    {
        foreach (var w in _windows) w.Close();
        _culture.Dispose();
    }

    private static readonly Picker Dialog = new();
    private static readonly PrivateDbHost Host = new("recordum-ui-diary-page", s => s.AddSingleton<IOpenFileDialog>(Dialog));
    private static readonly DateOnly Today = new(2026, 3, 15);

    private sealed class Picker : IOpenFileDialog
    {
        public string[] Paths { get; set; } = [];
        public Task<string?> PromptAsync(string filter) => Task.FromResult(Paths.FirstOrDefault());
        public Task<string[]> PromptMultipleAsync(string filter) => Task.FromResult(Paths);
    }

    private static T Svc<T>(IServiceScope scope) where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

    private static async Task<Guid> DiaryAsync(string name, params string[] entries)
    {
        using var scope = Host.Provider.CreateScope();
        // La preferenza della barra è dell'app: un test che la spegne non deve decidere per gli altri.
        await Svc<IAppSettingService>(scope).SetAsync("ui.diary_bar", "shown");
        var id = await Svc<IHabitNodeService>(scope).CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit, HabitType = HabitType.Journal, Name = name, Color = "#A352A8",
        });
        foreach (var text in entries) await Svc<IDiaryService>(scope).SaveEntryAsync(id, Today, new DiaryEntryDraft(text, [], []));
        return id;
    }

    private async Task<(HabitScreenViewModel Vm, HabitScreenView View, Window Window)> OpenAsync(
        Guid id, DiarySize size = DiarySize.Column, double width = 1280, double height = 800, ThemeVariant? variant = null)
    {
        Dialog.Paths = [];
        var vm = Host.Provider.CreateScope().ServiceProvider.GetRequiredService<HabitScreenViewModel>();
        await vm.LoadAsync(id);
        vm.IsDiarioOpen = true;
        vm.IsCronologiaOpen = false;
        var view = new HabitScreenView { DataContext = vm };
        var w = new Window { Width = width, Height = height, Content = view, RequestedThemeVariant = variant ?? ThemeVariant.Light };
        _windows.Add(w);
        w.Show();
        PrivateDbHost.Pump();
        if (size == DiarySize.Window) vm.ToggleFocusCommand.Execute(HabitColumn.Diario);
        if (size == DiarySize.FullScreen) vm.ToggleFullScreenCommand.Execute(null);
        PrivateDbHost.Pump();
        vm.DiarySize.Should().Be(size);
        return (vm, view, w);
    }

    private static T Named<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
    private static bool Seen(Visual root, string name) => root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);
    private static DiaryEditor Composer(Visual view) => view.GetVisualDescendants().OfType<DiaryEditor>().Single(e => !e.IsReadOnly);
    private static TextEditor Inner(DiaryEditor editor) => editor.GetLogicalDescendants().OfType<TextEditor>().Single();

    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 150 && !done(); i++) { await Task.Delay(20); PrivateDbHost.Pump(); }
        PrivateDbHost.Pump();
        done().Should().BeTrue("la condizione doveva avverarsi");
    }

    private static void ClickAt(Window w, Control c)
    {
        c.IsEffectivelyVisible.Should().BeTrue($"{c.Name} si deve vedere per cliccarlo");
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        PrivateDbHost.Pump();
    }

    private static void Write(Window w, Visual view, string text)
    {
        Inner(Composer(view)).TextArea.Focus();
        w.KeyTextInput(text);
        PrivateDbHost.Pump();
    }

    /// <summary>La distanza fra due righe, sullo schermo.</summary>
    private static double LinePitch(DiaryEditor editor)
    {
        var view = Inner(editor).TextArea.TextView;
        view.EnsureVisualLines();
        return view.VisualLines[1].VisualTop - view.VisualLines[0].VisualTop;
    }

    private static Rect On(Visual view, Control c) => new(c.TranslatePoint(default, view)!.Value, c.Bounds.Size);

    // ---- Le tre misure ----

    [AvaloniaTheory]
    [InlineData(DiarySize.Column, 16, 25.6)]
    [InlineData(DiarySize.Window, 18, 29.7)]
    [InlineData(DiarySize.FullScreen, 18, 29.7)]
    public async Task The_text_has_the_size_of_the_place(DiarySize size, double px, double pitch)
    {
        var (vm, view, _) = await OpenAsync(await DiaryAsync($"Misura {size}"), size);
        vm.JournalQuickEntry!.ActiveText = "uno\ndue";
        PrivateDbHost.Pump();

        Composer(view).FontSize.Should().Be(px);
        LinePitch(Composer(view)).Should().BeApproximately(pitch, 0.1);
    }

    /// <summary>«Testo centrato su ~70 caratteri a qualunque larghezza»: una finestra larga dà aria, non righe infinite.</summary>
    [AvaloniaTheory]
    [InlineData(DiarySize.Window, 828)]
    [InlineData(DiarySize.Window, 1280)]
    [InlineData(DiarySize.Window, 2500)]
    [InlineData(DiarySize.FullScreen, 1920)]
    public async Task The_line_is_never_longer_than_640_and_sits_in_the_middle(DiarySize size, double width)
    {
        var (_, view, _) = await OpenAsync(await DiaryAsync($"Riga {size} {width}"), size, width);

        var text = Inner(Composer(view)).TextArea.TextView;
        var box = On(view, text);
        box.Width.Should().BeInRange(600, 640);
        box.Center.X.Should().BeApproximately(width / 2, 1);
    }

    [AvaloniaFact]
    public async Task In_the_column_everything_is_where_it_was()
    {
        var (_, view, _) = await OpenAsync(await DiaryAsync("Colonna"));

        view.GetVisualDescendants().OfType<HabitHeadView>().Single().IsEffectivelyVisible.Should().BeTrue();
        foreach (var name in new[] { "DiarioFocusButton", "DiarioCloseButton", "InsertImageButton", "SaveButton", "ActiveTagsView", "EntriesList" })
            Seen(view, name).Should().BeTrue($"{name} sta nella colonna");
        foreach (var name in new[] { "PageHead", "Bar", "Foot", "ExitFocusButton" })
            Seen(view, name).Should().BeFalse($"{name} è della pagina");
    }

    [AvaloniaFact]
    public async Task Across_the_window_the_page_has_its_own_head_and_nothing_twice()
    {
        var (_, view, _) = await OpenAsync(await DiaryAsync("Diario della sera"), DiarySize.Window);

        Named<TextBlock>(view, "PageTitle").Text.Should().Be("Diario della sera");
        Named<TextBlock>(view, "PageDay").Text.Should().Be("domenica 15 marzo");
        foreach (var name in new[] { "PageHead", "Bar", "Foot", "PageSaveButton", "ActiveTagsView", "EntriesList" })
            Seen(view, name).Should().BeTrue($"{name} sta nella pagina");
        view.GetVisualDescendants().OfType<HabitHeadView>().Single().IsEffectivelyVisible.Should().BeFalse("il nome si legge una volta sola");
        foreach (var name in new[] { "DiarioFocusButton", "DiarioCloseButton", "ExitFocusButton", "InsertImageButton", "SaveButton" })
            Seen(view, name).Should().BeFalse($"{name} è della colonna");
        Named<TextBlock>(view, "HintText").Text.Should().Be("Esc per tornare alla colonna");
        view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && Equals(b.Content, "Salva")).Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task On_the_whole_screen_there_is_only_the_text()
    {
        var (vm, view, _) = await OpenAsync(await DiaryAsync("Schermo", "una voce di oggi"), DiarySize.FullScreen);
        vm.JournalQuickEntry!.ActiveText = "una riga sola";
        PrivateDbHost.Pump();

        foreach (var name in new[] { "PageHead", "Bar", "ActiveTagsView", "EntriesList", "SaveButton", "InsertImageButton", "ColorBar" })
            Seen(view, name).Should().BeFalse($"{name} non è il testo");
        Named<TextBlock>(view, "WordsText").Text.Should().Be("3 parole");
        Named<TextBlock>(view, "HintText").Text.Should().StartWith("Esc per uscire").And.Contain("Ctrl+Maiusc+B");
        Seen(view, "Foot").Should().BeTrue();
    }

    /// <summary>Un solo editor nelle tre misure: chi allarga la pagina mentre scrive resta dov'era, con l'annulla di prima.</summary>
    [AvaloniaFact]
    public async Task Growing_and_shrinking_keeps_the_cursor_and_the_undo()
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Stesso editor"));
        Write(w, view, "Siamo partiti presto");
        var editor = Composer(view);
        var inner = Inner(editor);
        inner.Select(6, 7);

        foreach (var _ in new[] { DiarySize.Window, DiarySize.FullScreen })
        {
            vm.ToggleFullScreenCommand.Execute(null);
            PrivateDbHost.Pump();
            Composer(view).Should().BeSameAs(editor);
            inner.SelectedText.Should().Be("partiti");
            inner.TextArea.IsFocused.Should().BeTrue("si continua a scrivere senza ricliccare");
        }
        inner.Undo();
        editor.Markdown.Should().BeEmpty();
    }

    /// <summary>A metà di un testo lungo: cambiando misura le righe vanno a capo altrove, ma quella su cui si scrive resta davanti.</summary>
    [AvaloniaFact]
    public async Task The_line_being_written_stays_in_sight_at_every_size()
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Testo lungo"), width: 900, height: 640);
        var text = string.Join('\n', Enumerable.Range(1, 120).Select(i => $"Riga {i}: una giornata lunga e piena, come le altre di questa settimana di marzo."));
        vm.JournalQuickEntry!.ActiveText = text;
        Inner(Composer(view)).TextArea.Focus();
        Composer(view).CaretOffset = text.IndexOf("Riga 60:", StringComparison.Ordinal);
        PrivateDbHost.Pump();

        foreach (var step in new Action[] { () => vm.ToggleFocusCommand.Execute(HabitColumn.Diario), () => vm.ToggleFullScreenCommand.Execute(null), vm.StepBack, vm.StepBack })
        {
            step();
            PrivateDbHost.Pump();
            PrivateDbHost.Pump();
            var scroll = Named<ScrollViewer>(view, "Scroll");
            var caret = Composer(view).TranslatePoint(Composer(view).CaretBounds()!.Value.Center, scroll)!.Value;
            caret.Y.Should().BeInRange(0, scroll.Viewport.Height, $"{vm.DiarySize}");
        }
        vm.DiarySize.Should().Be(DiarySize.Column);
    }

    [AvaloniaFact]
    public async Task Making_it_bigger_puts_the_cursor_in_the_page()
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Allargare"));
        Inner(Composer(view)).TextArea.IsFocused.Should().BeFalse();

        ClickAt(w, Named<Button>(view, "DiarioFocusButton"));

        vm.DiarySize.Should().Be(DiarySize.Window);
        Inner(Composer(view)).TextArea.IsFocused.Should().BeTrue();
    }

    /// <summary>Anche in fondo, e anche nel bianco ai lati della riga.</summary>
    [AvaloniaTheory]
    [InlineData(DiarySize.Window, 0.5, 0.75)]
    [InlineData(DiarySize.FullScreen, 0.5, 0.95)]
    [InlineData(DiarySize.FullScreen, 0.05, 0.5)]
    public async Task An_empty_page_can_be_clicked_anywhere_to_write(DiarySize size, double across, double down)
    {
        var (_, view, w) = await OpenAsync(await DiaryAsync($"Pagina bianca {size} {across}"), size, height: 1100);
        w.FocusManager!.Focus(null);
        var page = On(view, Named<ScrollViewer>(view, "Scroll"));
        var at = new Point(page.X + page.Width * across, page.Y + page.Height * down);

        w.MouseDown(at, MouseButton.Left);
        w.MouseUp(at, MouseButton.Left);
        PrivateDbHost.Pump();

        Inner(Composer(view)).TextArea.IsFocused.Should().BeTrue();
        Named<ScrollViewer>(view, "Scroll").Extent.Height.Should().BeLessThanOrEqualTo(page.Height + 0.5, "una pagina vuota non scorre");
    }

    // ---- Testa, barra, piede ----

    [AvaloniaFact]
    public async Task The_buttons_of_the_head_do_what_their_keys_do()
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Testa"), DiarySize.Window);
        Write(w, view, "ciao");

        ClickAt(w, Named<ToggleButton>(view, "BarToggle"));
        Seen(view, "Bar").Should().BeFalse();
        Named<ToggleButton>(view, "BarToggle").IsChecked.Should().BeFalse();
        ClickAt(w, Named<ToggleButton>(view, "BarToggle"));
        Seen(view, "Bar").Should().BeTrue();

        ClickAt(w, Named<Button>(view, "FullScreenButton"));
        vm.DiarySize.Should().Be(DiarySize.FullScreen);
        vm.StepBack();
        PrivateDbHost.Pump();

        ClickAt(w, Named<Button>(view, "ToColumnButton"));
        vm.DiarySize.Should().Be(DiarySize.Column);
        Inner(Composer(view)).TextArea.IsFocused.Should().BeTrue("i pulsanti della testa non tolgono il cursore dal testo");
        vm.JournalQuickEntry!.ActiveText.Should().Be("ciao");
    }

    [AvaloniaTheory]
    [InlineData("HeadingButton", "# lago")]
    [InlineData("SmallHeadingButton", "## lago")]
    [InlineData("BoldButton", "**lago**")]
    [InlineData("ItalicButton", "*lago*")]
    [InlineData("BulletsButton", "- lago")]
    [InlineData("NumberedButton", "1. lago")]
    [InlineData("QuoteButton", "> lago")]
    public async Task Each_button_of_the_bar_writes_its_mark_and_takes_it_back(string button, string marked)
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync($"Barra {button}"), DiarySize.Window);
        Write(w, view, "lago");
        Inner(Composer(view)).SelectAll();
        var b = Named<Button>(view, button);
        (ToolTip.GetTip(b) as string).Should().NotBeNullOrWhiteSpace();

        ClickAt(w, b);
        vm.JournalQuickEntry!.ActiveText.Should().Be(marked);
        Inner(Composer(view)).TextArea.IsFocused.Should().BeTrue();

        ClickAt(w, b);
        vm.JournalQuickEntry.ActiveText.Should().Be("lago");
    }

    [AvaloniaFact]
    public async Task The_hash_of_the_bar_opens_the_menu_of_the_tags()
    {
        using (var scope = Host.Provider.CreateScope()) await Svc<ITagService>(scope).CreateAsync(new Tag { Name = "lago" });
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Cancelletto"), DiarySize.Window);
        Write(w, view, "in riva al");

        ClickAt(w, Named<Button>(view, "TagButton"));

        vm.JournalQuickEntry!.ActiveText.Should().Be("in riva al #");
        view.GetVisualDescendants().OfType<Popup>().Concat(view.GetLogicalDescendants().OfType<Popup>()).First(p => p.Name == "TagMenu").IsOpen.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task The_image_of_the_bar_goes_where_the_cursor_is()
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Immagine"), DiarySize.Window);
        Write(w, view, "prima");
        var png = JournalFixtures.WritePng(160, 120);
        try
        {
            Dialog.Paths = [png];
            ClickAt(w, Named<Button>(view, "ImageButton"));
            await WaitAsync(() => vm.JournalQuickEntry!.PendingPhotos.Count == 1 && vm.JournalQuickEntry.ActiveText.Contains("photo:", StringComparison.Ordinal));
        }
        finally { File.Delete(png); }
        vm.JournalQuickEntry!.ActiveText.Should().StartWith("prima\n![");
    }

    [AvaloniaFact]
    public async Task The_foot_counts_the_words_and_the_head_says_when_the_draft_is_safe()
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Parole"), DiarySize.Window);
        Named<TextBlock>(view, "WordsText").IsVisible.Should().BeFalse("una pagina vuota non ha un numero da dire");
        Named<TextBlock>(view, "PageDraftText").Opacity.Should().Be(0);

        Write(w, view, "Una giornata al lago");

        Named<TextBlock>(view, "WordsText").Text.Should().Be("4 parole");
        await WaitAsync(() => vm.JournalQuickEntry!.DraftStatus == JournalDraftStatus.Saved && Named<TextBlock>(view, "PageDraftText").Opacity > 0.99);
        Named<TextBlock>(view, "PageDraftText").Text.Should().Be("bozza salvata");
    }

    [AvaloniaFact]
    public async Task In_the_column_the_words_and_the_draft_are_beside_the_buttons()
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Parole in colonna"));
        Write(w, view, "Una giornata al lago");
        await WaitAsync(() => vm.JournalQuickEntry!.DraftStatus == JournalDraftStatus.Saved);

        var words = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == "4 parole");
        var save = Named<Button>(view, "SaveButton");
        On(view, words).Center.Y.Should().BeApproximately(On(view, save).Center.Y, 3);
        view.GetVisualDescendants().OfType<TextBlock>().Should().ContainSingle(t => t.IsEffectivelyVisible && t.Text == "bozza salvata");
    }

    // ---- Schermo intero: la barra torna quando la si cerca ----

    [AvaloniaFact]
    public async Task The_mouse_at_the_top_brings_head_and_bar_and_the_text_does_not_move()
    {
        var (_, view, w) = await OpenAsync(await DiaryAsync("In alto"), DiarySize.FullScreen);
        Write(w, view, "una riga");
        var before = On(view, Composer(view));

        w.MouseMove(new Point(640, 400));
        PrivateDbHost.Pump();
        Seen(view, "Bar").Should().BeFalse();

        w.MouseMove(new Point(640, 2));
        PrivateDbHost.Pump();
        Seen(view, "Bar").Should().BeTrue();
        Seen(view, "PageHead").Should().BeTrue();
        On(view, Composer(view)).Should().Be(before, "compare sopra la pagina, non la spinge");

        w.MouseMove(new Point(640, 60));
        PrivateDbHost.Pump();
        Seen(view, "Bar").Should().BeTrue("si deve poter raggiungere");

        w.MouseMove(new Point(640, 400));
        PrivateDbHost.Pump();
        Seen(view, "Bar").Should().BeFalse("tornati al testo, se ne va");
    }

    [AvaloniaFact]
    public async Task Asked_for_with_the_keyboard_the_bar_stays_and_does_not_cover_the_text()
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Richiamata"), DiarySize.FullScreen);
        Write(w, view, "una riga");

        vm.ToggleDiaryBarCommand.Execute(null);
        PrivateDbHost.Pump();
        w.MouseMove(new Point(640, 500));
        PrivateDbHost.Pump();

        Seen(view, "Bar").Should().BeTrue();
        On(view, Composer(view)).Top.Should().BeGreaterThanOrEqualTo(On(view, Named<DiaryToolbar>(view, "Bar")).Bottom);
    }

    // ---- Salva ----

    [AvaloniaFact]
    public async Task Ctrl_Enter_saves_and_the_entry_can_be_read_without_scrolling()
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Salvare"), DiarySize.FullScreen);
        Write(w, view, "Una giornata al lago");

        w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        await WaitAsync(() => vm.JournalQuickEntry!.Entries.Count == 1);

        vm.DiarySize.Should().Be(DiarySize.Window, "a schermo intero la voce salvata non si vedrebbe");
        Composer(view).Markdown.Should().BeEmpty();
        var entry = view.GetVisualDescendants().OfType<DiaryEditor>().Single(e => e.IsReadOnly);
        entry.Markdown.Should().Be("Una giornata al lago");
        entry.FontSize.Should().Be(18, "si rilegge come si è scritto");
        On(view, entry).Bottom.Should().BeLessThan(On(view, Named<Control>(view, "Foot")).Top);
    }

    [AvaloniaFact]
    public async Task A_save_refused_says_why_where_it_can_be_seen()
    {
        var (_, view, w) = await OpenAsync(await DiaryAsync("Vuota"), DiarySize.Window);

        ClickAt(w, Named<Button>(view, "PageSaveButton"));
        await WaitAsync(() => Seen(view, "PageErrorText"));

        Named<TextBlock>(view, "PageErrorText").Text.Should().Be("Scrivi qualcosa o aggiungi una foto.");
        Seen(view, "ErrorText").Should().BeFalse("una volta sola");
    }

    [AvaloniaFact]
    public async Task An_entry_being_edited_says_so_on_the_whole_screen_too()
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync("Modifica", "Cena con Anna"), DiarySize.Window);
        await vm.JournalQuickEntry!.BeginEditCommand.ExecuteAsync(vm.JournalQuickEntry.Entries.Single());
        vm.ToggleFullScreenCommand.Execute(null);
        PrivateDbHost.Pump();

        Seen(view, "EditingStrip").Should().BeTrue();
        ClickAt(w, Named<Button>(view, "CancelEditButton"));
        vm.JournalQuickEntry.EditingEntry.Should().BeNull();
    }

    /// <summary>«Modifica» in fondo a una giornata piena: il testo va nell'editor, lassù, col cursore dove finisce e in vista.</summary>
    [AvaloniaTheory]
    [InlineData(DiarySize.Column)]
    [InlineData(DiarySize.Window)]
    public async Task Edit_puts_the_cursor_where_the_entry_ends_and_shows_it(DiarySize size)
    {
        var entries = Enumerable.Range(1, 6).Select(i => $"Voce {i}" + string.Concat(Enumerable.Repeat("\nuna riga in più", 6))).ToArray();
        var (vm, view, w) = await OpenAsync(await DiaryAsync($"Modifica lontana {size}", entries), size, 900, 640);
        var scroll = Named<ScrollViewer>(view, "Scroll");
        scroll.ScrollToEnd();
        PrivateDbHost.Pump();
        scroll.Offset.Y.Should().BeGreaterThan(400);
        var edit = view.GetVisualDescendants().OfType<Button>().Last(b => b.IsEffectivelyVisible && Equals(b.Content, "Modifica"));

        ClickAt(w, edit);
        await WaitAsync(() => vm.JournalQuickEntry!.EditingEntry is not null);

        var editor = Composer(view);
        editor.Markdown.Should().EndWith("una riga in più");
        Inner(editor).TextArea.IsFocused.Should().BeTrue();
        editor.CaretOffset.Should().Be(editor.Markdown.Length);
        var caret = editor.TranslatePoint(editor.CaretBounds()!.Value.BottomLeft, scroll)!.Value;
        caret.Y.Should().BeInRange(0, scroll.Viewport.Height);
        On(view, Named<Control>(view, "EditingStrip")).Bottom.Should().BeGreaterThan(0);
    }

    /// <summary>La bozza di ieri sera si continua da dove finiva, non da davanti; e aprire la scheda non ruba il fuoco.</summary>
    [AvaloniaFact]
    public async Task A_draft_that_comes_back_is_continued_from_its_end()
    {
        var id = await DiaryAsync("Bozza");
        var (first, view, w) = await OpenAsync(id);
        Write(w, view, "Siamo partiti presto");
        await first.JournalQuickEntry!.FlushDraftAsync();
        w.Close();

        var (vm, again, window) = await OpenAsync(id);
        Composer(again).Markdown.Should().Be("Siamo partiti presto");
        Inner(Composer(again)).TextArea.IsFocused.Should().BeFalse();

        vm.OpenDiaryPage();
        PrivateDbHost.Pump();
        window.KeyTextInput(", col buio.");
        PrivateDbHost.Pump();
        Composer(again).Markdown.Should().Be("Siamo partiti presto, col buio.");
    }

    // ---- «Scrivi la voce di oggi» ----

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Asking_to_write_puts_the_cursor_in_the_editor_even_with_the_column_already_open(bool open)
    {
        var (vm, view, w) = await OpenAsync(await DiaryAsync($"Scrivere {open}"));
        vm.IsDiarioOpen = open;
        PrivateDbHost.Pump();

        ClickAt(w, Named<Button>(view, "PrimaryButton"));

        Inner(Composer(view)).TextArea.IsFocused.Should().BeTrue();
    }

    /// <summary>La richiesta può arrivare prima della vista (la scheda si apre adesso) o prima che la vista cambi abitudine.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Asked_for_before_the_editor_exists_the_cursor_waits_for_it(bool viewFirst)
    {
        var id = await DiaryAsync($"Prima {viewFirst}");
        var vm = Host.Provider.CreateScope().ServiceProvider.GetRequiredService<HabitScreenViewModel>();
        await vm.LoadAsync(id);
        var view = new HabitScreenView();
        var w = new Window { Width = 1280, Height = 800 };
        _windows.Add(w);
        w.Show();
        if (viewFirst) w.Content = view;
        PrivateDbHost.Pump();

        vm.OpenDiaryPage();
        view.DataContext = vm;
        w.Content = view;
        PrivateDbHost.Pump();

        Inner(Composer(view)).TextArea.IsFocused.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task The_page_opened_from_the_rail_is_ready_to_write()
    {
        var (vm, view, _) = await OpenAsync(await DiaryAsync("Dalla barra"));
        vm.IsDiarioOpen = false;
        PrivateDbHost.Pump();

        vm.OpenDiaryPage();
        PrivateDbHost.Pump();

        vm.DiarySize.Should().Be(DiarySize.Window);
        Inner(Composer(view)).TextArea.IsFocused.Should().BeTrue();
    }

    // ---- Per l'occhio ----

    [AvaloniaTheory]
    [InlineData(DiarySize.Column, "Light")]
    [InlineData(DiarySize.Column, "Dark")]
    [InlineData(DiarySize.Window, "Light")]
    [InlineData(DiarySize.Window, "Dark")]
    [InlineData(DiarySize.FullScreen, "Light")]
    [InlineData(DiarySize.FullScreen, "Dark")]
    public async Task The_page_for_the_eye(DiarySize size, string variant)
    {
        var id = await DiaryAsync("Diario della sera", "Pranzo da Anna: **farro** e pomodori. #amici");
        var (vm, view, w) = await OpenAsync(id, size, size == DiarySize.Column ? 760 : 1228, 800, variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        var png = JournalFixtures.WritePng(260, 150);
        try
        {
            Dialog.Paths = [png];
            Write(w, view, "# Una giornata al lago");
            var editor = Composer(view);
            var before = editor.Markdown + "\nSiamo partiti presto. L'acqua era **fredda**, il sole *caldo*, e per la prima volta da settimane non ho guardato il telefono fino a sera. #lago\n";
            editor.ReplaceText(before, before.Length);
            var r = await vm.JournalQuickEntry!.InsertPhotosAsync(editor.Markdown, editor.CaretOffset, CancellationToken.None);
            var text = r!.Value.Text + "- pane\n- frutta\n> Da rifare con calma, magari in settembre quando non c'è nessuno e l'acqua è ancora tiepida.\nDomani vorrei tornarci da solo";
            editor.ReplaceText(text, text.Length);
        }
        finally { File.Delete(png); }
        await WaitAsync(() => vm.JournalQuickEntry!.DraftStatus == JournalDraftStatus.Saved
            && Composer(view).GetVisualDescendants().OfType<Image>().Any(i => i.Source != null && i.Bounds.Width > 0));
        await Task.Delay(700);   // «bozza salvata» compare con calma
        PrivateDbHost.Pump();

        ScreenshotProbeTests.Capture(w, $"diary-page-{size}-{variant}".ToLowerInvariant());
        Composer(view).Bounds.Height.Should().BeGreaterThan(200);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task The_empty_page_for_the_eye(string variant)
    {
        var (_, view, w) = await OpenAsync(await DiaryAsync("Diario della sera"), DiarySize.Window, 1228, 700, variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        ScreenshotProbeTests.Capture(w, $"diary-page-empty-{variant}".ToLowerInvariant());
        view.GetVisualDescendants().OfType<TextBlock>().Should().Contain(t => t.Text == "Scrivi…" && t.IsEffectivelyVisible);
    }
}
