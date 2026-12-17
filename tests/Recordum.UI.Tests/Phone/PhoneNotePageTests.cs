using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Notes;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>TEL5-16: la nota a tutto schermo sul telefono (<see cref="PhoneNotePage"/>) aperta dalla sezione Note di
/// <see cref="PhoneHabitView"/>: nuova nota, Indietro che salva o scarta, versioni e visore che si chiudono per primi,
/// eliminazione, barra delle schede nascosta e spazio per scrivere sopra la tastiera.</summary>
public class PhoneNotePageTests
{
    private sealed record Shown(Window Window, PhoneShell Shell, HomeViewModel Home);

    private static PrivateDbHost NewDb() => new("phonenote", s => s.AddRecordumPhoneShell());

    private static async Task<Shown> ShowAsync(PrivateDbHost db)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var timer = db.Provider.GetRequiredService<TimerStatusBarViewModel>();
        var undo = db.Provider.GetRequiredService<UndoToastViewModel>();
        var shell = new PhoneShell(home, timer, db.Provider.GetRequiredService<ISubjectScreenFactory>(), null, undo);
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        await home.LoadCommand.ExecuteAsync(null);
        await timer.LoadAsync();
        PrivateDbHost.Pump();
        return new Shown(window, shell, home);
    }

    private static async Task PumpAsync(int times = 30)
    {
        for (var i = 0; i < times; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
        PrivateDbHost.Pump();
    }

    private static async Task<IReadOnlyList<Note>> WaitForNotesAsync(PrivateDbHost db, Guid id, Func<IReadOnlyList<Note>, bool> ok)
    {
        var notes = await NotesAsync(db, id);
        for (var i = 0; i < 300 && !ok(notes); i++)
        {
            await Task.Delay(10);
            PrivateDbHost.Pump();
            notes = await NotesAsync(db, id);
        }
        return notes;
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(x => x.Name == name);

    // Come nelle altre pagine del telefono: il comando se c'è, altrimenti il clic come evento.
    private static void Click(Button b)
    {
        if (b.Command is { } command)
        {
            if (command.CanExecute(b.CommandParameter)) command.Execute(b.CommandParameter);
        }
        else b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task<Guid> SeedCaseAsync(PrivateDbHost db, HabitCase c)
    {
        using var scope = db.Provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        return await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, c);
    }

    private static async Task SeedNoteAsync(PrivateDbHost db, Guid habitId, string body)
    {
        using var scope = db.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        var note = new Note { HabitNodeId = habitId, BodyMd = body, UpdatedAtMs = sp.GetRequiredService<IClock>().UtcNowMs };
        await sp.GetRequiredService<INoteService>().CreateAsync(note);
    }

    private static async Task<IReadOnlyList<Note>> NotesAsync(PrivateDbHost db, Guid id)
    {
        using var scope = db.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<INoteService>().ListByHabitAsync(id);
    }

    /// <summary>Apre l'abitudine dalla Home e attende che la sua sezione sia montata.</summary>
    private static async Task<PhoneHabitView> OpenHabitAsync(Shown s, Guid id)
    {
        s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
        await WaitUntilAsync(() =>
            s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true }
            && !s.Shell.Today.IsNavigating
            && (s.Shell.Today.CurrentPage as ContentPage)?.Content is PhoneHabitView v
            && Named<Border>(v, "SectionHost").Child is not null);
        await PumpAsync();
        return ((ContentPage)s.Shell.Today.CurrentPage!).Content.Should().BeOfType<PhoneHabitView>().Subject;
    }

    private static async Task<PhoneNotesSectionView> OpenNotesSectionAsync(Shown s, Guid id)
    {
        var view = await OpenHabitAsync(s, id);
        Named<RadioButton>(view, "SegmentNote").IsChecked = true;
        await WaitUntilAsync(() => Named<Border>(view, "SectionHost").Child is PhoneNotesSectionView);
        await PumpAsync();
        return (PhoneNotesSectionView)Named<Border>(view, "SectionHost").Child!;
    }

    private static async Task TapNewNoteAsync(Shown s, PhoneNotesSectionView notes)
    {
        Click(Named<Button>(notes, "NewNoteButton"));
        await WaitUntilAsync(() => s.Shell.Today.CurrentPage is PhoneNotePage && !s.Shell.Today.IsNavigating);
        await PumpAsync();
    }

    private static PhoneNotePage NotePage(Shown s) =>
        s.Shell.Today.CurrentPage.Should().BeOfType<PhoneNotePage>().Subject;

    private static NotesViewModel NotesOf(PhoneNotePage page) =>
        page.DataContext.Should().BeOfType<NotesViewModel>().Subject;

    private static async Task TypeAsync(PhoneNotePage page, string text)
    {
        Named<TextBox>(page, "EditorBox").Text = text;
        await PumpAsync();
    }

    private static async Task<PhoneNotePage> OpenFirstRowAsync(Shown s, PhoneNotesSectionView notes)
    {
        var row = Named<ItemsControl>(notes, "NotesList").GetVisualDescendants().OfType<Button>()
            .First(b => b.Classes.Contains("note-row"));
        Click(row);
        await WaitUntilAsync(() => s.Shell.Today.CurrentPage is PhoneNotePage && !s.Shell.Today.IsNavigating);
        await PumpAsync();
        return NotePage(s);
    }

    [AvaloniaFact]
    public async Task No_control_in_the_notes_section_or_note_page_exposes_a_type_name_to_accessibility()
    {
        // TEL5-22: le righe delle note si leggevano «Recordum.Presentation.ViewModels.HabitScreen.Notes.NoteRowViewModel».
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        await SeedNoteAsync(db, id, "Una nota");
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            var offenders = AccessibilityProbe.TypeNamedControls(s.Window).Select(o => "Note " + o).ToList();

            await OpenFirstRowAsync(s, notes);
            offenders.AddRange(AccessibilityProbe.TypeNamedControls(s.Window).Select(o => "Pagina " + o));

            offenders.Distinct().Should().BeEmpty(string.Join(" | ", offenders.Distinct()));
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(HabitCase.Action)]
    [InlineData(HabitCase.CounterTap)]
    [InlineData(HabitCase.Measured)]
    [InlineData(HabitCase.Series)]
    [InlineData(HabitCase.Session)]
    [InlineData(HabitCase.State)]
    [InlineData(HabitCase.Abstinence)]
    [InlineData(HabitCase.Journal)]
    public async Task No_section_of_the_habit_page_exposes_a_type_name_to_accessibility(HabitCase kind)
    {
        // TEL5-22, per ogni tipo e ogni sezione del telefono.
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, kind);
        var s = await ShowAsync(db);
        try
        {
            var offenders = AccessibilityProbe.TypeNamedControls(s.Window).Select(o => "Home " + o).ToList();
            var view = await OpenHabitAsync(s, id);
            foreach (var segment in new[] { "SegmentPanoramica", "SegmentOggi", "SegmentDiario", "SegmentCronologia", "SegmentNote", "SegmentConfigura" })
            {
                var radio = Named<RadioButton>(view, segment);
                if (!radio.IsEffectivelyVisible) continue;
                radio.IsChecked = true;
                await PumpAsync();
                offenders.AddRange(AccessibilityProbe.TypeNamedControls(s.Window).Select(o => $"{segment} {o}"));
            }
            offenders.Distinct().Should().BeEmpty(string.Join(" | ", offenders.Distinct()));
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task New_note_pushes_the_full_screen_page_and_typing_enables_save()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            await TapNewNoteAsync(s, notes);

            var page = NotePage(s);
            var save = Named<Button>(page, "SaveButton");
            save.Command!.CanExecute(null).Should().BeFalse();
            await TypeAsync(page, "ciao");

            NotesOf(page).EditorMarkdown.Should().Be("ciao");
            save.Command!.CanExecute(null).Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_saves_the_typed_note_and_returns_to_the_list()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            await TapNewNoteAsync(s, notes);
            await TypeAsync(NotePage(s), "ciao");

            s.Shell.HandleBack().Should().BeTrue();
            var saved = await WaitForNotesAsync(db, id, n => n.Any(x => x.BodyMd == "ciao"));

            saved.Should().ContainSingle().Which.BodyMd.Should().Be("ciao");
            await WaitUntilAsync(() => s.Shell.Today.CurrentPage is PhoneHabitPage && !s.Shell.Today.IsNavigating);
            s.Shell.Today.CurrentPage.Should().BeOfType<PhoneHabitPage>();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_on_a_blank_new_note_discards_it()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            await TapNewNoteAsync(s, notes);
            // «Nuova nota» crea già la bozza nel database: vuota e lasciata così, deve sparire all'uscita.
            (await NotesAsync(db, id)).Should().ContainSingle();

            s.Shell.HandleBack().Should().BeTrue();
            var left = await WaitForNotesAsync(db, id, n => n.Count == 0);

            left.Should().BeEmpty();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Tapping_an_existing_note_opens_the_page_with_its_text()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        await SeedNoteAsync(db, id, "prima riga");
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            var page = await OpenFirstRowAsync(s, notes);

            Named<TextBox>(page, "EditorBox").Text.Should().Be("prima riga");
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_with_the_versions_open_closes_only_the_versions()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        await SeedNoteAsync(db, id, "versione uno");
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            var page = await OpenFirstRowAsync(s, notes);
            var vm = NotesOf(page);
            await vm.ShowHistoryCommand.ExecuteAsync(vm.SelectedNote);
            await PumpAsync();
            vm.IsShowingHistory.Should().BeTrue();

            s.Shell.HandleBack().Should().BeTrue();
            await PumpAsync();

            vm.IsShowingHistory.Should().BeFalse();
            s.Shell.Today.CurrentPage.Should().BeOfType<PhoneNotePage>();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Deleting_the_note_closes_the_page_without_opening_another()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        await SeedNoteAsync(db, id, "da eliminare");
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            var page = await OpenFirstRowAsync(s, notes);
            var vm = NotesOf(page);

            Click(Named<Button>(page, "DeleteButton"));
            await PumpAsync();
            vm.IsConfirmingDelete.Should().BeTrue();

            Click(Named<Button>(page, "ConfirmDeleteButton"));
            var left = await WaitForNotesAsync(db, id, n => n.Count == 0);
            await WaitUntilAsync(() => s.Shell.Today.CurrentPage is PhoneHabitPage && !s.Shell.Today.IsNavigating);

            left.Should().BeEmpty();
            s.Shell.Today.CurrentPage.Should().BeOfType<PhoneHabitPage>();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_tab_strip_is_hidden_while_the_note_page_is_on_top()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            await TapNewNoteAsync(s, notes);

            var strip = s.Shell.Tabs.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_TabStrip");
            strip.IsVisible.Should().BeFalse();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_editor_gets_the_screen_and_stays_above_the_keyboard()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            await TapNewNoteAsync(s, notes);
            var page = NotePage(s);
            var editor = Named<TextBox>(page, "EditorBox");

            editor.Bounds.Height.Should().BeGreaterThanOrEqualTo(450);

            s.Shell.ApplyKeyboardInsetForTest(InputPaneState.Open, new Rect(0, 497, 360, 283), default);
            await PumpAsync();

            editor.Bounds.Height.Should().BeGreaterThanOrEqualTo(250);
            var bar = Named<Border>(page, "ToolbarBar");
            var barBottom = bar.TranslatePoint(new Point(0, bar.Bounds.Height), s.Window)!.Value.Y;
            barBottom.Should().BeLessThanOrEqualTo(497);
        }
        finally { s.Window.Close(); }
    }

    // ---- review di agy (2026-12-15) ----

    [AvaloniaFact]
    public async Task With_the_versions_open_the_editor_underneath_is_hidden()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        await SeedNoteAsync(db, id, "versione uno");
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            var page = await OpenFirstRowAsync(s, notes);
            var vm = NotesOf(page);

            await vm.ShowHistoryCommand.ExecuteAsync(vm.SelectedNote);
            await PumpAsync();

            Named<Control>(page, "MainPane").IsVisible.Should().BeFalse();
            vm.HideHistoryCommand.Execute(null);
            await PumpAsync();
            Named<Control>(page, "MainPane").IsVisible.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Pausing_the_app_saves_the_open_note_and_keeps_the_page()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            await TapNewNoteAsync(s, notes);

            // Bozza vuota in pausa: resta (l'utente sta ancora scrivendo).
            await s.Shell.FlushOpenNoteAsync();
            (await NotesAsync(db, id)).Should().ContainSingle();

            await TypeAsync(NotePage(s), "scritto prima della pausa");
            await s.Shell.FlushOpenNoteAsync();

            (await NotesAsync(db, id)).Should().ContainSingle().Which.BodyMd.Should().Be("scritto prima della pausa");
            s.Shell.Today.CurrentPage.Should().BeOfType<PhoneNotePage>();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_double_tap_on_new_note_creates_one_note()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            var button = Named<Button>(notes, "NewNoteButton");

            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => s.Shell.Today.CurrentPage is PhoneNotePage && !s.Shell.Today.IsNavigating);
            await PumpAsync();

            (await NotesAsync(db, id)).Should().ContainSingle();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_note_deleted_elsewhere_closes_its_page()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        await SeedNoteAsync(db, id, "altrove");
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            var page = await OpenFirstRowAsync(s, notes);
            var noteId = NotesOf(page).SelectedNote!.Id;

            using (var scope = db.Provider.CreateScope())
                await scope.ServiceProvider.GetRequiredService<INoteService>().DeleteAsync(noteId);
            await WaitUntilAsync(() => s.Shell.Today.CurrentPage is PhoneHabitPage && !s.Shell.Today.IsNavigating);

            s.Shell.Today.CurrentPage.Should().BeOfType<PhoneHabitPage>();
        }
        finally { s.Window.Close(); }
    }

    // ---- fotocamera (richiesta dell'autore, 2026-12-15): scatta e galleria sono due tocchi distinti, come nel diario ----

    private sealed class AvailableCamera : ICameraCapture
    {
        public bool IsAvailable => true;
        public Task<CameraCaptureResult> CaptureAsync(CancellationToken ct = default) =>
            Task.FromResult(new CameraCaptureResult(CameraCaptureStatus.Cancelled));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_camera_button_shows_only_when_the_device_has_a_camera(bool withCamera)
    {
        using var culture = TestCulture.Pin();
        var db = new PrivateDbHost("phonenote", sc =>
        {
            sc.AddRecordumPhoneShell();
            if (withCamera) sc.AddSingleton<ICameraCapture>(new AvailableCamera());
        });
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            var notes = await OpenNotesSectionAsync(s, id);
            await TapNewNoteAsync(s, notes);
            var page = NotePage(s);

            Named<Button>(page, "TakePhotoButton").IsVisible.Should().Be(withCamera);
            Named<Button>(page, "AddPhotoButton").IsVisible.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }
}
