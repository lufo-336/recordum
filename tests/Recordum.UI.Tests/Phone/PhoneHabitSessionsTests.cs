using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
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

/// <summary>Onda 5, Task 6 parte B (P1 + foglio sessione TEL5-2/3/5): pagina P1 per contatori a sessioni sul
/// telefono, cifre in testa su una riga, scheda «Oggi» con elenco e 2 settimane, barra +1 / ▶ Inizia / ■ Ferma,
/// foglio «Correggi / Nuova sessione» e barra delle schede alta 40 px.</summary>
public class PhoneHabitSessionsTests
{
    private sealed record Shown(Window Window, PhoneShell Shell, HomeViewModel Home, PrivateDbHost Db);

    private static PrivateDbHost NewDb() => new("phonehabitsessions", s => s.AddRecordumPhoneShell());

    private static async Task<Shown> ShowAsync(PrivateDbHost db)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var timer = db.Provider.GetRequiredService<TimerStatusBarViewModel>();
        var undo = db.Provider.GetRequiredService<UndoToastViewModel>();
        var shell = new PhoneShell(home, timer, db.Provider.GetRequiredService<ISubjectScreenFactory>(), null, undo);
        db.Provider.GetRequiredService<PhoneNavigator>().Shell = shell;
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

    private static async Task<PhoneHabitView> OpenHabitAsync(Shown s, Guid id)
    {
        s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
        await WaitUntilAsync(() =>
            s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true } page
            && !s.Shell.Today.IsNavigating
            && (page.Subject.Screen.IsGroupNode || page.Subject.Screen.Case is not null)
            && page.Content is PhoneHabitView view
            && Named<Border>(view, "SectionHost").Child is not null);
        await PumpAsync();
        return Top(s).Content.Should().BeOfType<PhoneHabitView>().Subject;
    }

    private static PhoneHabitPage Top(Shown s) => s.Shell.Today.CurrentPage.Should().BeOfType<PhoneHabitPage>().Subject;

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);

    private static PhoneSessionSheet? SessionSheet(Shown s) =>
        s.Shell.Sheet.GetVisualDescendants().OfType<PhoneSessionSheet>().FirstOrDefault();

    private static void Click(Button b)
    {
        if (b.Command is { } command)
        {
            if (command.CanExecute(b.CommandParameter)) command.Execute(b.CommandParameter);
        }
        else b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task<Guid> SeedSessionCounterAsync(PrivateDbHost db, bool threeWithLastEmpty = true)
    {
        using var scope = db.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        var nodes = sp.GetRequiredService<IHabitNodeService>();
        var configs = sp.GetRequiredService<IHabitConfigService>();
        var completions = sp.GetRequiredService<ICompletionService>();
        var reset = sp.GetRequiredService<IResetTimeResolver>();
        var clock = sp.GetRequiredService<IClock>();

        var id = await nodes.CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit,
            HabitType = HabitType.Counter,
            Name = "Alan Wake 2",
            Color = "#C2185B",
        });
        await configs.UpsertAsync(id, cfg =>
        {
            cfg.HasIntegratedTimer = true;
            cfg.TimerMode = TimerMode.Stopwatch;
        });

        var boundary = await reset.GetDayBoundaryAsync(id);
        var today = boundary.Today(clock);
        var yesterdayNoon = boundary.NoonOf(today.AddDays(-1));
        await completions.RecordAsync(new Completion
        {
            HabitNodeId = id,
            StartedAtMs = yesterdayNoon.AddMinutes(-45).ToUnixTimeMilliseconds(),
            EndedAtMs = yesterdayNoon.ToUnixTimeMilliseconds(),
            DurationSeconds = 2700,
            CompletedAt = yesterdayNoon.UtcDateTime,
            CompletedAtMs = yesterdayNoon.ToUnixTimeMilliseconds(),
        });

        if (threeWithLastEmpty)
        {
            var noon = boundary.NoonOf(today);
            var s1End = noon.AddMinutes(-165); // 09:15
            var s1Start = s1End.AddSeconds(-4500); // 08:00 (1:15)
            await completions.RecordAsync(new Completion
            {
                HabitNodeId = id,
                StartedAtMs = s1Start.ToUnixTimeMilliseconds(),
                EndedAtMs = s1End.ToUnixTimeMilliseconds(),
                DurationSeconds = 4500,
                CompletedAt = s1End.UtcDateTime,
                CompletedAtMs = s1End.ToUnixTimeMilliseconds(),
            });

            var s2End = noon.AddMinutes(-60); // 11:00
            var s2Start = s2End.AddSeconds(-3600); // 10:00 (1:00)
            await completions.RecordAsync(new Completion
            {
                HabitNodeId = id,
                StartedAtMs = s2Start.ToUnixTimeMilliseconds(),
                EndedAtMs = s2End.ToUnixTimeMilliseconds(),
                DurationSeconds = 3600,
                CompletedAt = s2End.UtcDateTime,
                CompletedAtMs = s2End.ToUnixTimeMilliseconds(),
            });

            var s3 = noon.AddMinutes(-20); // 11:40, senza durata
            await completions.RecordAsync(new Completion
            {
                HabitNodeId = id,
                DurationSeconds = null,
                CompletedAt = s3.UtcDateTime,
                CompletedAtMs = s3.ToUnixTimeMilliseconds(),
            });
        }

        return id;
    }

    [AvaloniaFact]
    public async Task Session_counter_opens_on_Oggi_with_three_rows_chip_add_row_and_single_row_figures()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedSessionCounterAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var view = await OpenHabitAsync(s, id);
            var vm = Top(s).Subject.Screen;
            vm.HasSessions.Should().BeTrue();

            var segOggi = Named<RadioButton>(view, "SegmentOggi");
            segOggi.IsVisible.Should().BeTrue();
            segOggi.IsChecked.Should().BeTrue();

            var todayView = Named<Border>(view, "SectionHost").Child.Should().BeOfType<PhoneSessionTodayView>().Subject;
            var rowsControl = Named<ItemsControl>(todayView, "SessionRows");
            var rowButtons = rowsControl.GetVisualDescendants().OfType<Button>().ToList();
            rowButtons.Should().HaveCount(3);

            var thirdTexts = rowButtons[2].GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible)
                .Select(t => t.Text)
                .ToList();
            thirdTexts.Should().Contain(Strings.Sessions_AddDuration);

            var addBtn = Named<Button>(todayView, "AddSessionButton");
            addBtn.IsEffectivelyVisible.Should().BeTrue();
            addBtn.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Contain(Strings.Sessions_Add);

            Named<ItemsControl>(todayView, "TwoWeeksGrid").ItemCount.Should().Be(14);

            var figuresHost = Named<FiguresView>(view, "FiguresHost");
            var figuresItems = figuresHost.GetVisualDescendants().OfType<ItemsControl>().First();
            var itemPanels = figuresItems.GetVisualDescendants().OfType<StackPanel>()
                .Where(p => p.IsEffectivelyVisible && p.Bounds.Height > 0)
                .ToList();
            itemPanels.Count.Should().BeInRange(1, 3);
            var ys = itemPanels.Select(p => p.TranslatePoint(new Point(0, 0), view)!.Value.Y).ToList();
            (ys.Max() - ys.Min()).Should().BeLessThanOrEqualTo(0.5, "le cifre della testa devono stare su una sola riga");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Bottom_bar_shows_plus_one_and_start_on_same_row_and_toggles_to_stop()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedSessionCounterAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var view = await OpenHabitAsync(s, id);
            var vm = Top(s).Subject.Screen;

            var plusOne = Named<Button>(view, "SessionPlusOneButton");
            var timerBtn = Named<Button>(view, "SessionTimerButton");
            plusOne.IsEffectivelyVisible.Should().BeTrue();
            timerBtn.IsEffectivelyVisible.Should().BeTrue();
            plusOne.Bounds.Height.Should().BeGreaterThanOrEqualTo(44);
            timerBtn.Bounds.Height.Should().BeGreaterThanOrEqualTo(44);

            var plusOrigin = plusOne.TranslatePoint(new Point(0, 0), view)!.Value;
            var timerOrigin = timerBtn.TranslatePoint(new Point(0, 0), view)!.Value;
            Math.Abs(plusOrigin.Y - timerOrigin.Y).Should().BeLessThanOrEqualTo(2.0);
            plusOrigin.X.Should().BeLessThan(timerOrigin.X);

            Named<TextBlock>(timerBtn, "SessionTimerStartText").IsEffectivelyVisible.Should().BeTrue();
            Named<TextBlock>(timerBtn, "SessionTimerStartText").Text.Should().Be(Strings.Head_Session_Start);
            Named<TextBlock>(timerBtn, "SessionTimerStopText").IsEffectivelyVisible.Should().BeFalse();

            Click(plusOne);
            await WaitUntilAsync(() => vm.Sessions!.Rows.Count == 4);
            s.Shell.Sheet.IsOpen.Should().BeFalse();

            Click(timerBtn);
            await WaitUntilAsync(() => vm.TimerControl.IsActive);
            await PumpAsync();

            Named<TextBlock>(timerBtn, "SessionTimerStopText").IsEffectivelyVisible.Should().BeTrue();
            Named<TextBlock>(timerBtn, "SessionTimerStopText").Text.Should().Be(Strings.HabitScreen_Timer_Stop);
            Named<TextBlock>(timerBtn, "SessionTimerStartText").IsEffectivelyVisible.Should().BeFalse();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Tapping_third_row_opens_sheet_adds_30_min_and_saves_duration()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedSessionCounterAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var view = await OpenHabitAsync(s, id);
            var vm = Top(s).Subject.Screen;
            var todayView = Named<Border>(view, "SectionHost").Child.Should().BeOfType<PhoneSessionTodayView>().Subject;
            var rowsControl = Named<ItemsControl>(todayView, "SessionRows");
            var thirdRow = rowsControl.GetVisualDescendants().OfType<Button>().ElementAt(2);

            Click(thirdRow);
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && SessionSheet(s) is not null);
            await PumpAsync();

            var sheet = SessionSheet(s)!;
            Named<TextBlock>(sheet, "TitleText").Text.Should()
                .Be(string.Format(CultureInfo.CurrentCulture, Strings.Sessions_Edit_Title, 3));

            Click(Named<Button>(sheet, "Add30Button"));
            await PumpAsync();
            Named<TextBox>(sheet, "DurationBox").Text.Should().Be("30 min");

            Click(Named<Button>(sheet, "SaveButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen && vm.Sessions is { Rows.Count: >= 3 } && !vm.Sessions.Rows[2].NeedsDuration);
            await PumpAsync();

            vm.Sessions!.Rows[2].DurationText.Should().Be("30 min");
            var updatedThirdRow = rowsControl.GetVisualDescendants().OfType<Button>().ElementAt(2);
            updatedThirdRow.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible)
                .Select(t => t.Text)
                .Should().Contain("30 min");
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Add_session_opens_new_sheet_without_delete_and_saves_fourth_row()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedSessionCounterAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var view = await OpenHabitAsync(s, id);
            var vm = Top(s).Subject.Screen;
            var todayView = Named<Border>(view, "SectionHost").Child.Should().BeOfType<PhoneSessionTodayView>().Subject;

            Click(Named<Button>(todayView, "AddSessionButton"));
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && SessionSheet(s) is not null);
            await PumpAsync();

            var sheet = SessionSheet(s)!;
            Named<TextBlock>(sheet, "TitleText").Text.Should().Be(Strings.Sessions_Add);
            Named<Button>(sheet, "DeleteButton").IsVisible.Should().BeFalse();

            Click(Named<Button>(sheet, "Add15Button"));
            await PumpAsync();
            Click(Named<Button>(sheet, "SaveButton"));

            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen && vm.Sessions!.Rows.Count == 4);
            await PumpAsync();

            Named<ItemsControl>(todayView, "SessionRows").GetVisualDescendants().OfType<Button>().Should().HaveCount(4);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Cancel_and_back_close_session_sheet_without_saving()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedSessionCounterAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var view = await OpenHabitAsync(s, id);
            var vm = Top(s).Subject.Screen;
            var todayView = Named<Border>(view, "SectionHost").Child.Should().BeOfType<PhoneSessionTodayView>().Subject;
            var thirdRow = Named<ItemsControl>(todayView, "SessionRows").GetVisualDescendants().OfType<Button>().ElementAt(2);

            Click(thirdRow);
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && SessionSheet(s) is not null);
            await PumpAsync();

            var sheet = SessionSheet(s)!;
            Click(Named<Button>(sheet, "Add30Button"));
            Click(Named<Button>(sheet, "CancelButton"));
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);
            await PumpAsync();

            vm.Sessions!.ActiveEdit.Should().BeNull();
            vm.Sessions.Rows[2].NeedsDuration.Should().BeTrue();

            Click(thirdRow);
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && SessionSheet(s) is not null);
            await PumpAsync();

            sheet = SessionSheet(s)!;
            Click(Named<Button>(sheet, "Add30Button"));
            s.Shell.HandleBack().Should().BeTrue();
            await WaitUntilAsync(() => !s.Shell.Sheet.IsOpen);
            await PumpAsync();

            vm.Sessions.ActiveEdit.Should().BeNull();
            vm.Sessions.Rows[2].NeedsDuration.Should().BeTrue();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Action_habit_keeps_default_segments_and_command_bar()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        Guid id;
        using (var scope = db.Provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
            id = await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, HabitCase.Action);
        }
        var s = await ShowAsync(db);
        try
        {
            var view = await OpenHabitAsync(s, id);
            var vm = Top(s).Subject.Screen;

            vm.HasSessions.Should().BeFalse();
            Named<RadioButton>(view, "SegmentOggi").IsVisible.Should().BeFalse();
            Named<RadioButton>(view, "SegmentCronologia").IsChecked.Should().BeTrue();
            Named<Grid>(view, "SessionCommandRow").IsVisible.Should().BeFalse();
            Named<StackPanel>(view, "DefaultCommandStack").IsVisible.Should().BeTrue();
            Named<Button>(view, "OtherDayButton").IsEffectivelyVisible.Should().BeTrue();
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Tab_strip_height_is_40_px()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var s = await ShowAsync(db);
        try
        {
            await PumpAsync();
            var strip = s.Shell.Tabs.GetVisualDescendants().OfType<Border>()
                .Single(b => b.Name == "PART_TabStrip");
            Math.Abs(strip.Bounds.Height - 40.0).Should().BeLessThanOrEqualTo(0.5);

            var panel = strip.GetVisualDescendants().OfType<ItemsPresenter>().Single().Panel!;
            panel.Children.Should().NotBeEmpty();
            foreach (var tab in panel.Children)
                tab.Bounds.Height.Should().BeGreaterThanOrEqualTo(39.5);
        }
        finally { s.Window.Close(); s.Shell.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_session_page_and_sheet_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb();
        var id = await SeedSessionCounterAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var view = await OpenHabitAsync(s, id);
            Named<RadioButton>(view, "SegmentOggi").IsChecked.Should().BeTrue();
            var todayView = Named<Border>(view, "SectionHost").Child.Should().BeOfType<PhoneSessionTodayView>().Subject;
            Named<ItemsControl>(todayView, "SessionRows").GetVisualDescendants().OfType<Button>().Should().HaveCount(3);

            ScreenshotProbeTests.Capture(s.Window, $"phone-habit-sessions-{theme}");

            var thirdRow = Named<ItemsControl>(todayView, "SessionRows").GetVisualDescendants().OfType<Button>().ElementAt(2);
            Click(thirdRow);
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && SessionSheet(s) is not null);
            await PumpAsync();

            var sheet = SessionSheet(s)!;
            var origin = sheet.TranslatePoint(new Point(0, 0), s.Window)!.Value;
            (origin.Y + sheet.Bounds.Height).Should().BeLessThanOrEqualTo(780.5);
            Named<Button>(sheet, "CancelButton").IsEffectivelyVisible.Should().BeTrue();
            Named<Button>(sheet, "SaveButton").IsEffectivelyVisible.Should().BeTrue();

            ScreenshotProbeTests.Capture(s.Window, $"phone-sheet-session-{theme}");
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
            app.RequestedThemeVariant = before;
        }
    }

    // TEL5-24 (scelta A): se il colore dell'abitudine è grigio, il pulsante principale (Inizia della pagina, Salva del foglio
    // della nota veloce) usa l'inchiostro del tema invece del grigio che sembra spento; un colore vero resta pieno.
    [AvaloniaTheory]
    [InlineData("light", "#1F1F1D", "#FFFFFF")]
    [InlineData("dark", "#E6E5E1", "#1B1B1A")]
    public async Task Gray_habits_use_theme_ink_for_primary_buttons_while_colored_habits_keep_their_color(
        string theme, string expectedInkHex, string expectedOnInkHex)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb();
        Guid graySessions, blueSessions, grayQuickNote;
        using (var scope = db.Provider.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
            var nodes = sp.GetRequiredService<IHabitNodeService>();
            var configs = sp.GetRequiredService<IHabitConfigService>();
            graySessions = await nodes.CreateAsync(new HabitNode
                { NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Chitarra", Color = "#808080" });
            await configs.UpsertAsync(graySessions, cfg => { cfg.HasIntegratedTimer = true; cfg.TimerMode = TimerMode.Stopwatch; });
            blueSessions = await nodes.CreateAsync(new HabitNode
                { NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Alan Wake 2", Color = "#2F8FB0" });
            await configs.UpsertAsync(blueSessions, cfg => { cfg.HasIntegratedTimer = true; cfg.TimerMode = TimerMode.Stopwatch; });
            grayQuickNote = await nodes.CreateAsync(new HabitNode
                { NodeType = NodeType.Habit, HabitType = HabitType.Journal, Name = "Diario Prova", Color = "#6B7280" });
            await sp.GetRequiredService<IHabitUiPrefsService>().SetAsync(
                grayQuickNote, new HabitUiPrefs { JournalGesture = JournalPrimaryGesture.QuickNote });
        }

        var s = await ShowAsync(db);
        try
        {
            var expectedInk = Avalonia.Media.Color.Parse(expectedInkHex);
            var expectedOnInk = Avalonia.Media.Color.Parse(expectedOnInkHex);
            var expectedBlue = Avalonia.Media.Color.Parse("#2F8FB0");

            var grayView = await OpenHabitAsync(s, graySessions);
            var grayTimer = Named<Button>(grayView, "SessionTimerButton");
            ((Avalonia.Media.ISolidColorBrush)grayTimer.Background!).Color.Should().Be(expectedInk);
            ((Avalonia.Media.ISolidColorBrush)grayTimer.Foreground!).Color.Should().Be(expectedOnInk);
            // La barretta in testa resta del grigio scelto dall'utente.
            var topBar = grayView.GetVisualDescendants().OfType<Border>().First(b => Math.Abs(b.Height - 3) < 0.01);
            ((Avalonia.Media.ISolidColorBrush)topBar.Background!).Color.Should().Be(Avalonia.Media.Color.Parse("#808080"));

            await s.Shell.Today.PopAsync();
            await PumpAsync();

            var blueView = await OpenHabitAsync(s, blueSessions);
            var blueTimer = Named<Button>(blueView, "SessionTimerButton");
            ((Avalonia.Media.ISolidColorBrush)blueTimer.Background!).Color.Should().Be(expectedBlue);

            await s.Shell.Today.PopAsync();
            await PumpAsync();

            var noteView = await OpenHabitAsync(s, grayQuickNote);
            Click(Named<Button>(noteView, "RecordButton"));
            await WaitUntilAsync(() => s.Shell.Sheet.IsOpen && s.Shell.Sheet.GetVisualDescendants().OfType<PhoneQuickNoteSheet>().Any());
            await PumpAsync();
            var quickSheet = s.Shell.Sheet.GetVisualDescendants().OfType<PhoneQuickNoteSheet>().Single();
            var saveBtn = Named<Button>(quickSheet, "SaveButton");
            ((Avalonia.Media.ISolidColorBrush)saveBtn.Background!).Color.Should().Be(expectedInk);
            ((Avalonia.Media.ISolidColorBrush)saveBtn.Foreground!).Color.Should().Be(expectedOnInk);
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
            app.RequestedThemeVariant = before;
        }
    }
}
