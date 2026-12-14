using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Rows;
using Recordum.UI.Views.Timer;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Onda 5, Task 2: sessione ▶/■ sulla riga Home e toast "Annulla" per 5 s (spec §10.1).</summary>
public class PhoneHomeUndoAndSessionTests
{
    private sealed record Shown(
        Window Window,
        PhoneShell Shell,
        HomeViewModel Home,
        TimerStatusBarViewModel Timer,
        UndoToastViewModel Undo);

    private static PrivateDbHost NewDb() => new("phoneundo", s => s.AddRecordumPhoneShell());

    private static async Task<Shown> ShowAsync(PrivateDbHost db)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var timer = db.Provider.GetRequiredService<TimerStatusBarViewModel>();
        var factory = db.Provider.GetRequiredService<ISubjectScreenFactory>();
        var scopes = db.Provider.GetRequiredService<IServiceScopeFactory>();
        var undo = db.Provider.GetRequiredService<UndoToastViewModel>();
        var shell = new PhoneShell(home, timer, factory, scopes, undo);
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        await home.LoadCommand.ExecuteAsync(null);
        await timer.LoadAsync();
        Pump();
        return new Shown(window, shell, home, timer, undo);
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
            Pump();
        }
        Pump();
    }

    private static void Tap(Window window, Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Pump();
    }

    private static Button QuickLogOf(Control root, Guid habitId) =>
        root.GetVisualDescendants()
            .OfType<HabitRow>()
            .Single(r => r.DataContext is HomeRowViewModel vm && vm.HabitNodeId == habitId)
            .GetVisualDescendants()
            .OfType<Button>()
            .Single(b => b.Name == "QuickLog");

    private static Button TodayIncrementOf(Control root, Guid habitId) =>
        root.GetVisualDescendants()
            .OfType<HabitRow>()
            .Single(r => r.DataContext is HomeRowViewModel vm && vm.HabitNodeId == habitId)
            .GetVisualDescendants()
            .OfType<Button>()
            .Single(b => b.Name == "TodayIncrement");

    private static Button SessionToggleOf(Control root, Guid habitId) =>
        root.GetVisualDescendants()
            .OfType<HabitRow>()
            .Single(r => r.DataContext is HomeRowViewModel vm && vm.HabitNodeId == habitId)
            .GetVisualDescendants()
            .OfType<Button>()
            .Single(b => b.Name == "SessionToggle");

    private static Geometry ResourceGeometry(string key) =>
        Application.Current!.TryFindResource(key, out var res) && res is Geometry g
            ? g
            : throw new InvalidOperationException($"Resource '{key}' not found.");

    private static async Task<Guid> CreateCounterAsync(PrivateDbHost db, string name, bool session = false)
    {
        using var scope = db.Provider.CreateScope();
        var id = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit,
            HabitType = HabitType.Counter,
            Name = name,
            Color = "#D0603A",
        });
        if (session)
        {
            await scope.ServiceProvider.GetRequiredService<IHabitConfigService>().UpsertAsync(id, cfg =>
            {
                cfg.HasIntegratedTimer = true;
                cfg.TimerMode = TimerMode.Session;
                cfg.SessionBaseTimer = true;
            });
        }
        return id;
    }

    private static string Format(string format, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, format, args);

    [AvaloniaFact]
    public async Task Session_row_toggles_play_stop_shows_undo_toast_and_undo_restores_timer()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await CreateCounterAsync(db, "Meditazione", session: true);
        var s = await ShowAsync(db);
        try
        {
            var playIcon = ResourceGeometry("Icon.Play");
            var stopIcon = ResourceGeometry("Icon.Square");

            QuickLogOf(s.Window, id).IsEffectivelyVisible.Should().BeFalse();
            TodayIncrementOf(s.Window, id).IsEffectivelyVisible.Should().BeTrue();

            var sessionToggle = SessionToggleOf(s.Window, id);
            sessionToggle.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data
                .Should().BeSameAs(playIcon);

            // Primo tocco su ▶: avvia la sessione, compare la barra dei timer, l'icona diventa Square, nessun toast.
            Tap(s.Window, sessionToggle);
            await WaitUntilAsync(() =>
                s.Timer.IsVisible &&
                s.Home.Rows.Single(r => r.HabitNodeId == id).SessionToggleGlyph == QuickLogGlyph.Stop);

            s.Shell.Today.StackDepth.Should().Be(1);
            s.Undo.IsVisible.Should().BeFalse();
            SessionToggleOf(s.Window, id).GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data
                .Should().BeSameAs(stopIcon);
            TodayIncrementOf(s.Window, id).IsEffectivelyVisible.Should().BeTrue();
            var timerBar = s.Window.GetVisualDescendants().OfType<TimerStatusBarView>().Single();
            timerBar.IsEffectivelyVisible.Should().BeTrue();

            // Secondo tocco su ■ dopo 2m 05s: ferma e registra la sessione, mostra il toast "Annulla".
            db.Clock.Now += TimeSpan.FromSeconds(125);
            Tap(s.Window, SessionToggleOf(s.Window, id));
            await WaitUntilAsync(() => !s.Timer.IsVisible && s.Undo.IsVisible &&
                s.Window.GetVisualDescendants().OfType<PhoneUndoToast>().Single().Bounds.Height > 0);

            var toast = s.Window.GetVisualDescendants().OfType<PhoneUndoToast>().Single();
            toast.IsEffectivelyVisible.Should().BeTrue();
            s.Undo.Message.Should().Be(Format(Strings.Undo_Session, "Meditazione", "02:05"));
            using (var scope = db.Provider.CreateScope())
            {
                var list = await scope.ServiceProvider.GetRequiredService<ICompletionService>().ListByHabitAsync(id);
                list.Should().ContainSingle().Which.DurationSeconds.Should().Be(125);
            }

            // Tocco su Annulla: toglie la registrazione e rimette il timer.
            var undoButton = toast.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "UndoButton");
            Tap(s.Window, undoButton);
            await WaitUntilAsync(() => !s.Undo.IsVisible && s.Timer.IsVisible);

            toast.IsEffectivelyVisible.Should().BeFalse();
            timerBar.IsEffectivelyVisible.Should().BeTrue();
            using (var scope = db.Provider.CreateScope())
            {
                (await scope.ServiceProvider.GetRequiredService<ICompletionService>().ListByHabitAsync(id)).Should().BeEmpty();
                (await scope.ServiceProvider.GetRequiredService<IActiveTimerService>().GetActiveAsync(id)).Should().NotBeNull();
            }
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task Stop_from_the_timer_bar_shows_the_session_undo_toast()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await CreateCounterAsync(db, "Allenamento", session: true);
        using (var scope = db.Provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IActiveTimerService>().StartAsync(id, TimerMode.Session);
        var s = await ShowAsync(db);
        try
        {
            s.Timer.IsVisible.Should().BeTrue();
            db.Clock.Now += TimeSpan.FromSeconds(95);

            var timerBar = s.Window.GetVisualDescendants().OfType<TimerStatusBarView>().Single();
            var stopButton = timerBar.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RowStop");
            Tap(s.Window, stopButton);
            await WaitUntilAsync(() => !s.Timer.IsVisible && s.Undo.IsVisible);

            var toast = s.Window.GetVisualDescendants().OfType<PhoneUndoToast>().Single();
            toast.IsEffectivelyVisible.Should().BeTrue();
            s.Undo.Message.Should().Be(Format(Strings.Undo_Session, "Allenamento", "01:35"));
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task Bare_counter_plus_one_shows_undo_toast_with_today_count()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await CreateCounterAsync(db, "Caffè");
        var s = await ShowAsync(db);
        try
        {
            Tap(s.Window, QuickLogOf(s.Window, id));
            await WaitUntilAsync(() => s.Undo.IsVisible);

            var toast = s.Window.GetVisualDescendants().OfType<PhoneUndoToast>().Single();
            toast.IsEffectivelyVisible.Should().BeTrue();
            s.Undo.Message.Should().Be(Format(Strings.Undo_Counter, "Caffè", 1));
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task RebuildShell_dismisses_old_toast_and_only_new_shell_shows_undo_after_plus_one()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await CreateCounterAsync(db, "Caffè");
        Control? root = null;
        var host = new PhoneStartupHost(r => root = r);
        var window = new Window { Width = 360, Height = 780, Content = root };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            Pump();

            var firstShell = host.Shell!;
            var undo = db.Provider.GetRequiredService<UndoToastViewModel>();
            var firstToast = firstShell.GetVisualDescendants().OfType<PhoneUndoToast>().Single();

            Tap(window, QuickLogOf(window, id));
            await WaitUntilAsync(() => undo.IsVisible);
            undo.Message.Should().Be(Format(Strings.Undo_Counter, "Caffè", 1));

            host.RebuildShell();
            Pump();

            var secondShell = host.Shell!;
            secondShell.Should().NotBeSameAs(firstShell);
            undo.IsVisible.Should().BeFalse("la vecchia cornice chiude il toast al Dispose");
            firstToast.DataContext.Should().BeNull();
            firstToast.IsVisible.Should().BeFalse();

            Tap(window, QuickLogOf(window, id));
            await WaitUntilAsync(() => undo.IsVisible);

            undo.Message.Should().Be(Format(Strings.Undo_Counter, "Caffè", 2));
            firstToast.IsVisible.Should().BeFalse();
            window.GetVisualDescendants().OfType<PhoneUndoToast>().Where(t => t.IsEffectivelyVisible)
                .Should().ContainSingle()
                .Which.Should().BeSameAs(secondShell.GetVisualDescendants().OfType<PhoneUndoToast>().Single());
        }
        finally
        {
            window.Close();
            host.Shell?.Dispose();
        }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_home_undo_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb();
        var counterId = await CreateCounterAsync(db, "Caffè");
        var sessionId = await CreateCounterAsync(db, "Allenamento", session: true);
        using (var scope = db.Provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IActiveTimerService>().StartAsync(sessionId, TimerMode.Session);
        var s = await ShowAsync(db);
        try
        {
            Tap(s.Window, QuickLogOf(s.Window, counterId));
            await WaitUntilAsync(() => s.Undo.IsVisible &&
                s.Window.GetVisualDescendants().OfType<PhoneUndoToast>().Single().Bounds.Width > 0);

            var toast = s.Window.GetVisualDescendants().OfType<PhoneUndoToast>().Single();
            var toastBar = toast.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ToastBar");
            var undoButton = toast.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "UndoButton");
            var timerBar = s.Window.GetVisualDescendants().OfType<TimerStatusBarView>().Single();

            toast.IsEffectivelyVisible.Should().BeTrue();
            toastBar.Bounds.Width.Should().BeGreaterThanOrEqualTo(300);
            undoButton.Bounds.Height.Should().BeGreaterThanOrEqualTo(40);
            var toastOrigin = toast.TranslatePoint(default, s.Window)!.Value;
            var timerOrigin = timerBar.TranslatePoint(default, s.Window)!.Value;
            (toastOrigin.Y + toast.Bounds.Height).Should().BeLessThanOrEqualTo(timerOrigin.Y + 0.5,
                "il toast sta sopra la barra dei timer");

            ScreenshotProbeTests.Capture(s.Window, $"phone-home-undo-{theme}");
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
            app.RequestedThemeVariant = before;
        }
    }
}
