using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Notes;
using Recordum.UI.Controls;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.Notes;
using Xunit;

namespace Recordum.UI.Tests.HabitScreen;

/// <summary>La colonna Note portata da WPF (direzione visiva, onda 2a, Task 9): elenco, editor, elimina sul posto, allegati
/// e visore, versioni; le quattro colonne; il testo scritto e non salvato non si perde mai. DB privato, oggi 28/10/2026.</summary>
public class NotesColumnTests
{
    private static readonly PrivateDbHost Host = new("recordum-ui-notes",
        s => s.AddSingleton<Recordum.Presentation.Services.IConfirmationDialog>(new Yes()));

    private sealed class Yes : Recordum.Presentation.Services.IConfirmationDialog
    {
        public Task<bool> ConfirmAsync(string title, string message, string confirmLabel) => Task.FromResult(true);
    }

    private static readonly DateTimeOffset Now = new(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 28);

    private sealed record Opened(IServiceScope Scope, HabitScreenViewModel Vm, HabitScreenView View, Window Window, Guid Id)
    {
        public NotesColumnView Column => View.GetVisualDescendants().OfType<NotesColumnView>().Single();
        public INoteService Notes => Scope.ServiceProvider.GetRequiredService<INoteService>();
    }

    private static async Task<Opened> OpenAsync(Func<IServiceProvider, Guid, Task>? seed = null, HabitType type = HabitType.Action,
        bool openNotes = true, double width = 1000)
    {
        Host.Clock.Now = Now;
        var scope = Host.Provider.CreateScope();
        await HabitScreenColumnsTests.ResetColumnStateAsync(scope);
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        var id = await sp.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit, HabitType = type, Name = $"Note {Guid.NewGuid():N}", Color = "#2F8FB0",
        });
        if (seed is not null) await seed(sp, id);
        var vm = sp.GetRequiredService<HabitScreenViewModel>();
        await vm.LoadAsync(id);
        vm.IsNoteOpen = openNotes;
        var view = new HabitScreenView { DataContext = vm };
        var w = new Window { Width = width, Height = 900, Content = view };
        w.Show();
        Pump();
        return new Opened(scope, vm, view, w, id);
    }

    private static async Task<Guid> SeedNote(IServiceProvider sp, Guid habit, string body, DateOnly? day = null)
    {
        var note = new Note { HabitNodeId = habit, BodyMd = body, TargetDate = day, UpdatedAtMs = Host.Clock.UtcNowMs };
        await sp.GetRequiredService<INoteService>().CreateAsync(note);
        return note.Id;
    }

    private static void Pump() => PrivateDbHost.Pump();

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 150 && !done(); i++) { await Task.Delay(20); Pump(); }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Click(Window w, Control c)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Pump();
    }

    private static List<ListBoxItem> Rows(Opened o) =>
        [.. Named<ListBox>(o.Column, "NotesList").GetVisualDescendants().OfType<ListBoxItem>()];

    private static async Task<ListBoxItem> RowAsync(Opened o, string summary)
    {
        await UntilAsync(() => Rows(o).Any(r => ((NoteRowViewModel)r.DataContext!).Summary == summary));
        return Rows(o).Single(r => ((NoteRowViewModel)r.DataContext!).Summary == summary);
    }

    private static DiaryEditor Editor(Opened o) => Named<DiaryEditor>(o.Column, "NoteEditor");

    private static async Task<string> BodyAsync(Opened o, Guid noteId) =>
        (await o.Notes.ListByHabitAsync(o.Id)).Single(n => n.Id == noteId).BodyMd;

    [AvaloniaFact]
    public async Task Note_button_opens_the_notes_column()
    {
        var o = await OpenAsync(openNotes: false);
        o.View.GetVisualDescendants().OfType<NotesColumnView>().Should().BeEmpty("colonna chiusa: niente costruito");

        Click(o.Window, Named<ToggleButton>(o.View, "ChipNote"));
        await UntilAsync(() => o.View.GetVisualDescendants().OfType<NotesColumnView>().Any());
        Named<Border>(o.View, "NoteColumn").IsVisible.Should().BeTrue();

        Click(o.Window, Named<Button>(o.View, "NoteCloseButton"));
        o.Vm.IsNoteOpen.Should().BeFalse();
        o.View.GetVisualDescendants().OfType<NotesColumnView>().Should().BeEmpty("chiusa, il corpo si butta");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Notes_column_lists_and_edits()
    {
        Guid noteId = default;
        var o = await OpenAsync(async (sp, id) => noteId = await SeedNote(sp, id, "prima stesura"));
        var row = await RowAsync(o, "prima stesura");
        Click(o.Window, row);
        await UntilAsync(() => Editor(o).Markdown == "prima stesura");
        // Visto nei PNG: la riga scelta era un blocco pieno nel colore; è la tinta leggera (alfa < 1).
        var fill = (Avalonia.Media.ISolidColorBrush)row.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>()
            .First(c => c.Name == "PART_ContentPresenter").Background!;
        (fill.Opacity * fill.Color.A / 255.0).Should().BeLessThan(0.5);
        // Visto nei PNG: "+ + Nuova nota". L'icona è il solo segno, la parola non porta glifi.
        Named<Button>(o.Column, "NewButton").GetVisualDescendants().OfType<TextBlock>()
            .Should().OnlyContain(t => t.Text != null && !t.Text.StartsWith('+'));

        Editor(o).Markdown = "seconda stesura";
        Pump();
        var save = Named<Button>(o.Column, "SaveButton");
        save.Classes.Should().Contain("primary");
        Click(o.Window, save);
        await UntilAsync(() => BodyAsync(o, noteId).Result == "seconda stesura");
        o.Window.Close();
    }

    // Visto nell'app: «Scrivine una con +.» restava scritto sotto un elenco pieno.
    [AvaloniaFact]
    public async Task The_hint_to_write_one_is_only_for_an_empty_list()
    {
        var o = await OpenAsync(async (sp, id) => await SeedNote(sp, id, "già scritta"));
        await RowAsync(o, "già scritta");
        Named<TextBlock>(o.Column, "NoSelection").IsVisible.Should().BeFalse("la nota c'è, non serve dire come scriverne una");
        o.Window.Close();

        var empty = await OpenAsync();
        Named<TextBlock>(empty.Column, "NoSelection").IsVisible.Should().BeTrue();
        empty.Window.Close();
    }

    private static async Task NewNoteAsync(Opened o)
    {
        Click(o.Window, Named<Button>(o.Column, "NewButton"));
        for (var i = 0; i < 10; i++) { await Task.Delay(20); Pump(); }   // la rilettura che segue l'evento
    }

    [AvaloniaFact]
    public async Task A_new_note_is_one_row()
    {
        var o = await OpenAsync();
        await NewNoteAsync(o);
        o.Vm.Notes.SelectedNote.Should().NotBeNull();
        Rows(o).Should().ContainSingle();
        o.Window.Close();
    }

    /// <summary>DSK-118: dopo «+ Nuova nota» la colonna restava muta: nessun invito e nessun cursore.</summary>
    [AvaloniaFact]
    public async Task A_new_note_says_where_to_write_and_takes_the_keyboard()
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync();
        await NewNoteAsync(o);
        var editor = Editor(o);
        editor.IsKeyboardFocusWithin.Should().BeTrue("si comincia a scrivere senza un altro clic");
        var hint = editor.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PlaceholderText");
        (hint.IsEffectivelyVisible, hint.Text).Should().Be((true, "Scrivi la nota…"));

        o.Window.KeyTextInput("subito");
        Pump();
        editor.Markdown.Should().Be("subito");
        hint.IsEffectivelyVisible.Should().BeFalse();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task A_new_note_in_the_day_view_belongs_to_the_chosen_day()
    {
        var o = await OpenAsync();
        var day = Today.AddDays(-3);
        await o.Vm.SelectDayAsync(day);
        o.Vm.Notes.Mode = EntriesRecordsMode.Giorno;
        Pump();

        await NewNoteAsync(o);

        o.Vm.Notes.SelectedNote.Should().NotBeNull("la nota appena aperta non sparisce");
        Rows(o).Should().ContainSingle();
        (await o.Notes.ListByHabitAsync(o.Id)).Single().TargetDate.Should().Be(day);
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task A_new_note_outside_the_shown_period_brings_back_the_whole_list()
    {
        var o = await OpenAsync(async (sp, id) => await SeedNote(sp, id, "del 2", new DateOnly(2026, 10, 2)));
        var notes = o.Vm.Notes;
        notes.SelectedPeriod = EntriesPeriod.Personalizzato;
        notes.CustomFrom = new DateOnly(2026, 10, 1);
        notes.CustomTo = new DateOnly(2026, 10, 10);
        await RowAsync(o, "del 2");

        await NewNoteAsync(o);

        notes.SelectedNote.Should().NotBeNull("la nota di oggi non sparisce perché l'elenco si fermava al 10");
        notes.SelectedPeriod.Should().Be(EntriesPeriod.Tutto);
        Rows(o).Should().HaveCount(2);
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Delete_asks_in_place()
    {
        Guid noteId = default;
        var o = await OpenAsync(async (sp, id) => noteId = await SeedNote(sp, id, "da togliere"));
        Click(o.Window, await RowAsync(o, "da togliere"));

        Click(o.Window, Named<Button>(o.Column, "DeleteButton"));
        Named<Control>(o.Column, "ConfirmDeleteRow").IsVisible.Should().BeTrue("la conferma è sul posto");
        (await o.Notes.ListByHabitAsync(o.Id)).Should().ContainSingle("non si elimina prima della conferma");

        Click(o.Window, Named<Button>(o.Column, "ConfirmDeleteButton"));
        await UntilAsync(() => o.Notes.ListByHabitAsync(o.Id).AsTask().Result.Count == 0);
        Rows(o).Should().BeEmpty();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Attachments_show_thumbnails_and_open_the_viewer()
    {
        var o = await OpenAsync(async (sp, id) =>
        {
            var noteId = await SeedNote(sp, id, "con le foto");
            foreach (var size in new[] { (160, 120), (120, 160) })
            {
                var png = JournalFixtures.WritePng(size.Item1, size.Item2);
                try
                {
                    var photo = await sp.GetRequiredService<IPhotoImporter>().ImportAsync(png, CancellationToken.None);
                    await sp.GetRequiredService<IAttachmentService>().AddAsync(noteId, photo, CancellationToken.None);
                }
                finally { File.Delete(png); }
            }
        });
        Click(o.Window, await RowAsync(o, "con le foto"));
        var gallery = Named<ItemsControl>(o.Column, "Attachments");
        await UntilAsync(() => gallery.GetVisualDescendants().OfType<Image>().Count(i => i.Source is not null) == 2);

        var viewer = Named<Control>(o.Column, "Lightbox");
        viewer.IsVisible.Should().BeFalse();
        Click(o.Window, gallery.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ThumbnailButton"));
        await UntilAsync(() => viewer.IsVisible && Named<Image>(o.Column, "LightboxImage").Source is not null);
        var first = o.Vm.Notes.LightboxAttachment;

        Click(o.Window, Named<Button>(o.Column, "LightboxNextButton"));
        o.Vm.Notes.LightboxAttachment.Should().NotBeSameAs(first, "› passa alla foto dopo");

        Click(o.Window, Named<Button>(o.Column, "LightboxCloseButton"));
        viewer.IsVisible.Should().BeFalse("× chiude il visore (Esc: ShellIntegrationTests, lo gestisce MainWindow)");
        o.Window.Close();
    }

    /// <summary>Con un testo non ancora salvato, «Ripristina» sembrava non fare niente: la bozza tornava sopra la versione scelta.</summary>
    [AvaloniaFact]
    public async Task Opening_the_versions_keeps_what_one_is_writing_as_a_version()
    {
        Guid noteId = default;
        var o = await OpenAsync(async (sp, id) => noteId = await SeedNote(sp, id, "versione uno"));
        Click(o.Window, await RowAsync(o, "versione uno"));
        Host.Clock.Now = Now.AddMinutes(5);
        Editor(o).Markdown = "non ancora salvata";
        Pump();

        Click(o.Window, Named<Button>(o.Column, "HistoryButton"));
        var versions = Named<ListBox>(o.Column, "VersionsList");
        await UntilAsync(() => versions.ItemCount == 2);
        versions.SelectedIndex = 1;
        Pump();
        Click(o.Window, Named<Button>(o.Column, "RestoreButton"));

        await UntilAsync(() => BodyAsync(o, noteId).Result == "versione uno");
        await UntilAsync(() => !o.Vm.Notes.IsShowingHistory && Editor(o).Markdown == "versione uno");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Version_history_restores()
    {
        Guid noteId = default;
        var o = await OpenAsync(async (sp, id) =>
        {
            noteId = await SeedNote(sp, id, "versione uno");
            Host.Clock.Now = Now.AddMinutes(5);
            await sp.GetRequiredService<INoteService>().UpdateAsync(noteId, n => n.BodyMd = "versione due");
            Host.Clock.Now = Now;
        });
        Click(o.Window, await RowAsync(o, "versione due"));
        Click(o.Window, Named<Button>(o.Column, "HistoryButton"));
        var versions = Named<ListBox>(o.Column, "VersionsList");
        await UntilAsync(() => versions.ItemCount == 2);

        versions.SelectedIndex = 1;   // la più vecchia
        Pump();
        var preview = Named<DiaryEditor>(o.Column, "VersionPreview");
        preview.IsReadOnly.Should().BeTrue();
        preview.Markdown.Should().Be("versione uno");

        Click(o.Window, Named<Button>(o.Column, "RestoreButton"));
        await UntilAsync(() => BodyAsync(o, noteId).Result == "versione uno");
        await UntilAsync(() => !o.Vm.Notes.IsShowingHistory && Editor(o).Markdown == "versione uno");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Four_columns_fit_with_scroll()
    {
        // Un diario ha la colonna Note solo se ha già note libere (Task 13).
        var o = await OpenAsync(async (sp, id) => await SeedNote(sp, id, "di prima"), type: HabitType.Journal);
        o.Vm.IsDiarioOpen = true;
        o.Vm.IsCronologiaOpen = true;
        o.Vm.IsConfiguraOpen = true;
        await UntilAsync(() => o.View.GetVisualDescendants().OfType<NotesColumnView>().Any());
        Pump();

        foreach (var name in new[] { "DiarioColumn", "CronologiaColumn", "NoteColumn", "ConfiguraColumn" })
        {
            var col = Named<Border>(o.View, name);
            col.IsVisible.Should().BeTrue(name);
            col.Bounds.Width.Should().BeGreaterThanOrEqualTo(320, name);
        }
        var x = new[] { "DiarioColumn", "CronologiaColumn", "NoteColumn", "ConfiguraColumn" }
            .Select(n => Named<Border>(o.View, n).Bounds.X).ToList();
        x.Should().BeInAscendingOrder("Diario · Cronologia · Note · Configura");
        var scroll = Named<ScrollViewer>(o.View, "ColumnsScroll");
        scroll.Extent.Width.Should().BeGreaterThan(scroll.Viewport.Width, "quattro colonne da 320 non stanno in 1000 px: si scorre");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task A_note_written_in_the_column_shows_in_the_day_block()
    {
        var o = await OpenAsync(async (sp, id) => await SeedNote(sp, id, "mattina", Today));
        o.Vm.IsCronologiaOpen = true;
        var dayNote = await UntilFoundAsync<TextBox>(o, "DayNoteBox");
        await UntilAsync(() => dayNote.Text == "mattina");

        Click(o.Window, await RowAsync(o, "mattina"));
        await UntilAsync(() => Editor(o).Markdown == "mattina");
        Editor(o).Markdown = "sera";
        Pump();
        Click(o.Window, Named<Button>(o.Column, "SaveButton"));
        await UntilAsync(() => dayNote.Text == "sera");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Changing_note_saves_the_draft()
    {
        Guid first = default;
        var o = await OpenAsync(async (sp, id) =>
        {
            first = await SeedNote(sp, id, "uno");
            Host.Clock.Now = Now.AddMinutes(1);
            await SeedNote(sp, id, "due");
            Host.Clock.Now = Now;
        });
        Click(o.Window, await RowAsync(o, "uno"));
        await UntilAsync(() => Editor(o).Markdown == "uno");
        Editor(o).Markdown = "uno, riscritto";
        Pump();

        Click(o.Window, await RowAsync(o, "due"));
        await UntilAsync(() => BodyAsync(o, first).Result == "uno, riscritto");
        Pump();
        o.Vm.Notes.SelectedNote!.Summary.Should().Be("due", "la nota scelta resta quella cliccata");
        Editor(o).Markdown.Should().Be("due");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task A_note_event_does_not_wipe_the_draft()
    {
        var o = await OpenAsync(async (sp, id) =>
        {
            await SeedNote(sp, id, "in corso");
            Host.Clock.Now = Now.AddMinutes(1);
            await SeedNote(sp, id, "del giorno", Today);
            Host.Clock.Now = Now;
        });
        Click(o.Window, await RowAsync(o, "in corso"));
        await UntilAsync(() => Editor(o).Markdown == "in corso");
        Editor(o).Markdown = "in corso, non salvata";
        Pump();

        // Un'altra nota della stessa abitudine si salva da fuori (la nota del giorno): la colonna si rilegge.
        o.Vm.DayNote.Text = "del giorno, cambiata";
        await o.Vm.DayNote.SaveCommand.ExecuteAsync(null);
        await RowAsync(o, "del giorno, cambiata");

        Editor(o).Markdown.Should().Be("in corso, non salvata", "il testo non salvato resta nell'editor");
        o.Vm.Notes.SelectedNote!.Summary.Should().Be("in corso");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task A_note_event_keeps_the_viewer_open()
    {
        // Review dell'onda 2a: la rilettura per un evento riassegnava la nota scelta (riga nuova, stesso id) e chiudeva il
        // visore; salvare la nota del giorno con il visore aperto lo chiudeva.
        var o = await OpenAsync(async (sp, id) =>
        {
            var noteId = await SeedNote(sp, id, "con la foto");
            var png = JournalFixtures.WritePng(160, 120);
            try
            {
                var photo = await sp.GetRequiredService<IPhotoImporter>().ImportAsync(png, CancellationToken.None);
                await sp.GetRequiredService<IAttachmentService>().AddAsync(noteId, photo, CancellationToken.None);
            }
            finally { File.Delete(png); }
        });
        Click(o.Window, await RowAsync(o, "con la foto"));
        await UntilAsync(() => o.Vm.Notes.Attachments.Count == 1);
        o.Vm.Notes.OpenLightboxCommand.Execute(o.Vm.Notes.Attachments[0]);
        Pump();

        o.Vm.DayNote.Text = "una nota del giorno";
        await o.Vm.DayNote.SaveCommand.ExecuteAsync(null);
        await RowAsync(o, "una nota del giorno");

        o.Vm.Notes.IsLightboxOpen.Should().BeTrue("un salvataggio altrove non chiude il visore");
        o.Vm.Notes.Attachments.Should().ContainSingle();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Closing_the_column_saves_the_draft()
    {
        Guid noteId = default;
        var o = await OpenAsync(async (sp, id) => noteId = await SeedNote(sp, id, "bozza"));
        Click(o.Window, await RowAsync(o, "bozza"));
        await UntilAsync(() => Editor(o).Markdown == "bozza");
        Editor(o).Markdown = "bozza finita";
        Pump();

        Click(o.Window, Named<Button>(o.View, "NoteCloseButton"));
        await UntilAsync(() => BodyAsync(o, noteId).Result == "bozza finita");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task HistoryButton_reads_Versioni_in_Italian_and_Versions_in_English()
    {
        var prevStrings = Recordum.Presentation.Resources.Strings.Culture;
        var prevCurrent = System.Globalization.CultureInfo.CurrentCulture;
        var prevUi = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            var it = System.Globalization.CultureInfo.GetCultureInfo("it-IT");
            Recordum.Presentation.Resources.Strings.Culture = it;
            System.Globalization.CultureInfo.CurrentCulture = it;
            System.Globalization.CultureInfo.CurrentUICulture = it;
            var oIt = await OpenAsync();
            Named<Button>(oIt.Column, "HistoryButton").Content.Should().Be("Versioni");
            oIt.Window.Close();

            var en = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            Recordum.Presentation.Resources.Strings.Culture = en;
            System.Globalization.CultureInfo.CurrentCulture = en;
            System.Globalization.CultureInfo.CurrentUICulture = en;
            var oEn = await OpenAsync();
            Named<Button>(oEn.Column, "HistoryButton").Content.Should().Be("Versions");
            oEn.Window.Close();
        }
        finally
        {
            Recordum.Presentation.Resources.Strings.Culture = prevStrings;
            System.Globalization.CultureInfo.CurrentCulture = prevCurrent;
            System.Globalization.CultureInfo.CurrentUICulture = prevUi;
        }
    }

    // ---- Onda "Giornata", Task 13 (B2): voce nei diari, nota sulle altre; le note si leggono rese ----

    [AvaloniaFact]
    public async Task Note_rows_render_markdown()
    {
        var o = await OpenAsync(async (sp, id) => await SeedNote(sp, id, "**lenta**"));
        var row = await RowAsync(o, "**lenta**");

        var rendered = row.GetVisualDescendants().OfType<DiaryEditor>().Single();
        rendered.IsReadOnly.Should().BeTrue("lo stesso controllo delle voci rese del diario");
        rendered.Markdown.Should().Be("**lenta**");
        rendered.Bounds.Height.Should().BeGreaterThan(0, "un editor 0x0 ha perso il tema");
        row.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)
            .Should().NotContain(t => (t.Text ?? "").Contains('*'), "gli asterischi non si vedono");

        KeyboardNavigation.GetTabNavigation(rendered).Should().Be(KeyboardNavigationMode.None, "il Tab non si ferma su ogni riga");
        // Il testo reso non ruba il clic: la riga si sceglie cliccandoci sopra.
        Click(o.Window, rendered);
        await UntilAsync(() => Editor(o).Markdown == "**lenta**");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task A_journal_has_no_note_button()
    {
        var o = await OpenAsync(type: HabitType.Journal);

        Named<ToggleButton>(o.View, "ChipNote").IsVisible.Should().BeFalse();
        o.View.GetVisualDescendants().OfType<NotesColumnView>().Should().BeEmpty("aperta nell'insieme, ma su un diario non c'è");
        Named<Border>(o.View, "NoteColumn").IsVisible.Should().BeFalse();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task A_journal_with_existing_notes_shows_them_without_the_new_button()
    {
        var o = await OpenAsync(async (sp, id) => await SeedNote(sp, id, "di prima"), type: HabitType.Journal);

        Named<ToggleButton>(o.View, "ChipNote").IsVisible.Should().BeTrue();
        await RowAsync(o, "di prima");
        Named<Button>(o.Column, "NewButton").IsVisible.Should().BeFalse();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task On_other_habits_the_new_button_stays()
    {
        var o = await OpenAsync();
        Named<Button>(o.Column, "NewButton").IsVisible.Should().BeTrue();
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Day_block_note_renders_markdown_until_edited()
    {
        var o = await OpenAsync(async (sp, id) => await SeedNote(sp, id, "**lenta**", Today), openNotes: false);
        o.Vm.IsCronologiaOpen = true;
        var box = await UntilFoundAsync<TextBox>(o, "DayNoteBox");
        await UntilAsync(() => box.Text == "**lenta**");
        var rendered = await UntilFoundAsync<DiaryEditor>(o, "DayNoteRendered");

        rendered.IsReadOnly.Should().BeTrue();
        rendered.Markdown.Should().Be("**lenta**");
        rendered.IsEffectivelyVisible.Should().BeTrue("la nota salvata si legge resa");
        rendered.Bounds.Height.Should().BeGreaterThan(0);
        box.IsVisible.Should().BeFalse("il Markdown grezzo solo mentre si scrive");

        Click(o.Window, rendered);
        await UntilAsync(() => box.IsVisible && box.IsFocused);
        rendered.IsEffectivelyVisible.Should().BeFalse();

        // Lasciata la casella, torna resa col testo nuovo.
        box.Text = "*piano*";
        Named<ToggleButton>(o.View, "ChipCronologia").Focus();
        Pump();
        await UntilAsync(() => rendered.IsEffectivelyVisible && !box.IsVisible);
        rendered.Markdown.Should().Be("*piano*");
        // Resa vuol dire salvata: uscire dalla casella scrive la nota (dalla review).
        await UntilAsync(() => o.Notes.ListByHabitAsync(o.Id).AsTask().GetAwaiter().GetResult().Single().BodyMd == "*piano*");
        KeyboardNavigation.GetTabNavigation((Control)rendered.Parent!).Should().Be(KeyboardNavigationMode.None,
            "il Tab non entra nell'editor in sola lettura");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Day_block_rendered_note_is_reachable_from_the_keyboard()
    {
        var o = await OpenAsync(async (sp, id) => await SeedNote(sp, id, "**lenta**", Today), openNotes: false);
        o.Vm.IsCronologiaOpen = true;
        var box = await UntilFoundAsync<TextBox>(o, "DayNoteBox");
        await UntilAsync(() => !box.IsVisible);
        var frame = Named<Panel>(o.View, "DayNoteFrame");
        frame.Focusable.Should().BeTrue("la casella è nascosta: il Tab deve potersi fermare qui");

        frame.Focus(NavigationMethod.Tab);
        await UntilAsync(() => box.IsVisible && box.IsFocused);
        frame.Focusable.Should().BeFalse("mentre si scrive il Tab si ferma solo sulla casella");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Day_block_without_a_note_offers_the_box()
    {
        var o = await OpenAsync(openNotes: false);
        o.Vm.IsCronologiaOpen = true;
        var box = await UntilFoundAsync<TextBox>(o, "DayNoteBox");

        box.IsVisible.Should().BeTrue("senza nota si vede la casella col suo invito");
        o.View.GetVisualDescendants().OfType<DiaryEditor>().Should().NotContain(e => e.Name == "DayNoteRendered",
            "senza nota da leggere l'editor che rende non si costruisce");
        o.Window.Close();
    }

    [AvaloniaFact]
    public async Task Attachments_show_origin_hint_only_when_original_is_missing_locally()
    {
        var prevStrings = Recordum.Presentation.Resources.Strings.Culture;
        var prevCurrent = System.Globalization.CultureInfo.CurrentCulture;
        var prevUi = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            var it = System.Globalization.CultureInfo.GetCultureInfo("it-IT");
            Recordum.Presentation.Resources.Strings.Culture = it;
            System.Globalization.CultureInfo.CurrentCulture = it;
            System.Globalization.CultureInfo.CurrentUICulture = it;

            var thumb = JournalFixtures.PngBytes(64, 48);
            var full = JournalFixtures.PngBytes(120, 90);
            var o = await OpenAsync(async (sp, id) =>
            {
                var noteId = await SeedNote(sp, id, "origini");
                var factory = sp.GetRequiredService<IDbContextFactory<RecordumDbContext>>();
                await using var db = await factory.CreateDbContextAsync();
                db.Attachments.Add(new Recordum.Data.Models.Attachment
                {
                    Id = Guid.NewGuid(),
                    NoteId = noteId,
                    Filename = "remote.jpg",
                    MimeType = "image/jpeg",
                    FileSizeBytes = 100,
                    Content = null,
                    Thumbnail = thumb,
                    OriginDeviceName = "Telefono",
                    IsMissing = false,
                });
                db.Attachments.Add(new Recordum.Data.Models.Attachment
                {
                    Id = Guid.NewGuid(),
                    NoteId = noteId,
                    Filename = "local.jpg",
                    MimeType = "image/jpeg",
                    FileSizeBytes = full.Length,
                    Content = full,
                    Thumbnail = thumb,
                    OriginDeviceName = "Studio",
                    IsMissing = false,
                });
                await db.SaveChangesAsync();
            });

            Click(o.Window, await RowAsync(o, "origini"));
            var gallery = Named<ItemsControl>(o.Column, "Attachments");
            await UntilAsync(() => gallery.GetVisualDescendants().OfType<Image>().Count(i => i.Source is not null) == 2);

            var hints = gallery.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "ThumbnailOriginHint").ToList();
            hints.Should().HaveCount(2);
            var visibleHint = hints.Single(h => ((AttachmentViewModel)h.DataContext!).Filename == "remote.jpg");
            var hiddenHint = hints.Single(h => ((AttachmentViewModel)h.DataContext!).Filename == "local.jpg");
            visibleHint.IsEffectivelyVisible.Should().BeTrue();
            visibleHint.Text.Should().Be("Originale su Telefono");
            hiddenHint.IsVisible.Should().BeFalse();

            var remoteButton = gallery.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Name == "ThumbnailButton" && ((AttachmentViewModel)b.DataContext!).Filename == "remote.jpg");
            var thumbPos = remoteButton.TranslatePoint(new Point(0, 0), o.Column)!.Value;
            var hintPos = visibleHint.TranslatePoint(new Point(0, 0), o.Column)!.Value;
            hintPos.Y.Should().BeGreaterThan(thumbPos.Y, "la scritta sta sotto la miniatura");
            ScreenshotProbeTests.Capture(o.Window, "notes-photo-origin-light");

            Click(o.Window, remoteButton);
            var viewer = Named<Control>(o.Column, "Lightbox");
            await UntilAsync(() => viewer.IsVisible && Named<Image>(o.Column, "LightboxImage").Source is not null);
            var viewerHint = Named<TextBlock>(o.Column, "LightboxOriginHint");
            viewerHint.IsEffectivelyVisible.Should().BeTrue();
            viewerHint.Text.Should().Be("Originale su Telefono");
            var imagePos = Named<Image>(o.Column, "LightboxImage").TranslatePoint(new Point(0, 0), o.Column)!.Value;
            var viewerHintPos = viewerHint.TranslatePoint(new Point(0, 0), o.Column)!.Value;
            viewerHintPos.Y.Should().BeGreaterThan(imagePos.Y, "nel visore la scritta sta in basso sotto l'immagine");
            ScreenshotProbeTests.Capture(o.Window, "notes-lightbox-origin-light");

            var nextButton = Named<Button>(o.Column, "LightboxNextButton");
            Click(o.Window, nextButton);
            await UntilAsync(() => o.Vm.Notes.LightboxAttachment?.Filename == "local.jpg");
            viewerHint.IsVisible.Should().BeFalse();

            o.Window.Close();
        }
        finally
        {
            Recordum.Presentation.Resources.Strings.Culture = prevStrings;
            System.Globalization.CultureInfo.CurrentCulture = prevCurrent;
            System.Globalization.CultureInfo.CurrentUICulture = prevUi;
        }
    }

    private static async Task<T> UntilFoundAsync<T>(Opened o, string name) where T : Control
    {
        await UntilAsync(() => o.View.GetVisualDescendants().OfType<T>().Any(c => c.Name == name));
        return Named<T>(o.View, name);
    }
}
