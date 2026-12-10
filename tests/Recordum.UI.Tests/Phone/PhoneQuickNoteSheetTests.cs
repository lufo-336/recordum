using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using SkiaSharp;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Onda 5, Task 6: il foglio "Nota veloce con le foto" (fogli.html schermo 7). Un diario col gesto Nota veloce
/// si apre dalla Home in un foglio, senza spingere la pagina; "Scatta" c'è solo con una fotocamera; i suggerimenti dei
/// #tag stanno dentro il foglio (non in un Popup che finirebbe sotto la tastiera) e sono a misura di dito.</summary>
public class PhoneQuickNoteSheetTests
{
    private sealed record Shown(Window Window, PhoneShell Shell, HomeViewModel Home, PrivateDbHost Db);

    /// <summary>Fotocamera finta: ogni scatto è un JPEG vero in TempDirectory, come la copia di AndroidCameraCapture.</summary>
    private sealed class FakeCamera(string tempDirectory) : ICameraCapture
    {
        public bool IsAvailable => true;
        public List<string> Shots { get; } = [];
        public TaskCompletionSource? Gate { get; set; }
        public bool WasCancelled { get; private set; }

        public async Task<CameraCaptureResult> CaptureAsync(CancellationToken ct = default)
        {
            if (Gate is { } gate)
            {
                try { await gate.Task.WaitAsync(ct).ConfigureAwait(true); }
                catch (OperationCanceledException) { WasCancelled = true; throw; }
            }
            Directory.CreateDirectory(tempDirectory);
            var path = Path.Combine(tempDirectory, $"cam-{Guid.NewGuid():N}.jpg");
            using (var bmp = new SKBitmap(32, 24))
            {
                bmp.Erase(SKColors.OliveDrab);
                using var data = bmp.Encode(SKEncodedImageFormat.Jpeg, 80);
                File.WriteAllBytes(path, data.ToArray());
            }
            Shots.Add(path);
            return new CameraCaptureResult(CameraCaptureStatus.Captured, path);
        }
    }

    private static PrivateDbHost NewDb(bool withCamera, out Func<FakeCamera?> camera)
    {
        FakeCamera? fake = null;
        camera = () => fake;
        return new PrivateDbHost("phonequicknote", s =>
        {
            s.AddRecordumPhoneShell();
            if (withCamera)
                s.AddSingleton<ICameraCapture>(sp => fake ??= new FakeCamera(sp.GetRequiredService<RecordumOptions>().TempDirectory));
        });
    }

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
        return new Shown(window, shell, home, db);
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

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);

    private static PhoneQuickNoteSheet? Sheet(Shown s) =>
        s.Shell.Sheet.GetVisualDescendants().OfType<PhoneQuickNoteSheet>().FirstOrDefault();

    /// <summary>Alzare ClickEvent non esegue il Command del pulsante (lo fa solo OnClick): con un Command lo si esegue,
    /// rispettando CanExecute come un tocco vero.</summary>
    private static void Click(Button b)
    {
        if (b.Command is { } command)
        {
            if (command.CanExecute(b.CommandParameter)) command.Execute(b.CommandParameter);
        }
        else b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task<Guid> SeedJournalAsync(PrivateDbHost db, JournalPrimaryGesture gesture, string? knownTag = null)
    {
        using var scope = db.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        var id = await HabitCaseSeeds.SeedAsync(sp, HabitCase.Journal);
        await sp.GetRequiredService<IHabitUiPrefsService>().SetAsync(id, new HabitUiPrefs { JournalGesture = gesture });
        if (knownTag is not null) await sp.GetRequiredService<ITagService>().CreateAsync(new Tag { Name = knownTag });
        return id;
    }

    private static async Task<IReadOnlyList<Note>> NotesAsync(PrivateDbHost db, Guid id)
    {
        using var scope = db.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<INoteService>().ListByHabitAsync(id);
    }

    private static async Task<int> AttachmentsAsync(PrivateDbHost db, Guid noteId)
    {
        using var scope = db.Provider.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IAttachmentService>().ListByNoteAsync(noteId, default)).Count;
    }

    private static async Task OpenFromHomeAsync(Shown s, Guid id)
    {
        await s.Home.Rows.Single(r => r.HabitNodeId == id).QuickActionCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && Sheet(s) is not null);
        await PumpAsync();
    }

    [AvaloniaFact]
    public async Task A_quick_note_journal_opens_its_sheet_over_the_home()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedJournalAsync(db, JournalPrimaryGesture.QuickNote);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);

            Sheet(s).Should().NotBeNull();
            s.Shell.Today.StackDepth.Should().Be(1, "il foglio si apre sopra la Home, senza la pagina dell'abitudine");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task A_diary_gesture_journal_still_opens_the_page()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedJournalAsync(db, JournalPrimaryGesture.Diary);
        var s = await ShowAsync(db);
        try
        {
            await s.Home.Rows.Single(r => r.HabitNodeId == id).QuickActionCommand.ExecuteAsync(null);
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 2);

            s.Shell.Today.StackDepth.Should().Be(2, "il gesto Diario apre la pagina (il diario a tutto schermo è il Task 7)");
            s.Shell.Sheet.IsOpen.Should().BeFalse();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Take_photo_is_there_only_with_a_camera(bool withCamera)
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera, out _);
        var id = await SeedJournalAsync(db, JournalPrimaryGesture.QuickNote);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            var sheet = Sheet(s)!;

            Named<Button>(sheet, "TakePhotoButton").IsEffectivelyVisible.Should().Be(withCamera);
            var gallery = Named<Button>(sheet, "GalleryButton");
            gallery.IsEffectivelyVisible.Should().BeTrue("la galleria c'è sempre");
            gallery.Bounds.Height.Should().BeGreaterThanOrEqualTo(44, "bersaglio da dito");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task A_shot_shows_as_a_thumbnail_and_save_records_the_note_with_the_photo_and_closes()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out var camera);
        var id = await SeedJournalAsync(db, JournalPrimaryGesture.QuickNote);
        var s = await ShowAsync(db);
        try
        {
            var before = (await NotesAsync(db, id)).Count;
            await OpenFromHomeAsync(s, id);
            var sheet = Sheet(s)!;
            Named<TextBox>(sheet, "DraftBox").Text = "Pranzo: risotto ai funghi";
            await PumpAsync(5);

            Click(Named<Button>(sheet, "TakePhotoButton"));
            var thumbs = Named<ItemsControl>(sheet, "PendingPhotosList");
            await WaitUntilAsync(() => thumbs.ItemCount == 1);
            thumbs.ItemCount.Should().Be(1, "errore del foglio: {0}", Named<TextBlock>(sheet, "ErrorText").Text);
            File.Exists(camera()!.Shots.Single()).Should().BeFalse("lo scatto in chiaro non resta in TempDirectory");

            Click(Named<Button>(sheet, "SaveButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            s.Shell.Sheet.IsOpen.Should().BeFalse("Salva chiude il foglio");
            var notes = await NotesAsync(db, id);
            notes.Should().HaveCount(before + 1);
            var saved = notes.Single(n => n.BodyMd.Contains("risotto", StringComparison.Ordinal));
            (await AttachmentsAsync(db, saved.Id)).Should().Be(1, "la foto scattata è nella nota");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Tag_suggestions_live_inside_the_sheet_are_finger_sized_and_insert_on_tap()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedJournalAsync(db, JournalPrimaryGesture.QuickNote, knownTag: "pranzo");
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            var sheet = Sheet(s)!;
            var box = Named<TextBox>(sheet, "DraftBox");
            box.Text = "Oggi #pra";
            box.CaretIndex = box.Text.Length;
            await PumpAsync(10);

            var tray = Named<ItemsControl>(sheet, "TagSuggestions");
            await WaitUntilAsync(() => tray.IsEffectivelyVisible && tray.ItemCount > 0);
            tray.IsEffectivelyVisible.Should().BeTrue();
            sheet.GetVisualDescendants().OfType<Popup>().Should().BeEmpty("un Popup verso il basso finirebbe sotto la tastiera");
            var first = tray.GetVisualDescendants().OfType<Button>().First();
            first.Bounds.Height.Should().BeGreaterThanOrEqualTo(44, "bersaglio da dito");

            Click(first);
            await PumpAsync(5);

            box.Text.Should().Be("Oggi #pranzo ");
            box.CaretIndex.Should().Be("Oggi #pranzo ".Length, "il cursore è subito dopo il tag inserito");
            first.Focusable.Should().BeFalse("il tocco sul suggerimento non toglie il fuoco a DraftBox");
            tray.IsEffectivelyVisible.Should().BeFalse("scelto il tag, il vassoio si chiude");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task On_the_habit_page_RecordButton_opens_the_sheet_and_tag_suggestions_keep_working()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedJournalAsync(db, JournalPrimaryGesture.QuickNote, knownTag: "pranzo");
        var s = await ShowAsync(db);
        try
        {
            s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
            await WaitUntilAsync(() =>
                s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true } page
                && !s.Shell.Today.IsNavigating
                && page.Subject.Screen.Case is not null
                && page.Content is PhoneHabitView view
                && Named<Border>(view, "SectionHost").Child is not null);
            await PumpAsync();

            var habitView = ((PhoneHabitPage)s.Shell.Today.CurrentPage!).Content.Should().BeOfType<PhoneHabitView>().Subject;
            var record = Named<Button>(habitView, "RecordButton");
            record.IsEffectivelyVisible.Should().BeTrue();
            Click(record);
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && Sheet(s) is not null);
            await PumpAsync();

            var sheet = Sheet(s)!;
            var box = Named<TextBox>(sheet, "DraftBox");
            box.Text = "Oggi #pra";
            box.CaretIndex = box.Text.Length;
            await PumpAsync(10);

            var tray = Named<ItemsControl>(sheet, "TagSuggestions");
            await WaitUntilAsync(() => tray.IsEffectivelyVisible && tray.ItemCount > 0);
            tray.IsEffectivelyVisible.Should().BeTrue("la vista Diario sotto non azzera i suggerimenti del foglio");

            Click(tray.GetVisualDescendants().OfType<Button>().First());
            await PumpAsync(5);

            box.Text.Should().Be("Oggi #pranzo ");
            box.CaretIndex.Should().Be("Oggi #pranzo ".Length);
            tray.IsEffectivelyVisible.Should().BeFalse();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Empty_save_keeps_sheet_open_and_buttons_disable_and_cancel_on_close_while_capturing()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out var camera);
        var id = await SeedJournalAsync(db, JournalPrimaryGesture.QuickNote);
        var s = await ShowAsync(db);
        try
        {
            var before = (await NotesAsync(db, id)).Count; // il diario di prova ha già le sue voci
            await OpenFromHomeAsync(s, id);
            var sheet = Sheet(s)!;
            var save = Named<Button>(sheet, "SaveButton");
            var take = Named<Button>(sheet, "TakePhotoButton");
            var gallery = Named<Button>(sheet, "GalleryButton");

            Click(save);
            await PumpAsync(5);
            s.Shell.Sheet.IsOpen.Should().BeTrue("Salva a vuoto non chiude il foglio");
            Named<TextBlock>(sheet, "ErrorText").IsEffectivelyVisible.Should().BeTrue();
            (await NotesAsync(db, id)).Should().HaveCount(before, "Salva a vuoto non scrive niente");

            camera()!.Gate = new TaskCompletionSource();
            Click(take);
            await WaitUntilAsync(() => !save.IsEnabled);

            save.IsEnabled.Should().BeFalse();
            take.IsEnabled.Should().BeFalse();
            gallery.IsEnabled.Should().BeFalse();

            s.Shell.Sheet.Close(null);
            await WaitUntilAsync(() => camera()!.WasCancelled);
            await PumpAsync(5);

            camera()!.WasCancelled.Should().BeTrue("la chiusura del foglio annulla lo scatto in corso");
            camera()!.Shots.Should().BeEmpty();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_quick_note_sheet_png(string theme)
    {
        using var culture = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb(withCamera: true, out _);
        var id = await SeedJournalAsync(db, JournalPrimaryGesture.QuickNote);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync(s, id);
            var sheet = Sheet(s)!;
            Named<TextBox>(sheet, "DraftBox").Text = "Pranzo: risotto ai funghi, insalata.";
            Click(Named<Button>(sheet, "TakePhotoButton"));
            var thumbs = Named<ItemsControl>(sheet, "PendingPhotosList");
            await WaitUntilAsync(() => thumbs.ItemCount == 1);
            await PumpAsync();

            sheet.Bounds.Width.Should().BeGreaterThanOrEqualTo(300);
            var origin = sheet.TranslatePoint(new Point(0, 0), s.Window)!.Value;
            (origin.Y + sheet.Bounds.Height).Should().BeLessThanOrEqualTo(780.5, "il foglio sta tutto nello schermo");
            var save = Named<Button>(sheet, "SaveButton");
            save.IsEffectivelyVisible.Should().BeTrue();
            save.Bounds.Width.Should().BeGreaterThanOrEqualTo(300, "il pulsante principale prende tutta la larghezza");
            Named<Button>(sheet, "TakePhotoButton").Content.Should().NotBeNull();

            ScreenshotProbeTests.Capture(s.Window, $"phone-sheet-quicknote-{theme}");
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
            app.RequestedThemeVariant = before;
        }
    }
}
