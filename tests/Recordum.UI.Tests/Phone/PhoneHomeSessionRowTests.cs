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
using Recordum.Presentation.Services;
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

/// <summary>TEL5-1 / TEL5-13 / TEL5-11: riga Home con il solo ▶/■ a destra, +1 sulla cella di oggi della striscia,
/// cronometro live corto e rosso, allineamento con DayHeader e riga Libera senza «x di y» né stile scolorito.</summary>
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
    public async Task Session_row_has_play_in_commands_and_plus_one_on_today_cell_inside_360px()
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
            var todayIncrement = ButtonOf(s.Window, id, "TodayIncrement");

            quickLog.IsEffectivelyVisible.Should().BeFalse("la colonna a destra tiene un solo pulsante");
            sessionToggle.IsEffectivelyVisible.Should().BeTrue();
            todayIncrement.IsEffectivelyVisible.Should().BeTrue();

            sessionToggle.Bounds.Width.Should().BeGreaterThanOrEqualTo(HomeRowsMetrics.TouchTarget);
            sessionToggle.Bounds.Height.Should().BeGreaterThanOrEqualTo(HomeRowsMetrics.TouchTarget);
            todayIncrement.Bounds.Width.Should().BeGreaterThanOrEqualTo(32);

            var tOrigin = todayIncrement.TranslatePoint(default, s.Window)!.Value;
            var sOrigin = sessionToggle.TranslatePoint(default, s.Window)!.Value;
            var sRight = sOrigin.X + sessionToggle.Bounds.Width;

            tOrigin.X.Should().BeGreaterThanOrEqualTo(0);
            tOrigin.X.Should().BeLessThan(sOrigin.X, "+1 sulla cella di oggi sta a sinistra di ▶");
            sRight.Should().BeLessThanOrEqualTo(360);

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
            beforeText.Should().Be("● 0:00");

            // Avanza IClock + tick
            db.Clock.Now += TimeSpan.FromSeconds(42);
            ticks.TickAll();
            Pump();
            KeyFigureOf(s.Window, id).Text.Should().NotBe(beforeText).And.Be("● 0:42");

            // Ferma con ■ dopo 2m 05s totali
            db.Clock.Now += TimeSpan.FromSeconds(83);
            Tap(s.Window, ButtonOf(s.Window, id, "SessionToggle"));
            await WaitUntilAsync(() => !s.Timer.IsVisible && !row().IsSessionTimerRunning && row().SessionToggleGlyph == QuickLogGlyph.Play);

            ButtonOf(s.Window, id, "SessionToggle").GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data
                .Should().BeSameAs(playIcon);
            var summaryBlock = KeyFigureOf(s.Window, id);
            summaryBlock.Classes.Should().NotContain("live").And.NotContain("zero");
            summaryBlock.Text.Should().Be("1 · 2 min");
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task Paused_session_clock_is_not_live_red()
    {
        // TEL5-25 (e): in pausa la riga mostrava lo stesso «● 9:10» rosso di quando corre.
        using var _ = TestCulture.Pin();
        var ticks = new ManualTickSourceFactory();
        var db = NewDb(ticks);
        db.Clock.Now = Now;
        var id = await CreateSessionCounterAsync(db, "Alan Wake 2");
        var s = await ShowAsync(db);
        try
        {
            var row = () => s.Home.Rows.Single(r => r.HabitNodeId == id);
            Tap(s.Window, ButtonOf(s.Window, id, "SessionToggle"));
            await WaitUntilAsync(() => row().IsSessionTimerRunning);
            db.Clock.Now += TimeSpan.FromSeconds(42);

            await db.Provider.GetRequiredService<IActiveTimerService>().PauseAsync(id);
            await s.Home.LoadCommand.ExecuteAsync(null);
            await WaitUntilAsync(() => row().IsSessionTimerRunning && !row().IsSessionClock);
            Pump();

            var block = KeyFigureOf(s.Window, id);
            block.Text.Should().Be("● 0:42");
            block.Classes.Should().NotContain("live");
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
            Tap(s.Window, ButtonOf(s.Window, id, "TodayIncrement"));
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
            ButtonOf(s.Window, actionId, "TodayIncrement").IsEffectivelyVisible.Should().BeFalse();
            ButtonOf(s.Window, actionId, "QuickLog").IsEffectivelyVisible.Should().BeTrue();
            ButtonOf(s.Window, sessionId, "QuickLog").IsEffectivelyVisible.Should().BeFalse();
            ButtonOf(s.Window, sessionId, "SessionToggle").IsEffectivelyVisible.Should().BeTrue();
            ButtonOf(s.Window, sessionId, "TodayIncrement").IsEffectivelyVisible.Should().BeTrue();

            var sessionCmdX = ButtonOf(s.Window, sessionId, "SessionToggle").TranslatePoint(default, s.Window)!.Value.X;
            var actionCmdX = ButtonOf(s.Window, actionId, "QuickLog").TranslatePoint(default, s.Window)!.Value.X;
            Math.Abs(sessionCmdX - actionCmdX).Should().BeLessThanOrEqualTo(0.5, "▶/■ occupa lo stesso posto del log rapido delle altre righe");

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

    [AvaloniaFact]
    public async Task Session_row_does_not_widen_other_rows()
    {
        using var _ = TestCulture.Pin();
        var dbWithSession = NewDb();
        dbWithSession.Clock.Now = Now;
        var sessionId = await CreateSessionCounterAsync(dbWithSession, "Alan Wake 2");
        Guid actionId;
        using (var scope = dbWithSession.Provider.CreateScope())
            actionId = await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, HabitCase.Action);

        var dbPlain = NewDb();
        dbPlain.Clock.Now = Now;
        Guid plainActionId;
        using (var scope = dbPlain.Provider.CreateScope())
            plainActionId = await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, HabitCase.Action);

        var sWith = await ShowAsync(dbWithSession);
        var sPlain = await ShowAsync(dbPlain);
        try
        {
            var actionCmdHost = RowOf(sWith.Window, actionId).GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "CommandsHost");
            var plainCmdHost = RowOf(sPlain.Window, plainActionId).GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "CommandsHost");
            actionCmdHost.Bounds.Width.Should().Be(plainCmdHost.Bounds.Width);

            var sessionStrip = RowOf(sWith.Window, sessionId).GetVisualDescendants().OfType<HeatmapStrip>().Single();
            var actionStrip = RowOf(sWith.Window, actionId).GetVisualDescendants().OfType<HeatmapStrip>().Single();
            var sessionRight = sessionStrip.TranslatePoint(new Point(sessionStrip.Bounds.Width, 0), sWith.Window)!.Value.X;
            var actionRight = actionStrip.TranslatePoint(new Point(actionStrip.Bounds.Width, 0), sWith.Window)!.Value.X;
            Math.Abs(sessionRight - actionRight).Should().BeLessThanOrEqualTo(0.5);
        }
        finally
        {
            sWith.Window.Close();
            sWith.Shell.Dispose();
            sPlain.Window.Close();
            sPlain.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task Today_cell_adds_one_and_shows_undo()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        db.Clock.Now = Now;
        var id = await CreateSessionCounterAsync(db, "Alan Wake 2");
        var s = await ShowAsync(db);
        try
        {
            var row = () => s.Home.Rows.Single(r => r.HabitNodeId == id);
            row().TodayIncrementIsEmpty.Should().BeTrue();
            KeyFigureOf(s.Window, id).Text.Should().Be("0");

            ButtonOf(s.Window, id, "TodayIncrement").Command!.Execute(null);
            await WaitUntilAsync(() => s.Undo.IsVisible && row().KeyFigureText == "1");

            s.Undo.IsVisible.Should().BeTrue();
            row().TodayIncrementIsEmpty.Should().BeFalse();
            KeyFigureOf(s.Window, id).Text.Should().Be("1");

            using var scope = db.Provider.CreateScope();
            var completions = await scope.ServiceProvider.GetRequiredService<ICompletionService>().ListByHabitAsync(id);
            completions.Should().ContainSingle().Which.DurationSeconds.Should().BeNull();
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaTheory]
    [InlineData(HomeRows.Compact)]
    [InlineData(HomeRows.Marks)]
    [InlineData(HomeRows.Comfortable)]
    public async Task Today_cell_touch_area_is_at_least_32_by_row_height(HomeRows rows)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        db.Clock.Now = Now;
        await db.Provider.GetRequiredService<HomeRowsPreference>().SetAsync(rows);
        var id = await CreateSessionCounterAsync(db, "Alan Wake 2");
        var s = await ShowAsync(db);
        try
        {
            HomeRowsMetrics.SetTouch(s.Shell, true);
            Pump();

            var rowControl = RowOf(s.Window, id);
            var menuHost = rowControl.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "MenuHost");
            var todayIncrement = ButtonOf(s.Window, id, "TodayIncrement");
            var box = todayIncrement.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "TodayIncrementBox");
            var metrics = HomeRowsMetrics.Of(rowControl);

            todayIncrement.Bounds.Width.Should().BeGreaterThanOrEqualTo(32);
            todayIncrement.Bounds.Height.Should().BeApproximately(menuHost.Bounds.Height, 0.5);
            // Il bordo gira attorno alla cella, 2 px per lato fuori dal suo colore (review del 2026-12-14).
            box.Bounds.Width.Should().Be(metrics.Column + 4);
            box.Bounds.Height.Should().Be(metrics.CellHeight + 4);

            // La cella di oggi è l'ultima a destra della striscia: il riquadro le sta centrato sopra.
            var strip = rowControl.GetVisualDescendants().OfType<HeatmapStrip>().Single();
            var cellCenterX = strip.TranslatePoint(new Point(strip.Bounds.Width - metrics.Column / 2, 0), s.Window)!.Value.X;
            var boxCenterX = box.TranslatePoint(new Point(box.Bounds.Width / 2, 0), s.Window)!.Value.X;
            Math.Abs(cellCenterX - boxCenterX).Should().BeLessThanOrEqualTo(0.5);

            // Col dito ▶/■ ha l'area di 40 px che comincia prima del suo bordo: il +1 non ci deve finire sotto.
            var toggle = ButtonOf(s.Window, id, "SessionToggle");
            var incrementRight = todayIncrement.TranslatePoint(new Point(todayIncrement.Bounds.Width, 0), s.Window)!.Value.X;
            var toggleLeft = toggle.TranslatePoint(default, s.Window)!.Value.X;
            incrementRight.Should().BeLessThanOrEqualTo(toggleLeft + 0.5);
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task Past_day_shows_plain_plus_only()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        db.Clock.Now = Now;
        var id = await CreateSessionCounterAsync(db, "Alan Wake 2");
        var s = await ShowAsync(db);
        try
        {
            s.Home.PreviousDayCommand.Execute(null);
            Pump();

            ButtonOf(s.Window, id, "TodayIncrement").IsEffectivelyVisible.Should().BeFalse();
            ButtonOf(s.Window, id, "SessionToggle").IsEffectivelyVisible.Should().BeFalse();
            ButtonOf(s.Window, id, "QuickLog").IsEffectivelyVisible.Should().BeTrue();
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task Running_session_row_keeps_at_least_120px_for_the_name_at_360px()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        db.Clock.Now = Now;
        await db.Provider.GetRequiredService<HomeRowsPreference>().SetAsync(HomeRows.Compact);
        var id = await CreateSessionCounterAsync(db, "Allenamento a tempo");
        using (var scope = db.Provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IActiveTimerService>().StartAsync(id, TimerMode.Session);
        db.Clock.Now += TimeSpan.FromMinutes(42) + TimeSpan.FromSeconds(17);

        var s = await ShowAsync(db);
        try
        {
            KeyFigureOf(s.Window, id).Text.Should().Be("● 42:17");
            var nameBlock = RowOf(s.Window, id).GetVisualDescendants().OfType<TextBlock>()
                .Single(t => t.Text == "Allenamento a tempo");
            nameBlock.Bounds.Width.Should().BeGreaterThanOrEqualTo(120);
        }
        finally
        {
            s.Window.Close();
            s.Shell.Dispose();
        }
    }
}
