using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen.Head;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Onda 5, Task 4: il foglio "A serie" (una serie alla volta, resta aperto, ■ con "Annulla") e il foglio della
/// ricaduta (Adesso / Prima… validato, nota veloce, pulsante mai rosso), aperti dalla Home senza spingere la pagina
/// (fogli.html schermi 3 e 6).</summary>
public class PhoneSeriesAndRelapseSheetTests
{
    private sealed record Shown(Window Window, PhoneShell Shell, HomeViewModel Home, UndoToastViewModel Undo, PrivateDbHost Db);

    private static PrivateDbHost NewDb() => new("phoneseries", s => s.AddRecordumPhoneShell());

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
        return new Shown(window, shell, home, undo, db);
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

    private static T? Sheet<T>(Shown s) where T : Control =>
        s.Shell.Sheet.GetVisualDescendants().OfType<T>().FirstOrDefault();

    private static Color Themed(Control c, string key) =>
        c.TryFindResource(key, c.ActualThemeVariant, out var v) && v is ISolidColorBrush b ? b.Color
            : throw new InvalidOperationException(key);

    private static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task<Guid> SeedAsync(PrivateDbHost db, HabitCase c)
    {
        using var scope = db.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        return await HabitCaseSeeds.SeedAsync(sp, c);
    }

    private static async Task<int> TodaySetsInDbAsync(PrivateDbHost db, Guid id)
    {
        using var scope = db.Provider.CreateScope();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var list = await scope.ServiceProvider.GetRequiredService<ICompletionService>().ListByHabitAsync(id);
        return list.Count(c => c.CompletedAt.Date == clock.UtcNow.UtcDateTime.Date);
    }

    private static async Task OpenFromHomeAsync<T>(Shown s, Guid id) where T : Control
    {
        await s.Home.Rows.Single(r => r.HabitNodeId == id).QuickActionCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && Sheet<T>(s) is not null);
        await PumpAsync();
    }

    // ── A serie ──────────────────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task Series_sheet_records_one_set_at_a_time_and_stays_open_until_done()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Series);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync<PhoneSeriesSheet>(s, id);
            var sheet = Sheet<PhoneSeriesSheet>(s)!;
            s.Shell.Today.StackDepth.Should().Be(1, "il foglio si apre sopra la Home");
            var before = await TodaySetsInDbAsync(db, id);
            var logged = Named<ItemsControl>(sheet, "LoggedSets");
            var listedBefore = logged.ItemCount;
            var add = Named<Button>(sheet, "AddButton");
            add.Content.Should().Be($"Aggiungi la serie {listedBefore + 1}");

            Click(add);
            await WaitUntilAsync(() => logged.ItemCount == listedBefore + 1);
            Click(add);
            await WaitUntilAsync(() => logged.ItemCount == listedBefore + 2);

            s.Shell.Sheet.IsOpen.Should().BeTrue("fra una serie e l'altra il foglio resta aperto");
            (await TodaySetsInDbAsync(db, id)).Should().Be(before + 2, "una registrazione per serie");
            add.Content.Should().Be($"Aggiungi la serie {listedBefore + 3}");
            Named<TextBlock>(sheet, "NextLabel").Text.Should().Be($"Serie {listedBefore + 3}");

            Click(Named<Button>(sheet, "DoneButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);
            s.Shell.Sheet.IsOpen.Should().BeFalse();
            s.Shell.Today.StackDepth.Should().Be(1);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Stop_in_the_series_sheet_offers_undo_inside_the_sheet_and_undo_restores_the_timer()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Series);
        using (var scope = db.Provider.CreateScope())
        {
            var clock = (PrivateDbHost.FakeClock)scope.ServiceProvider.GetRequiredService<IClock>();
            clock.Now = clock.Now.AddMinutes(-12);
            await scope.ServiceProvider.GetRequiredService<IActiveTimerService>().StartAsync(id, TimerMode.Stopwatch);
            clock.Now = clock.Now.AddMinutes(12);
        }
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync<PhoneSeriesSheet>(s, id);
            var sheet = Sheet<PhoneSeriesSheet>(s)!;
            var stop = Named<Button>(sheet, "TimerStop");
            await WaitUntilAsync(() => stop.IsEffectivelyVisible);
            stop.IsEffectivelyVisible.Should().BeTrue("il cronometro che corre sta in testa al foglio con ■");

            stop.Command!.Execute(null);
            var toast = Named<PhoneUndoToast>(sheet, "UndoToast");
            await WaitUntilAsync(() => toast.IsEffectivelyVisible);

            s.Shell.Sheet.IsOpen.Should().BeTrue("■ non chiude il foglio");
            toast.IsEffectivelyVisible.Should().BeTrue("la barra della cornice sta sotto la velatura: questa si vede");
            s.Undo.Message.Should().Contain(s.Home.Rows.Single(r => r.HabitNodeId == id).Name);
            using (var scope = db.Provider.CreateScope())
                (await scope.ServiceProvider.GetRequiredService<IActiveTimerService>().GetActiveAsync(id)).Should().BeNull();

            await s.Undo.UndoCommand.ExecuteAsync(null);
            await PumpAsync();

            using (var scope = db.Provider.CreateScope())
                (await scope.ServiceProvider.GetRequiredService<IActiveTimerService>().GetActiveAsync(id)).Should().NotBeNull(
                    "Annulla rimette il timer di prima");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    // ── Ricaduta ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task Relapse_sheet_opens_from_the_home_with_free_for_and_a_neutral_button()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Abstinence);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync<PhoneRelapseSheet>(s, id);
            var sheet = Sheet<PhoneRelapseSheet>(s)!;

            s.Shell.Today.StackDepth.Should().Be(1, "il foglio si apre sopra la Home, niente scheda");
            Named<TextBlock>(sheet, "FreeForText").Text.Should().StartWith("libero da 11");
            Named<RadioButton>(sheet, "NowOption").IsChecked.Should().BeTrue();
            Named<TextBlock>(sheet, "NowHint").Text.Should().Be("oggi alle 10:00");
            var record = Named<Button>(sheet, "RecordButton");
            record.Content.Should().Be("Segna la ricaduta");
            var bg = ((ISolidColorBrush)record.Background!).Color;
            bg.Should().Be(Themed(sheet, "Brush.Ink"), "neutro, mai rosso");
            bg.Should().NotBe(Themed(sheet, "Brush.Danger"));
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Relapse_earlier_refuses_a_future_time_and_a_time_before_the_start()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Abstinence);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync<PhoneRelapseSheet>(s, id);
            var sheet = Sheet<PhoneRelapseSheet>(s)!;
            Named<RadioButton>(sheet, "EarlierOption").IsChecked = true;
            var day = Named<Calendar>(sheet, "EarlierDay");
            var time = Named<TimePicker>(sheet, "EarlierTime");
            var error = Named<TextBlock>(sheet, "Error");

            day.SelectedDate = new DateTime(2026, 10, 28);
            time.SelectedTime = new TimeSpan(10, 5, 0);   // cinque minuti nel futuro
            Click(Named<Button>(sheet, "RecordButton"));
            await PumpAsync();
            s.Shell.Sheet.IsOpen.Should().BeTrue();
            error.Text.Should().Be(Strings.Abstinence_Error_Future);

            day.DisplayDateStart = null;
            day.SelectedDate = new DateTime(2026, 10, 17);   // il periodo è cominciato il 17 alle 10:00
            time.SelectedTime = new TimeSpan(9, 0, 0);
            Click(Named<Button>(sheet, "RecordButton"));
            await PumpAsync();
            s.Shell.Sheet.IsOpen.Should().BeTrue();
            error.Text.Should().Be(Strings.Abstinence_Error_BeforeStartTime);

            using var scope = db.Provider.CreateScope();
            (await scope.ServiceProvider.GetRequiredService<IAbstinenceService>().GetStateAsync(id)).Status
                .Should().Be(AbstinenceStatus.Abstaining, "niente è stato scritto");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Relapse_earlier_with_a_note_closes_the_period_there_and_saves_a_quick_note()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Abstinence);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync<PhoneRelapseSheet>(s, id);
            var sheet = Sheet<PhoneRelapseSheet>(s)!;
            Named<RadioButton>(sheet, "EarlierOption").IsChecked = true;
            Named<Calendar>(sheet, "EarlierDay").SelectedDate = new DateTime(2026, 10, 27);
            Named<TimePicker>(sheet, "EarlierTime").SelectedTime = new TimeSpan(21, 15, 0);
            Named<TextBox>(sheet, "NoteBox").Text = "dopo cena";

            Click(Named<Button>(sheet, "RecordButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            s.Shell.Sheet.IsOpen.Should().BeFalse("registrata, il foglio si chiude");
            using var scope = db.Provider.CreateScope();
            var state = await scope.ServiceProvider.GetRequiredService<IAbstinenceService>().GetStateAsync(id);
            state.Status.Should().Be(AbstinenceStatus.Relapsed);
            state.LastEndedAtMs.Should().Be(new DateTimeOffset(2026, 10, 27, 21, 15, 0, TimeSpan.Zero).ToUnixTimeMilliseconds());
            var notes = await scope.ServiceProvider.GetRequiredService<INoteService>().ListByHabitAsync(id);
            var note = notes.Should().ContainSingle(n => n.BodyMd == "dopo cena").Subject;
            note.Category.Should().Be(NoteCategory.Veloce);
            note.TargetDate.Should().Be(new DateOnly(2026, 10, 27));
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Relapse_cancel_closes_without_writing()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Abstinence);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync<PhoneRelapseSheet>(s, id);
            Click(Named<Button>(Sheet<PhoneRelapseSheet>(s)!, "CancelButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);

            s.Shell.Sheet.IsOpen.Should().BeFalse();
            using var scope = db.Provider.CreateScope();
            (await scope.ServiceProvider.GetRequiredService<IAbstinenceService>().GetStateAsync(id)).Status
                .Should().Be(AbstinenceStatus.Abstaining);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task On_the_habit_page_the_relapse_button_opens_the_sheet_instead_of_the_flyout()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Abstinence);
        var s = await ShowAsync(db);
        try
        {
            var row = s.Home.Rows.Single(r => r.HabitNodeId == id);
            (await s.Shell.PushHabitAsync(id, row.Name, null)).Should().NotBeNull();
            await PumpAsync();
            var command = s.Shell.GetVisualDescendants().OfType<AbstinenceCommandView>().Single();
            var lapse = Named<Button>(command, "LapseButton");
            lapse.Flyout.Should().BeNull("sul telefono la ricaduta ha il suo foglio");

            Click(lapse);
            await WaitUntilAsync(() => Sheet<PhoneRelapseSheet>(s) is not null);
            Sheet<PhoneRelapseSheet>(s).Should().NotBeNull();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    // ── Review agy del Task 4 ────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task Series_sheet_changing_day_lists_the_sets_of_the_new_day()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Series);   // registrazioni il 28 (oggi) e il 27, niente il 25
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync<PhoneSeriesSheet>(s, id);
            var sheet = Sheet<PhoneSeriesSheet>(s)!;
            var logged = Named<ItemsControl>(sheet, "LoggedSets");
            logged.ItemCount.Should().BeGreaterThan(0, "oggi c'è già una serie");
            var screen = (HabitScreenViewModel)Named<PhoneSheetDayLine>(sheet, "DayLine").DataContext!;

            await screen.SelectDayAsync(new DateOnly(2026, 10, 25));
            await WaitUntilAsync(() => logged.ItemCount == 0);

            logged.ItemCount.Should().Be(0, "il 25 non ha serie");
            Named<Button>(sheet, "AddButton").Content.Should().Be("Aggiungi la serie 1");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Series_sheet_does_not_show_the_undo_of_another_habit()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Series);
        var s = await ShowAsync(db);
        try
        {
            s.Undo.Show("Caffè", new Recordum.Presentation.ViewModels.Quick.QuickActionResult(
                Recordum.Presentation.ViewModels.Quick.QuickActionOutcomeKind.CounterIncremented,
                new Recordum.Presentation.ViewModels.Quick.CompletionUndoToken(Guid.NewGuid(), Guid.NewGuid()), TodayCount: 2));
            s.Undo.IsVisible.Should().BeTrue();

            await OpenFromHomeAsync<PhoneSeriesSheet>(s, id);

            Named<PhoneUndoToast>(Sheet<PhoneSeriesSheet>(s)!, "UndoToast").IsEffectivelyVisible.Should().BeFalse(
                "nel foglio la barra compare solo dopo il suo ■");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Relapse_sheet_on_a_home_day_before_the_start_preselects_the_start_day()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Abstinence);   // periodo dal 17 ottobre alle 10:00
        var s = await ShowAsync(db);
        try
        {
            var opening = new PhoneSheetCoordinator().OpenForHomeRowAsync(s.Shell,
                db.Provider.GetRequiredService<ISubjectScreenFactory>(), id, new DateOnly(2026, 10, 10));
            await WaitUntilAsync(() => Sheet<PhoneRelapseSheet>(s) is not null);
            await PumpAsync();
            var sheet = Sheet<PhoneRelapseSheet>(s);

            sheet.Should().NotBeNull("il foglio si apre anche se il giorno della Home è prima dell'inizio");
            Named<RadioButton>(sheet!, "EarlierOption").IsChecked.Should().BeTrue();
            Named<Calendar>(sheet!, "EarlierDay").SelectedDate.Should().Be(new DateTime(2026, 10, 17));
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Relapse_earlier_without_a_day_says_so_instead_of_doing_nothing()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedAsync(db, HabitCase.Abstinence);
        var s = await ShowAsync(db);
        try
        {
            await OpenFromHomeAsync<PhoneRelapseSheet>(s, id);
            var sheet = Sheet<PhoneRelapseSheet>(s)!;
            Named<RadioButton>(sheet, "EarlierOption").IsChecked = true;
            Named<Calendar>(sheet, "EarlierDay").SelectedDate = null;

            Click(Named<Button>(sheet, "RecordButton"));
            await PumpAsync();

            s.Shell.Sheet.IsOpen.Should().BeTrue();
            Named<TextBlock>(sheet, "Error").Text.Should().Be(Strings.Sheet_Relapse_PickDayTime);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    // ── PNG ──────────────────────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData(HabitCase.Series, "light")]
    [InlineData(HabitCase.Series, "dark")]
    [InlineData(HabitCase.Abstinence, "light")]
    [InlineData(HabitCase.Abstinence, "dark")]
    public async Task Phone_series_and_relapse_sheet_png(HabitCase c, string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb();
        var id = await SeedAsync(db, c);
        var s = await ShowAsync(db);
        try
        {
            Control sheet;
            Button main;
            if (c == HabitCase.Series)
            {
                await OpenFromHomeAsync<PhoneSeriesSheet>(s, id);
                sheet = Sheet<PhoneSeriesSheet>(s)!;
                main = Named<Button>(sheet, "AddButton");
            }
            else
            {
                await OpenFromHomeAsync<PhoneRelapseSheet>(s, id);
                sheet = Sheet<PhoneRelapseSheet>(s)!;
                main = Named<Button>(sheet, "RecordButton");
            }
            sheet.Bounds.Width.Should().BeGreaterThanOrEqualTo(300);
            var origin = sheet.TranslatePoint(new Point(0, 0), s.Window)!.Value;
            (origin.Y + sheet.Bounds.Height).Should().BeLessThanOrEqualTo(780.5, "il foglio sta tutto nello schermo");
            main.IsEffectivelyVisible.Should().BeTrue();
            main.Bounds.Width.Should().BeGreaterThanOrEqualTo(300, "il pulsante principale prende tutta la larghezza");

            ScreenshotProbeTests.Capture(s.Window, $"phone-sheet-{c.ToString().ToLowerInvariant()}-{theme}");
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
            app.RequestedThemeVariant = before;
        }
    }
}
