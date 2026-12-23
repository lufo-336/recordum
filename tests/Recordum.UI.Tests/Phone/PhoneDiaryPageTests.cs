using Avalonia.LogicalTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Text;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Controls;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen.Head;
using SkiaSharp;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Onda 5, Task 7 (Review Focus 4): il diario a tutto schermo sul telefono (<see cref="PhoneDiaryPage"/>),
/// barra Markdown sopra la tastiera, suggerimenti <c>#tag</c> da dito, protezione IME senza riscrittura riflessa su
/// <c>TextBox.Text</c>, bozza ripristinata e chiusura unica (<c>✕</c> e Indietro).</summary>
public class PhoneDiaryPageTests
{
    private sealed record Shown(Window Window, PhoneShell Shell, HomeViewModel Home, PrivateDbHost Db);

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
                bmp.Erase(SKColors.SlateBlue);
                using var data = bmp.Encode(SKEncodedImageFormat.Jpeg, 80);
                File.WriteAllBytes(path, data.ToArray());
            }
            Shots.Add(path);
            return new CameraCaptureResult(CameraCaptureStatus.Captured, path);
        }
    }

    private sealed class TrackingScope(IDisposable inner) : IDisposable
    {
        public int DisposeCount { get; private set; }
        public bool Disposed => DisposeCount > 0;
        public Action? OnDispose { get; set; }
        public void Dispose()
        {
            DisposeCount++;
            OnDispose?.Invoke();
            inner.Dispose();
        }
    }

    private sealed class TrackingFactory(ISubjectScreenFactory inner) : ISubjectScreenFactory
    {
        public List<TrackingScope> Scopes { get; } = [];

        /// <summary>Gli scope ancora vivi: dalla Home il coordinatore dei fogli crea e libera prima uno schermo-sonda
        /// (per decidere se l'abitudine ha un foglio suo), poi la cornice crea quello del diario.</summary>
        public IEnumerable<TrackingScope> Live => Scopes.Where(x => !x.Disposed);
        public SubjectScreen Create()
        {
            var real = inner.Create();
            var scope = new TrackingScope(real.Scope);
            Scopes.Add(scope);
            return real with { Scope = scope };
        }
    }

    private sealed class DiarySaveGate
    {
        public TaskCompletionSource? Gate { get; set; }
    }

    private sealed class GatedDiaryService(IDiaryService inner, DiarySaveGate control) : IDiaryService
    {
        public async ValueTask<Guid> SaveEntryAsync(Guid habitNodeId, DateOnly day, DiaryEntryDraft draft, CancellationToken ct = default)
        {
            if (control.Gate is { } gate) await gate.Task.WaitAsync(ct).ConfigureAwait(true);
            return await inner.SaveEntryAsync(habitNodeId, day, draft, ct).ConfigureAwait(true);
        }

        public async ValueTask EditEntryAsync(Guid noteId, DiaryEntryEdit edit, CancellationToken ct = default)
        {
            if (control.Gate is { } gate) await gate.Task.WaitAsync(ct).ConfigureAwait(true);
            await inner.EditEntryAsync(noteId, edit, ct).ConfigureAwait(true);
        }

        public ValueTask DeleteEntryAsync(Guid noteOrCompletionId, CancellationToken ct = default) =>
            inner.DeleteEntryAsync(noteOrCompletionId, ct);

        public ValueTask<IReadOnlyDictionary<Guid, IReadOnlyList<EntryTag>>> GetEntryTagsAsync(
            IReadOnlyCollection<Guid> noteIds, CancellationToken ct = default) =>
            inner.GetEntryTagsAsync(noteIds, ct);

        public ValueTask<Note?> GetEntryByCompletionAsync(Guid completionId, CancellationToken ct = default) =>
            inner.GetEntryByCompletionAsync(completionId, ct);

        public ValueTask<IReadOnlyDictionary<Guid, DiaryEntrySummary>> GetEntrySummariesByCompletionsAsync(
            IReadOnlyCollection<Guid> completionIds, CancellationToken ct = default) =>
            inner.GetEntrySummariesByCompletionsAsync(completionIds, ct);
    }

    private static PrivateDbHost NewDb(bool withCamera, out Func<FakeCamera?> camera, Action<IServiceCollection>? configure = null)
    {
        FakeCamera? fake = null;
        camera = () => fake;
        return new PrivateDbHost("phonediary", s =>
        {
            s.AddRecordumPhoneShell();
            if (withCamera)
                s.AddSingleton<ICameraCapture>(sp => fake ??= new FakeCamera(sp.GetRequiredService<RecordumOptions>().TempDirectory));
            configure?.Invoke(s);
        });
    }

    private static async Task<Shown> ShowAsync(PrivateDbHost db, ISubjectScreenFactory? factoryOverride = null)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var timer = db.Provider.GetRequiredService<TimerStatusBarViewModel>();
        var undo = db.Provider.GetRequiredService<UndoToastViewModel>();
        var shell = new PhoneShell(home, timer, factoryOverride ?? db.Provider.GetRequiredService<ISubjectScreenFactory>(), null, undo);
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

    // Albero logico prima del visuale: un controllo dentro uno ScrollViewer ancora nascosto (il vassoio dei #tag) non ha
    // ancora il template applicato e nell'albero visuale non c'è.
    private static T Named<T>(Visual root, string name) where T : Control =>
        ((root as Avalonia.LogicalTree.ILogical)?.GetLogicalDescendants().OfType<T>() ?? [])
            .Concat(root.GetVisualDescendants().OfType<T>())
            .First(x => x.Name == name);

    private static PhoneDiaryPage? DiaryPage(Shown s) =>
        s.Shell.Today.CurrentPage as PhoneDiaryPage;

    private static void Click(Button b)
    {
        if (b.Command is { } command)
        {
            if (command.CanExecute(b.CommandParameter)) command.Execute(b.CommandParameter);
        }
        else b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task<Guid> SeedDiaryAsync(PrivateDbHost db, string? knownTag = null)
    {
        using var scope = db.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        var id = await HabitCaseSeeds.SeedAsync(sp, HabitCase.Journal);
        await sp.GetRequiredService<IHabitUiPrefsService>().SetAsync(id, new HabitUiPrefs { JournalGesture = JournalPrimaryGesture.Diary });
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

    private static async Task<PhoneDiaryPage> OpenFromHomeAsync(Shown s, Guid id)
    {
        await s.Home.Rows.Single(r => r.HabitNodeId == id).QuickActionCommand.ExecuteAsync(null);
        await WaitUntilAsync(() =>
            DiaryPage(s) is { } p
            && !s.Shell.Today.IsNavigating
            && p.DataContext is JournalQuickEntryViewModel);
        await PumpAsync();
        return DiaryPage(s)!;
    }

    [AvaloniaFact]
    public async Task Tapping_quick_action_on_diary_journal_pushes_PhoneDiaryPage_with_serif_editor()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenFromHomeAsync(s, id);

            s.Shell.Today.StackDepth.Should().Be(2);
            s.Shell.Sheet.IsOpen.Should().BeFalse();
            NavigationPage.GetHasNavigationBar(page).Should().BeFalse();

            var box = Named<TextBox>(page, "EditorBox");
            var serif = Application.Current!.TryFindResource("Font.Serif", out var res) && res is FontFamily ff
                ? ff
                : throw new InvalidOperationException("Font.Serif not found");
            box.FontFamily.Should().Be(serif);
            page.GetVisualDescendants().OfType<DiaryEditor>().Should().BeEmpty("sul telefono niente AvaloniaEdit");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Habit_page_uses_PhoneDiarySectionView_without_DiaryEditor_and_opens_PhoneDiaryPage_on_Write_and_Edit()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db);
        try
        {
            s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
            await WaitUntilAsync(() =>
                s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true } p
                && !s.Shell.Today.IsNavigating
                && p.Content is PhoneHabitView v
                && Named<Border>(v, "SectionHost").Child is not null);
            await PumpAsync();

            var habitPage = (PhoneHabitPage)s.Shell.Today.CurrentPage!;
            var habitView = (PhoneHabitView)habitPage.Content!;
            habitView.GetVisualDescendants().OfType<DiaryEditor>().Should().BeEmpty("niente AvaloniaEdit sul telefono");
            var section = habitView.GetVisualDescendants().OfType<PhoneDiarySectionView>().Should().ContainSingle().Subject;

            // Pulsante "Scrivi la voce di oggi" nella barra in basso -> apre PhoneDiaryPage
            var commandHost = Named<Border>(habitView, "CommandHost");
            var writeBtn = Named<Button>(commandHost.Child.Should().BeOfType<JournalCommandView>().Subject, "PrimaryButton");
            Click(writeBtn);
            await WaitUntilAsync(() => DiaryPage(s) is not null && !s.Shell.Today.IsNavigating);
            await PumpAsync();

            DiaryPage(s).Should().NotBeNull();
            ((JournalQuickEntryViewModel)DiaryPage(s)!.DataContext!).EditingEntry.Should().BeNull();

            // Chiude e poi tocca "Modifica" su una voce nella sezione Diario -> apre PhoneDiaryPage in modifica
            s.Shell.HandleBack().Should().BeTrue();
            await WaitUntilAsync(() => ReferenceEquals(s.Shell.Today.CurrentPage, habitPage) && !s.Shell.Today.IsNavigating);
            await PumpAsync();

            var editBtn = section.GetVisualDescendants().OfType<Button>().First(b => b.Name == "EditButton");
            Click(editBtn);
            await WaitUntilAsync(() => DiaryPage(s) is { } dp && dp.DataContext is JournalQuickEntryViewModel { EditingEntry: not null });
            await PumpAsync();

            var diary = DiaryPage(s)!;
            var composer = (JournalQuickEntryViewModel)diary.DataContext!;
            composer.EditingEntry.Should().NotBeNull();
            Named<TextBox>(diary, "EditorBox").Text.Should().Be(composer.EditingEntry!.Text);
            Named<TextBlock>(diary, "SubtitleText").Text.Should().Contain(composer.EditingEntry.TimeDisplay);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Typing_updates_ActiveText_without_rewriting_TextBox_and_keeps_caret()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenFromHomeAsync(s, id);
            var composer = (JournalQuickEntryViewModel)page.DataContext!;
            var box = Named<TextBox>(page, "EditorBox");

            var textWrites = 0;
            box.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextBox.TextProperty) textWrites++;
            };

            box.Text = "Prima frase";
            box.CaretIndex = 5;
            await PumpAsync(3);

            textWrites.Should().Be(1, "il VM non deve riscrivere TextBox.Text di rimbalzo durante la digitazione");
            composer.ActiveText.Should().Be("Prima frase");
            box.CaretIndex.Should().Be(5);

            box.Text = "Prima bella frase";
            box.CaretIndex = 11;
            await PumpAsync(3);

            textWrites.Should().Be(2);
            composer.ActiveText.Should().Be("Prima bella frase");
            box.CaretIndex.Should().Be(11);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Tag_suggestions_appear_above_toolbar_finger_sized_and_insert_at_caret()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedDiaryAsync(db, knownTag: "lavoro");
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenFromHomeAsync(s, id);
            var box = Named<TextBox>(page, "EditorBox");

            box.Text = "Mattina intensa #la";
            box.CaretIndex = box.Text.Length;
            await PumpAsync(10);

            var tray = Named<ItemsControl>(page, "TagSuggestions");
            await WaitUntilAsync(() => tray.IsEffectivelyVisible && tray.ItemCount > 0);
            page.GetVisualDescendants().OfType<Popup>().Should().BeEmpty("i suggerimenti stanno nel vassoio, mai in un Popup");

            var first = tray.GetVisualDescendants().OfType<Button>().First();
            first.Bounds.Height.Should().BeGreaterThanOrEqualTo(44, "bersaglio da dito");
            first.Focusable.Should().BeFalse();

            var toolbar = Named<Border>(page, "ToolbarBar");
            var trayBottom = tray.TranslatePoint(new Point(0, tray.Bounds.Height), s.Window)!.Value.Y;
            var toolbarTop = toolbar.TranslatePoint(new Point(0, 0), s.Window)!.Value.Y;
            trayBottom.Should().BeLessThanOrEqualTo(toolbarTop + 0.5, "il vassoio sta sopra la barra");

            Click(first);
            await PumpAsync(5);

            box.Text.Should().Be("Mattina intensa #lavoro ");
            box.CaretIndex.Should().Be("Mattina intensa #lavoro ".Length);
            tray.IsEffectivelyVisible.Should().BeFalse();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Markdown_toolbar_buttons_edit_at_caret_and_stay_unfocusable_and_finger_sized()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedDiaryAsync(db, knownTag: "lavoro");
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenFromHomeAsync(s, id);
            var composer = (JournalQuickEntryViewModel)page.DataContext!;
            var box = Named<TextBox>(page, "EditorBox");

            var heading = Named<Button>(page, "HeadingButton");
            var bold = Named<Button>(page, "BoldButton");
            var italic = Named<Button>(page, "ItalicButton");
            var bullet = Named<Button>(page, "BulletButton");
            var hash = Named<Button>(page, "HashButton");

            foreach (var b in new[] { heading, bold, italic, bullet, hash, Named<Button>(page, "TakePhotoButton"), Named<Button>(page, "GalleryButton") })
            {
                b.Focusable.Should().BeFalse();
                b.Bounds.Height.Should().BeGreaterThanOrEqualTo(44);
            }

            box.Text = "ciao mondo";
            box.SelectionStart = 5;
            box.SelectionEnd = 10;
            Click(bold);
            await PumpAsync(3);
            box.Text.Should().Be("ciao **mondo**");
            box.SelectionStart.Should().Be(7);
            box.SelectionEnd.Should().Be(12);
            composer.ActiveText.Should().Be("ciao **mondo**");

            Click(bold);
            await PumpAsync(3);
            box.Text.Should().Be("ciao mondo");
            box.SelectionStart.Should().Be(5);
            box.SelectionEnd.Should().Be(10);

            Click(bold);
            await PumpAsync(3);
            box.Text.Should().Be("ciao **mondo**");

            box.SelectionStart = 0;
            box.SelectionEnd = 0;
            Click(heading);
            await PumpAsync(3);
            box.Text.Should().Be("# ciao **mondo**");

            box.Text = "voce";
            box.SelectionStart = 4;
            box.SelectionEnd = 4;
            Click(bullet);
            await PumpAsync(3);
            box.Text.Should().Be("- voce");

            box.Text = "nota";
            box.SelectionStart = 4;
            box.SelectionEnd = 4;
            Click(hash);
            await PumpAsync(5);
            box.Text.Should().Be("nota #");
            box.CaretIndex.Should().Be(6);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Camera_button_inserts_photo_reference_and_Save_persists_entry_and_closes()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out var camera);
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var before = (await NotesAsync(db, id)).Count;
            var page = await OpenFromHomeAsync(s, id);
            var composer = (JournalQuickEntryViewModel)page.DataContext!;
            var box = Named<TextBox>(page, "EditorBox");

            box.Text = "Passeggiata al parco";
            box.CaretIndex = box.Text.Length;
            await PumpAsync(3);

            Click(Named<Button>(page, "TakePhotoButton"));
            await WaitUntilAsync(() => composer.PendingPhotos.Count == 1 && !composer.IsInserting);
            await PumpAsync(5);

            var photo = composer.PendingPhotos.Single();
            var expectedRef = PhotoRefs.Format(photo.Id, photo.Filename);
            box.Text.Should().Contain(expectedRef);
            File.Exists(camera()!.Shots.Single()).Should().BeFalse("la copia temporanea va cancellata dopo l'import");

            Click(Named<Button>(page, "SaveButton"));
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 1);

            s.Shell.Today.StackDepth.Should().Be(1);
            var notes = await NotesAsync(db, id);
            notes.Should().HaveCount(before + 1);
            var saved = notes.Single(n => n.BodyMd.Contains("Passeggiata al parco", StringComparison.Ordinal));
            (await AttachmentsAsync(db, saved.Id)).Should().Be(1);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Closing_new_draft_flushes_without_dialog_and_reopening_restores_it()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenFromHomeAsync(s, id);
            Named<TextBox>(page, "EditorBox").Text = "Bozza da ritrovare";
            await PumpAsync(3);

            Click(Named<Button>(page, "CloseButton"));
            // Fine della navigazione, non solo della pila: durante l'animazione di chiusura un nuovo tocco è ignorato.
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 1 && !s.Shell.Today.IsNavigating);

            s.Shell.Sheet.IsOpen.Should().BeFalse("una bozza nuova chiude senza dialog");
            using (var scope = db.Provider.CreateScope())
            {
                var raw = await scope.ServiceProvider.GetRequiredService<IAppSettingService>()
                    .GetAsync("diary.draft." + id.ToString("N"));
                raw.Should().Contain("Bozza da ritrovare");
            }

            var reopened = await OpenFromHomeAsync(s, id);
            Named<TextBox>(reopened, "EditorBox").Text.Should().Be("Bozza da ritrovare");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Closing_with_unsaved_edit_changes_asks_confirmation_via_both_CloseButton_and_HandleBack()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db);
        try
        {
            // Apri la pagina abitudine e poi Modifica sulla prima voce
            s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
            await WaitUntilAsync(() =>
                s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true } p
                && !s.Shell.Today.IsNavigating
                && p.Content is PhoneHabitView v
                && Named<Border>(v, "SectionHost").Child is not null);
            await PumpAsync();

            var habitPage = (PhoneHabitPage)s.Shell.Today.CurrentPage!;
            var section = ((PhoneHabitView)habitPage.Content!).GetVisualDescendants().OfType<PhoneDiarySectionView>().Single();
            Click(section.GetVisualDescendants().OfType<Button>().First(b => b.Name == "EditButton"));
            await WaitUntilAsync(() => DiaryPage(s) is { DataContext: JournalQuickEntryViewModel { EditingEntry: not null } });
            await PumpAsync();

            var diary = DiaryPage(s)!;
            var composer = (JournalQuickEntryViewModel)diary.DataContext!;
            var original = composer.EditingEntry!.Text;
            var box = Named<TextBox>(diary, "EditorBox");
            box.Text = original + " modificata";
            await PumpAsync(5);
            composer.EditingEntry.HasChanges.Should().BeTrue();

            // 1. Tocco su X -> chiede conferma; Annulla lascia la pagina aperta e i cambi intatti
            Click(Named<Button>(diary, "CloseButton"));
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen);
            var cancelBtn = s.Shell.Sheet.GetVisualDescendants().OfType<Button>()
                .Single(b => Equals(b.Content, Strings.Dialog_Cancel));
            Click(cancelBtn);
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);
            await PumpAsync(5);

            DiaryPage(s).Should().BeSameAs(diary);
            box.Text.Should().Be(original + " modificata");

            // 2. Indietro -> stesso percorso: Scarta chiude la pagina senza salvare
            s.Shell.HandleBack().Should().BeTrue();
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen);
            var discardBtn = s.Shell.Sheet.GetVisualDescendants().OfType<Button>()
                .Single(b => Equals(b.Content, Strings.Confirm_Discard));
            Click(discardBtn);
            await WaitUntilAsync(() => ReferenceEquals(s.Shell.Today.CurrentPage, habitPage) && !s.Shell.Today.IsNavigating);

            composer.EditingEntry.Should().BeNull();
            (await NotesAsync(db, id)).Should().Contain(n => n.BodyMd == original);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    private static Border TabStrip(Shown s) =>
        s.Shell.Tabs.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_TabStrip");

    [AvaloniaFact]
    public async Task The_tab_bar_hides_under_the_full_screen_diary_and_comes_back_after_closing()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db);
        try
        {
            TabStrip(s).IsVisible.Should().BeTrue("sulla Home la barra delle schede c'è");
            var page = await OpenFromHomeAsync(s, id);
            TabStrip(s).IsVisible.Should().BeFalse("il diario è a tutto schermo (cornice.html, schermo 4)");

            Click(Named<Button>(page, "CloseButton"));
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 1 && !s.Shell.Today.IsNavigating);

            TabStrip(s).IsVisible.Should().BeTrue("chiuso il diario la barra torna");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task The_tab_bar_hides_while_the_keyboard_is_open_on_any_page()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        await SeedDiaryAsync(db);
        var s = await ShowAsync(db);
        try
        {
            s.Shell.ApplyKeyboardInsetForTest(InputPaneState.Open, new Rect(0, 497, 360, 283));
            await PumpAsync(5);
            TabStrip(s).IsVisible.Should().BeFalse("con la tastiera aperta la barra delle schede non ruba spazio (TEL5-4)");

            s.Shell.ApplyKeyboardInsetForTest(InputPaneState.Closed, default);
            await PumpAsync(5);
            TabStrip(s).IsVisible.Should().BeTrue();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task The_shell_keyboard_margin_leaves_out_the_safe_bottom_the_pages_already_pad()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        await SeedDiaryAsync(db);
        var s = await ShowAsync(db);
        try
        {
            s.Shell.ApplyKeyboardInsetForTest(InputPaneState.Open, new Rect(0, 497, 360, 283), new Thickness(0, 27, 0, 75));
            await PumpAsync(5);
            s.Shell.NavigationHost.Margin.Should().Be(new Thickness(0, 0, 0, 208),
                "la TabbedPage mette già i 75 del bordo sicuro: contarli anche qui lascia una fascia vuota sopra la tastiera (TEL5-14)");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Keyboard_inset_applies_once_and_places_toolbar_and_tag_tray_above_keyboard()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var id = await SeedDiaryAsync(db, knownTag: "lavoro");
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenFromHomeAsync(s, id);
            var box = Named<TextBox>(page, "EditorBox");
            box.Text = "Sera tranquilla #la";
            box.CaretIndex = box.Text.Length;
            await WaitUntilAsync(() => Named<ItemsControl>(page, "TagSuggestions").IsEffectivelyVisible);

            // Simula la tastiera su PhoneShell (360 x 780, tastiera da Y=497 in giù -> 283 DIP).
            s.Shell.ApplyKeyboardInsetForTest(InputPaneState.Open, new Rect(0, 497, 360, 283));
            await PumpAsync(10);

            var navHost = s.Shell.GetVisualDescendants().OfType<PageNavigationHost>().Single();
            navHost.Margin.Bottom.Should().Be(283, "un solo KeyboardInsetTracker nella cornice, nessuna doppia sottrazione");

            var toolbar = Named<Border>(page, "ToolbarBar");
            var tray = Named<ItemsControl>(page, "TagSuggestions");
            var toolbarTop = toolbar.TranslatePoint(new Point(0, 0), s.Window)!.Value.Y;
            var toolbarBottom = toolbar.TranslatePoint(new Point(0, toolbar.Bounds.Height), s.Window)!.Value.Y;
            var trayBottom = tray.TranslatePoint(new Point(0, tray.Bounds.Height), s.Window)!.Value.Y;

            toolbarBottom.Should().BeLessThanOrEqualTo(497.5, "la barra sta sopra la tastiera");
            trayBottom.Should().BeLessThanOrEqualTo(toolbarTop + 0.5, "i #tag stanno subito sopra la barra");
            box.Bounds.Height.Should().BeGreaterThan(40, "l'area di testo resta visibile senza doppio vuoto");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData("light", false)]
    [InlineData("dark", false)]
    [InlineData("light", true)]
    [InlineData("dark", true)]
    public async Task Phone_diary_page_png(string theme, bool withKeyboard)
    {
        using var culture = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb(withCamera: true, out _);
        var id = await SeedDiaryAsync(db, knownTag: "cibo");
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenFromHomeAsync(s, id);
            var box = Named<TextBox>(page, "EditorBox");
            box.Text = "# Una giornata lenta\nStamattina niente sveglia. Ho letto fino a tardi e poi una passeggiata.\n\nDa ricordare: il pane di segale. #ci";
            box.CaretIndex = box.Text.Length;
            if (withKeyboard)
            {
                s.Shell.ApplyKeyboardInsetForTest(InputPaneState.Open, new Rect(0, 497, 360, 283));
                await WaitUntilAsync(() => Named<ItemsControl>(page, "TagSuggestions").IsEffectivelyVisible);
            }
            await PumpAsync();

            var toolbar = Named<Border>(page, "ToolbarBar");
            toolbar.IsEffectivelyVisible.Should().BeTrue();
            var bottomLimit = withKeyboard ? 497.5 : 780.5;
            toolbar.TranslatePoint(new Point(0, toolbar.Bounds.Height), s.Window)!.Value.Y.Should().BeLessThanOrEqualTo(bottomLimit);
            Named<Button>(page, "SaveButton").IsEffectivelyVisible.Should().BeTrue();

            var suffix = withKeyboard ? "kb-" : string.Empty;
            ScreenshotProbeTests.Capture(s.Window, $"phone-diary-{suffix}{theme}");
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
            app.RequestedThemeVariant = before;
        }
    }

    [AvaloniaFact]
    public async Task Closing_while_camera_capture_is_in_flight_cancels_acquisition_and_clears_edit_before_flushing()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out var camera);
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db);
        try
        {
            s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
            await WaitUntilAsync(() =>
                s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true } p
                && !s.Shell.Today.IsNavigating
                && p.Content is PhoneHabitView v
                && Named<Border>(v, "SectionHost").Child is not null);
            await PumpAsync();

            var habitPage = (PhoneHabitPage)s.Shell.Today.CurrentPage!;
            var section = ((PhoneHabitView)habitPage.Content!).GetVisualDescendants().OfType<PhoneDiarySectionView>().Single();
            Click(section.GetVisualDescendants().OfType<Button>().First(b => b.Name == "EditButton"));
            await WaitUntilAsync(() => DiaryPage(s) is { DataContext: JournalQuickEntryViewModel { EditingEntry: not null } });
            await PumpAsync();

            var diary = DiaryPage(s)!;
            var composer = (JournalQuickEntryViewModel)diary.DataContext!;
            Named<TextBox>(diary, "EditorBox").Text = composer.EditingEntry!.Text + " con foto";
            await PumpAsync(3);

            camera()!.Gate = new TaskCompletionSource();
            Click(Named<Button>(diary, "TakePhotoButton"));
            await WaitUntilAsync(() => composer.IsInserting);

            Click(Named<Button>(diary, "CloseButton"));
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen);
            var discardBtn = s.Shell.Sheet.GetVisualDescendants().OfType<Button>()
                .Single(b => Equals(b.Content, Strings.Confirm_Discard));
            Click(discardBtn);
            await WaitUntilAsync(() => ReferenceEquals(s.Shell.Today.CurrentPage, habitPage) && !s.Shell.Today.IsNavigating);

            camera()!.WasCancelled.Should().BeTrue("la chiusura annulla prima il token della pagina");
            composer.IsInserting.Should().BeFalse();
            composer.EditingEntry.Should().BeNull("la modifica scartata deve chiudersi dopo la fine dell'acquisizione");
            diary.IsDisposed.Should().BeTrue();
            using var scope = db.Provider.CreateScope();
            var raw = await scope.ServiceProvider.GetRequiredService<IAppSettingService>()
                .GetAsync("diary.draft." + id.ToString("N"));
            raw.Should().BeNullOrEmpty("la modifica scartata non va salvata in bozza");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Closing_new_draft_while_camera_capture_is_in_flight_waits_for_acquisition_before_disposing_scope()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out var camera);
        var factory = new TrackingFactory(db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db, factory);
        try
        {
            var page = await OpenFromHomeAsync(s, id);
            var composer = (JournalQuickEntryViewModel)page.DataContext!;
            var scope = factory.Live.Should().ContainSingle().Subject;
            var events = new List<string>();
            composer.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(JournalQuickEntryViewModel.IsInserting) && !composer.IsInserting)
                    events.Add("InsertingFinished");
            };
            scope.OnDispose = () => events.Add("ScopeDisposed");

            Named<TextBox>(page, "EditorBox").Text = "Bozza durante scatto";
            await PumpAsync(3);

            camera()!.Gate = new TaskCompletionSource();
            Click(Named<Button>(page, "TakePhotoButton"));
            await WaitUntilAsync(() => composer.IsInserting);

            s.Shell.HandleBack().Should().BeTrue();
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 1 && !s.Shell.Today.IsNavigating);

            camera()!.WasCancelled.Should().BeTrue();
            composer.IsInserting.Should().BeFalse();
            scope.DisposeCount.Should().Be(1);
            events.Should().ContainInOrder("InsertingFinished", "ScopeDisposed");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Close_and_Back_are_ignored_while_save_is_in_flight_and_double_tap_on_Close_closes_once()
    {
        using var culture = TestCulture.Pin();
        var saveGate = new DiarySaveGate();
        var db = NewDb(withCamera: true, out _, s =>
        {
            s.AddSingleton(saveGate);
            s.AddScoped<Recordum.Data.Services.DiaryService>();
            s.AddScoped<IDiaryService>(sp => new GatedDiaryService(
                sp.GetRequiredService<Recordum.Data.Services.DiaryService>(),
                sp.GetRequiredService<DiarySaveGate>()));
        });
        var factory = new TrackingFactory(db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db, factory);
        try
        {
            var page = await OpenFromHomeAsync(s, id);
            var composer = (JournalQuickEntryViewModel)page.DataContext!;
            var scope1 = factory.Live.Should().ContainSingle().Subject;
            Named<TextBox>(page, "EditorBox").Text = "Voce in salvataggio";
            await PumpAsync(3);

            saveGate.Gate = new TaskCompletionSource();
            Click(Named<Button>(page, "SaveButton"));
            await WaitUntilAsync(() => composer.IsSaving);

            var closeBtn = Named<Button>(page, "CloseButton");
            var saveBtn = Named<Button>(page, "SaveButton");
            closeBtn.IsEnabled.Should().BeFalse();
            saveBtn.IsEnabled.Should().BeFalse();
            Named<TextBox>(page, "EditorBox").IsReadOnly.Should().BeTrue();

            s.Shell.HandleBack().Should().BeTrue();
            Click(closeBtn);
            Click(saveBtn);
            await PumpAsync(5);

            DiaryPage(s).Should().BeSameAs(page, "✕ e Indietro non devono chiudere a metà salvataggio");
            scope1.Disposed.Should().BeFalse("lo scope non va liberato mentre il salvataggio è in corso");
            s.Shell.Sheet.IsOpen.Should().BeFalse();
            composer.ErrorMessage.Should().BeNull();

            saveGate.Gate.SetResult();
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 1 && !s.Shell.Today.IsNavigating);

            scope1.DisposeCount.Should().Be(1);
            (await NotesAsync(db, id)).Should().Contain(n => n.BodyMd.Contains("Voce in salvataggio", StringComparison.Ordinal));

            // Doppio tocco su ✕: una sola chiusura e un solo Dispose dello scope.
            var page2 = await OpenFromHomeAsync(s, id);
            var scope2 = factory.Live.Should().ContainSingle().Subject;
            scope2.Should().NotBeSameAs(scope1);
            var closeRequests = 0;
            page2.CloseRequested += (_, _) => closeRequests++;
            Named<TextBox>(page2, "EditorBox").Text = "Doppio tocco";
            await PumpAsync(3);

            var closeBtn2 = Named<Button>(page2, "CloseButton");
            Click(closeBtn2);
            Click(closeBtn2);
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 1 && !s.Shell.Today.IsNavigating);

            closeRequests.Should().Be(1);
            scope2.DisposeCount.Should().Be(1);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Closing_diary_opened_from_habit_page_does_not_dispose_habit_scope_and_keeps_habit_page_usable()
    {
        using var culture = TestCulture.Pin();
        var db = NewDb(withCamera: true, out _);
        var factory = new TrackingFactory(db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var id = await SeedDiaryAsync(db);
        var s = await ShowAsync(db, factory);
        try
        {
            s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
            await WaitUntilAsync(() =>
                s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true } p
                && !s.Shell.Today.IsNavigating
                && p.Content is PhoneHabitView v
                && Named<Border>(v, "SectionHost").Child is not null);
            await PumpAsync();

            var habitPage = (PhoneHabitPage)s.Shell.Today.CurrentPage!;
            var habitView = (PhoneHabitView)habitPage.Content!;
            var habitScope = factory.Scopes.Should().ContainSingle().Subject;

            var commandHost = Named<Border>(habitView, "CommandHost");
            var writeBtn = Named<Button>(commandHost.Child.Should().BeOfType<JournalCommandView>().Subject, "PrimaryButton");
            Click(writeBtn);
            await WaitUntilAsync(() => DiaryPage(s) is not null && !s.Shell.Today.IsNavigating);
            await PumpAsync();

            var firstDiary = DiaryPage(s)!;
            factory.Scopes.Should().ContainSingle("il diario riusa lo scope della pagina abitudine");
            Named<TextBox>(firstDiary, "EditorBox").Text = "Voce dalla pagina abitudine";
            await PumpAsync(3);
            Click(Named<Button>(firstDiary, "SaveButton"));
            await WaitUntilAsync(() => ReferenceEquals(s.Shell.Today.CurrentPage, habitPage) && !s.Shell.Today.IsNavigating);

            firstDiary.IsDisposed.Should().BeTrue();
            habitPage.IsDisposed.Should().BeFalse();
            habitScope.Disposed.Should().BeFalse("ownsScreen: false non deve liberare lo schermo della pagina sotto");
            habitPage.Subject.Screen.HasNode.Should().BeTrue();

            // La pagina dell'abitudine resta usabile: riapre il diario e lo richiude senza intaccare lo scope sotto.
            Click(writeBtn);
            await WaitUntilAsync(() => DiaryPage(s) is not null && !s.Shell.Today.IsNavigating);
            await PumpAsync();
            var secondDiary = DiaryPage(s)!;
            secondDiary.Should().NotBeSameAs(firstDiary);
            Click(Named<Button>(secondDiary, "CloseButton"));
            await WaitUntilAsync(() => ReferenceEquals(s.Shell.Today.CurrentPage, habitPage) && !s.Shell.Today.IsNavigating);

            secondDiary.IsDisposed.Should().BeTrue();
            habitScope.Disposed.Should().BeFalse();

            // Solo chiudendo la pagina dell'abitudine si libera il suo scope.
            s.Shell.HandleBack().Should().BeTrue();
            await WaitUntilAsync(() => s.Shell.Today.StackDepth == 1 && !s.Shell.Today.IsNavigating);
            habitScope.DisposeCount.Should().Be(1);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }
}
