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
using Recordum.UI.Controls;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Recordum.UI.Views.Home;
using Recordum.UI.Views.Rows;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>TEL5-1, Task 6 parte A: riga Home R1 a due pulsanti (+1 e ▶/■), cronometro live rosso, allineamento con
/// DayHeader e riga Libera senza «x di y» né stile scolorito.</summary>
public class PhoneHomeSessionRowTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);

    private sealed class ManualTickSourceFactory : ITickSourceFactory
    {
        private readonly List<ManualTickSource> _sources = [];

        public ITickSource Create(TimeSpan interval)
        {
            var source = new ManualTickSource();
            _sources.Add(source);
            return source;
        }

        public void TickAll()
        {
            foreach (var s in _sources.ToArray())
                s.FireIfRunning();
        }

        private sealed class ManualTickSource : ITickSource
        {
            private bool _running;
            private bool _disposed;

            public event EventHandler? Tick;
            public void Start() => _running = !_disposed;
            public void Stop() => _running = false;
            public void Dispose() { _disposed = true; _running = false; }
            public void FireIfRunning() { if (_running && !_disposed) Tick?.Invoke(this, EventArgs.Empty); }
        }
    }

    private sealed record Shown(
        Window Window,
        PhoneShell Shell,
        HomeViewModel Home,
        TimerStatusBarViewModel Timer,
        UndoToastViewModel Undo);

    private static PrivateDbHost NewDb(ManualTickSourceFactory? ticks = null) => new("phonesessionrow", s =>
    {
        s.AddRecordumPhoneShell();
        if (ticks is not null) s.AddSingleton<ITickSourceFactory>(ticks);
    });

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

    private static HabitRow RowOf(Control root, Guid habitId) =>
        root.GetVisualDescendants().OfType<HabitRow>()
            .Single(r => r.DataContext is HomeRowViewModel vm && vm.HabitNodeId == habitId);

    private static GroupRow GroupRowOf(Control root, Guid groupId) =>
        root.GetVisualDescendants().OfType<GroupRow>()
            .Single(r => r.DataContext is HomeRowViewModel vm && vm.HabitNodeId == groupId);

    private static Button ButtonOf(Control root, Guid habitId, string buttonName) =>
        RowOf(root, habitId).GetVisualDescendants().OfType<Button>().Single(b => b.Name == buttonName);

    private static TextBlock KeyFigureOf(Control root, Guid habitId) =>
        RowOf(root, habitId).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("keyfigure"));

    private static Geometry ResourceGeometry(string key) =>
        Application.Current!.TryFindResource(key, out var res) && res is Geometry g
            ? g
            : throw new InvalidOperationException($"Resource '{key}' not found.");

    private static async Task<Guid> CreateSessionCounterAsync(PrivateDbHost db, string name, string color = "#C2185B", bool free = false)
    {
        using var scope = db.Provider.CreateScope();
        var id = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit,
            HabitType = HabitType.Counter,
            Name = name,
            Color = color,
        });
        await scope.ServiceProvider.GetRequiredService<IHabitConfigService>().UpsertAsync(id, cfg =>
        {
            cfg.HasIntegratedTimer = true;
            cfg.TimerMode = TimerMode.Stopwatch;
            if (free) cfg.ScheduleType = ScheduleType.Free;
        });
        return id;
    }

    private static async Task<Guid> CreateFreeHabitAsync(PrivateDbHost db, string name, string color = "#2E7D6B", Guid? parentId = null)
    {
        using var scope = db.Provider.CreateScope();
        var id = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit,
            HabitType = HabitType.Action,
            Name = name,
            Color = color,
            ParentId = parentId,
        });
        await scope.ServiceProvider.GetRequiredService<IHabitConfigService>().UpsertAsync(id, cfg =>
        {
            cfg.ScheduleType = ScheduleType.Free;
        });
        return id;
    }

    [AvaloniaFact]
    public async Task Session_row_has_two_touch_buttons_with_plus_one_left_of_play_inside_360px()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        db.Clock.Now = Now;
        var id = await CreateSessionCounterAsync(db, "Alan Wake 2");
        var s = await ShowAsync(db);
        try
        {
            var quickLog = ButtonOf(s.Window, id, "QuickLog");
            var sessionToggle = ButtonOf(s.Window, id, "SessionToggle");

            quickLog.IsEffectivelyVisible.Should().BeTrue();
            sessionToggle.IsEffectivelyVisible.Should().BeTrue();
            quickLog.Bounds.Width.Should().BeGreaterThanOrEqualTo(HomeRowsMetrics.TouchTarget);
            quickLog.Bounds.Height.Should().BeGreaterThanOrEqualTo(HomeRowsMetrics.TouchTarget);
            sessionToggle.Bounds.Width.Should().BeGreaterThanOrEqualTo(HomeRowsMetrics.TouchTarget);
            sessionToggle.Bounds.Height.Should().BeGreaterThanOrEqualTo(HomeRowsMetrics.TouchTarget);

            var qOrigin = quickLog.TranslatePoint(default, s.Window)!.Value;
            var sOrigin = sessionToggle.TranslatePoint(default, s.Window)!.Value;
            var qRight = qOrigin.X + quickLog.Bounds.Width;
            var sRight = sOrigin.X + sessionToggle.Bounds.Width;

            qRight.Should().BeLessThanOrEqualTo(sOrigin.X + 0.5, "+1 sta a sinistra di ▶ senza sovrapposizioni");
            qOrigin.X.Should().BeGreaterThanOrEqualTo(0);
            sRight.Should().BeLessThanOrEqualTo(360);

            quickLog.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data
                .Should().BeSameAs(ResourceGeometry("Icon.Plus"));
            sessionToggle.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data
                .Should().BeSameAs(ResourceGeometry("Icon.Play"));
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task Play_starts_session_ticks_key_figure_in_live_red_and_stop_shows_one_session()
    {
        using var _ = TestCulture.Pin();
        var ticks = new ManualTickSourceFactory();
        var db = NewDb(ticks);
        db.Clock.Now = Now;
        var id = await CreateSessionCounterAsync(db, "Alan Wake 2");
        var s = await ShowAsync(db);
        try
        {
            var playIcon = ResourceGeometry("Icon.Play");
            var stopIcon = ResourceGeometry("Icon.Square");
            var row = () => s.Home.Rows.Single(r => r.HabitNodeId == id);

            KeyFigureOf(s.Window, id).Classes.Should().Contain("zero").And.NotContain("live");

            // Avvia con ▶
            Tap(s.Window, ButtonOf(s.Window, id, "SessionToggle"));
            await WaitUntilAsync(() => s.Timer.IsVisible && row().IsSessionTimerRunning && row().SessionToggleGlyph == QuickLogGlyph.Stop);

            ButtonOf(s.Window, id, "SessionToggle").GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data
                .Should().BeSameAs(stopIcon);
            var liveBlock = KeyFigureOf(s.Window, id);
            liveBlock.Classes.Should().Contain("live").And.NotContain("zero");
            var beforeText = liveBlock.Text;
            beforeText.Should().Be("● 0:00:00");

            // Avanza IClock + tick
            db.Clock.Now += TimeSpan.FromSeconds(42);
            ticks.TickAll();
            Pump();
            KeyFigureOf(s.Window, id).Text.Should().NotBe(beforeText).And.Be("● 0:00:42");

            // Ferma con ■ dopo 2m 05s totali
            db.Clock.Now += TimeSpan.FromSeconds(83);
            Tap(s.Window, ButtonOf(s.Window, id, "SessionToggle"));
            await WaitUntilAsync(() => !s.Timer.IsVisible && !row().IsSessionTimerRunning && row().SessionToggleGlyph == QuickLogGlyph.Play);

            ButtonOf(s.Window, id, "SessionToggle").GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data
                .Should().BeSameAs(playIcon);
            var summaryBlock = KeyFigureOf(s.Window, id);
            summaryBlock.Classes.Should().NotContain("live").And.NotContain("zero");
            summaryBlock.Text.Should().Be("1 · 2m");
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task Plus_one_adds_a_session_without_starting_the_timer()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        db.Clock.Now = Now;
        var id = await CreateSessionCounterAsync(db, "Alan Wake 2");
        var s = await ShowAsync(db);
        try
        {
            Tap(s.Window, ButtonOf(s.Window, id, "QuickLog"));
            await WaitUntilAsync(() => s.Undo.IsVisible && s.Home.Rows.Single(r => r.HabitNodeId == id).KeyFigureText == "1");

            s.Timer.IsVisible.Should().BeFalse();
            s.Home.Rows.Single(r => r.HabitNodeId == id).IsSessionTimerRunning.Should().BeFalse();
            ButtonOf(s.Window, id, "SessionToggle").GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data
                .Should().BeSameAs(ResourceGeometry("Icon.Play"));
            KeyFigureOf(s.Window, id).Text.Should().Be("1");

            using var scope = db.Provider.CreateScope();
            var completions = await scope.ServiceProvider.GetRequiredService<ICompletionService>().ListByHabitAsync(id);
            completions.Should().ContainSingle().Which.DurationSeconds.Should().BeNull();
            (await scope.ServiceProvider.GetRequiredService<IActiveTimerService>().GetActiveAsync(id)).Should().BeNull();
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task Strip_and_plus_one_align_across_session_and_action_rows_and_match_day_header()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        db.Clock.Now = Now;
        var sessionId = await CreateSessionCounterAsync(db, "Alan Wake 2");
        Guid actionId;
        using (var scope = db.Provider.CreateScope())
            actionId = await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, HabitCase.Action);
        var s = await ShowAsync(db);
        try
        {
            var sessionRow = RowOf(s.Window, sessionId);
            var actionRow = RowOf(s.Window, actionId);

            ButtonOf(s.Window, actionId, "SessionToggle").IsEffectivelyVisible.Should().BeFalse();
            ButtonOf(s.Window, actionId, "QuickLog").IsEffectivelyVisible.Should().BeTrue();

            var sessionPlusX = ButtonOf(s.Window, sessionId, "QuickLog").TranslatePoint(default, s.Window)!.Value.X;
            var actionPlusX = ButtonOf(s.Window, actionId, "QuickLog").TranslatePoint(default, s.Window)!.Value.X;
            Math.Abs(sessionPlusX - actionPlusX).Should().BeLessThanOrEqualTo(0.5, "il +1 di ogni riga cade sotto il +1 della riga a sessioni");

            var sessionStrip = sessionRow.GetVisualDescendants().OfType<HeatmapStrip>().Single();
            var actionStrip = actionRow.GetVisualDescendants().OfType<HeatmapStrip>().Single();
            var sessionStripRight = sessionStrip.TranslatePoint(new Point(sessionStrip.Bounds.Width, 0), s.Window)!.Value.X;
            var actionStripRight = actionStrip.TranslatePoint(new Point(actionStrip.Bounds.Width, 0), s.Window)!.Value.X;
            Math.Abs(sessionStripRight - actionStripRight).Should().BeLessThanOrEqualTo(0.5);

            var dayHeader = s.Window.GetVisualDescendants().OfType<DayHeaderView>().Single();
            var lastDay = dayHeader.GetVisualDescendants().OfType<Button>().Last();
            var lastDayRight = lastDay.TranslatePoint(new Point(lastDay.Bounds.Width, 0), s.Window)!.Value.X;
            Math.Abs(sessionStripRight - lastDayRight).Should().BeLessThanOrEqualTo(0.5);
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task Free_habit_omits_home_and_group_progress_and_never_uses_zero_style()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        db.Clock.Now = Now;
        Guid groupId;
        using (var scope = db.Provider.CreateScope())
        {
            groupId = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
            {
                NodeType = NodeType.Group,
                Name = "Giochi",
                Color = "#6A5ACD",
            });
        }
        var freeId = await CreateFreeHabitAsync(db, "Hades II", parentId: groupId);
        var s = await ShowAsync(db);
        try
        {
            s.Home.DayCountText.Should().BeEmpty();
            s.Window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "DayCount")
                .IsEffectivelyVisible.Should().BeFalse();

            var groupVm = s.Home.Rows.Single(r => r.HabitNodeId == groupId);
            groupVm.ShowGroupProgress.Should().BeFalse();
            GroupRowOf(s.Window, groupId).GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible)
                .Select(t => t.Text)
                .Should().Equal("Giochi");

            var freeKf = KeyFigureOf(s.Window, freeId);
            freeKf.IsEffectivelyVisible.Should().BeTrue();
            freeKf.Text.Should().Be(Strings.Home_KeyFigure_LastSeen_Never);
            freeKf.Classes.Should().NotContain("zero");
            s.Home.Rows.Single(r => r.HabitNodeId == freeId).IsKeyFigureZero.Should().BeFalse();
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_home_session_row_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb();
        db.Clock.Now = Now;

        var sessionId = await CreateSessionCounterAsync(db, "Alan Wake 2", "#C2185B");
        Guid actionId;
        using (var scope = db.Provider.CreateScope())
        {
            actionId = await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, HabitCase.Action);
            var completions = scope.ServiceProvider.GetRequiredService<ICompletionService>();
            await completions.RecordAsync(new Completion
            {
                HabitNodeId = sessionId,
                CompletedAt = Now.AddHours(-3).UtcDateTime,
                CompletedAtMs = Now.AddHours(-3).ToUnixTimeMilliseconds(),
                DurationSeconds = 9000,
            });
            await completions.RecordAsync(new Completion
            {
                HabitNodeId = sessionId,
                CompletedAt = Now.AddHours(-1).UtcDateTime,
                CompletedAtMs = Now.AddHours(-1).ToUnixTimeMilliseconds(),
                DurationSeconds = 6000,
            });
            await completions.RecordAsync(new Completion
            {
                HabitNodeId = sessionId,
                CompletedAt = Now.AddDays(-2).UtcDateTime,
                CompletedAtMs = Now.AddDays(-2).ToUnixTimeMilliseconds(),
                DurationSeconds = 3600,
            });
        }
        var freeId = await CreateFreeHabitAsync(db, "Hades II", "#2E7D6B");
        using (var scope = db.Provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ICompletionService>().RecordAsync(new Completion
            {
                HabitNodeId = freeId,
                CompletedAt = Now.AddDays(-1).UtcDateTime,
                CompletedAtMs = Now.AddDays(-1).ToUnixTimeMilliseconds(),
            });
        }

        var s = await ShowAsync(db);
        try
        {
            RowOf(s.Window, sessionId).IsEffectivelyVisible.Should().BeTrue();
            RowOf(s.Window, actionId).IsEffectivelyVisible.Should().BeTrue();
            RowOf(s.Window, freeId).IsEffectivelyVisible.Should().BeTrue();

            var sessionStrip = RowOf(s.Window, sessionId).GetVisualDescendants().OfType<HeatmapStrip>().Single();
            var actionStrip = RowOf(s.Window, actionId).GetVisualDescendants().OfType<HeatmapStrip>().Single();
            var freeStrip = RowOf(s.Window, freeId).GetVisualDescendants().OfType<HeatmapStrip>().Single();
            var r1 = sessionStrip.TranslatePoint(new Point(sessionStrip.Bounds.Width, 0), s.Window)!.Value.X;
            var r2 = actionStrip.TranslatePoint(new Point(actionStrip.Bounds.Width, 0), s.Window)!.Value.X;
            var r3 = freeStrip.TranslatePoint(new Point(freeStrip.Bounds.Width, 0), s.Window)!.Value.X;
            Math.Abs(r1 - r2).Should().BeLessThanOrEqualTo(0.5);
            Math.Abs(r1 - r3).Should().BeLessThanOrEqualTo(0.5);

            var freeKf = KeyFigureOf(s.Window, freeId);
            freeKf.Text.Should().Be(Strings.Home_KeyFigure_LastSeen_Yesterday);
            freeKf.Classes.Should().NotContain("zero");

            ScreenshotProbeTests.Capture(s.Window, $"phone-home-session-row-{theme}");
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
            app.RequestedThemeVariant = before;
        }
    }

    // Copre punto 6 della review: dopo un filtro che nasconde le righe a sessioni TwoCommands torna falso e la colonna comandi torna singola.
    [AvaloniaFact]
    public async Task Filtering_out_session_rows_restores_single_command_width_and_day_header_alignment()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        db.Clock.Now = Now;
        await CreateSessionCounterAsync(db, "Alan Wake 2");
        Guid actionId;
        using (var scope = db.Provider.CreateScope())
            actionId = await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, HabitCase.Action);
        var s = await ShowAsync(db);
        try
        {
            var homeView = s.Window.GetVisualDescendants().OfType<HomeView>().Single();
            var metrics = HomeRowsMetrics.Of(homeView);
            HomeRowsMetrics.GetTwoCommands(homeView).Should().BeTrue();
            RowOf(s.Window, actionId).GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "CommandsHost")
                .Bounds.Width.Should().Be(HomeRowsMetrics.CommandsWidth(metrics, twoCommands: true));

            s.Home.ToggleTypeFilterCommand.Execute(HabitType.Action);
            Pump();

            HomeRowsMetrics.GetTwoCommands(homeView).Should().BeFalse();
            RowOf(s.Window, actionId).GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "CommandsHost")
                .Bounds.Width.Should().Be(HomeRowsMetrics.CommandsWidth(metrics, twoCommands: false));

            var actionStrip = RowOf(s.Window, actionId).GetVisualDescendants().OfType<HeatmapStrip>().Single();
            var actionStripRight = actionStrip.TranslatePoint(new Point(actionStrip.Bounds.Width, 0), s.Window)!.Value.X;
            var dayHeader = s.Window.GetVisualDescendants().OfType<DayHeaderView>().Single();
            var lastDay = dayHeader.GetVisualDescendants().OfType<Button>().Last();
            var lastDayRight = lastDay.TranslatePoint(new Point(lastDay.Bounds.Width, 0), s.Window)!.Value.X;
            Math.Abs(actionStripRight - lastDayRight).Should().BeLessThanOrEqualTo(0.5);

            s.Home.ClearFiltersCommand.Execute(null);
            Pump();
            HomeRowsMetrics.GetTwoCommands(homeView).Should().BeTrue();
            RowOf(s.Window, actionId).GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "CommandsHost")
                .Bounds.Width.Should().Be(HomeRowsMetrics.CommandsWidth(metrics, twoCommands: true));
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }
}
