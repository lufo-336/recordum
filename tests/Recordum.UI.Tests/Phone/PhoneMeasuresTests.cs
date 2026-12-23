// TestCulture.Pin() fissa it-IT.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Controls;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Recordum.UI.Views.Rows;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Onda 4, Task 12 (spec §9.4): sul telefono la Home usa le misure del mockup (righe da dito, comando di 32)
/// e ogni comando della riga ha un'area attiva di almeno 40 × 40; i nomi nella panoramica del gruppo non si
/// riducono a due lettere a 360 px (sonda del 2026-11-10, punto 7). Il computer resta com'è.</summary>
public class PhoneMeasuresTests
{
    private const double MinTarget = 40;

    private static void Pump()
    {
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        Dispatcher.UIThread.RunJobs();
    }

    private static Point Center(Visual v, Visual root) =>
        v.TranslatePoint(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2), root)!.Value;

    /// <summary>L'area attiva si misura col tocco vero: i punti a 19,5 px dal centro, nelle quattro direzioni, devono
    /// cadere sul comando (o dentro).</summary>
    private static void AssertTouchTarget(Window window, Control command, string what)
    {
        var c = Center(command, window);
        var half = MinTarget / 2 - 0.5;
        foreach (var (dx, dy) in new[] { (-half, 0.0), (half, 0.0), (0.0, -half), (0.0, half) })
        {
            var hit = window.InputHitTest(new Point(c.X + dx, c.Y + dy)) as Visual;
            hit.Should().NotBeNull($"{what}: tocco a ({dx}, {dy}) dal centro");
            (ReferenceEquals(hit, command) || command.IsVisualAncestorOf(hit!)).Should()
                .BeTrue($"{what}: il tocco a ({dx}, {dy}) dal centro deve prendere il comando, non {hit!.GetType().Name}");
        }
    }

    private static (Window W, HomeView V) ShowManifest(string theme, HomeRows style, bool touch)
    {
        var vm = ManifestHome.Home(ManifestHome.Rows(ManifestHome.Today), style);
        var view = new HomeView { DataContext = vm };
        var host = new Border { Child = view };
        if (touch) HomeRowsMetrics.SetTouch(host, true);
        var w = new Window
        {
            Width = 360, Height = 780, Content = host,
            RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light,
        };
        w.Show();
        vm.LoadCommand.Execute(null);
        Pump();
        return (w, view);
    }

    [Fact]
    public void Touch_compact_follows_the_mockup_and_the_computer_is_unchanged()
    {
        var phone = HomeRowsMetrics.For(HomeRows.Compact, touch: true);
        phone.Command.Should().Be(32);
        phone.Column.Should().Be(22);
        phone.HeaderInitials.Should().BeTrue();
        phone.RowHeight.Should().BeGreaterThanOrEqualTo(MinTarget, "il comando ha 40 px d'area dentro la riga");

        foreach (var rows in Enum.GetValues<HomeRows>())
        {
            HomeRowsMetrics.For(rows, touch: false).Should().Be(HomeRowsMetrics.For(rows), "il computer non cambia");
            HomeRowsMetrics.For(rows, touch: true).RowHeight.Should().BeGreaterThanOrEqualTo(MinTarget, rows.ToString());
        }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public void Phone_home_compact_has_finger_targets(string theme)
    {
        using var culture = TestCulture.Pin();
        var (w, view) = ShowManifest(theme, HomeRows.Compact, touch: true);
        try
        {
            var metrics = HomeRowsMetrics.For(HomeRows.Compact, touch: true);
            var habitRows = view.GetVisualDescendants().OfType<HabitRow>().ToList();
            habitRows.Should().HaveCount(9);
            habitRows.Should().OnlyContain(r => r.FindControl<Grid>("MenuHost")!.Bounds.Height == metrics.RowHeight);

            foreach (var row in habitRows)
            {
                var name = ((HomeRowViewModel)row.DataContext!).Name;
                var quick = row.FindControl<Button>("QuickLog")!;
                if (!quick.IsEffectivelyVisible) continue;
                // A vista il comando resta di 32 (mockup); l'area attiva è più grande.
                var face = quick.GetVisualDescendants().OfType<ContentPresenter>().First();
                face.Bounds.Width.Should().BeApproximately(metrics.Command, 0.5, name);
                AssertTouchTarget(w, quick, $"comando di {name}");
            }

            var chevron = view.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Classes.Contains("chevron"));
            AssertTouchTarget(w, chevron, "freccia del gruppo");

            ScreenshotProbeTests.Capture(w, $"phone-home-compact-{theme}");
        }
        finally
        {
            w.Close();
        }
    }

    [AvaloniaFact]
    public void On_the_computer_the_command_stays_as_it_was()
    {
        using var culture = TestCulture.Pin();
        var (w, view) = ShowManifest("light", HomeRows.Compact, touch: false);
        try
        {
            var quick = view.GetVisualDescendants().OfType<HabitRow>().First().FindControl<Button>("QuickLog")!;
            quick.Bounds.Width.Should().Be(HomeRowsMetrics.For(HomeRows.Compact).Command);
        }
        finally
        {
            w.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_phone_shell_turns_on_the_touch_measures()
    {
        var db = new PrivateDbHost("phonemeasures", s => s.AddRecordumPhoneShell());
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var shell = new PhoneShell(home, db.Provider.GetRequiredService<TimerStatusBarViewModel>(),
            db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        try
        {
            await home.LoadCommand.ExecuteAsync(null);
            PrivateDbHost.Pump();

            var homeView = window.GetVisualDescendants().OfType<HomeView>().Single();
            HomeRowsMetrics.GetTouch(homeView).Should().BeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Group_overview_names_stay_whole_at_360(string theme)
    {
        using var culture = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = new PrivateDbHost("phonemeasures", s => s.AddRecordumPhoneShell());
        Guid group;
        string[] names = ["Diario del cibo", "Stretching", "Letto rifatto"];
        using (var scope = db.Provider.CreateScope())
        {
            var nodes = scope.ServiceProvider.GetRequiredService<IHabitNodeService>();
            group = await nodes.CreateAsync(new HabitNode { NodeType = NodeType.Group, Name = "Routine del mattino", Color = "#808080" });
            foreach (var n in names)
                await nodes.CreateAsync(new HabitNode
                {
                    NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = n, Color = "#2563EB", ParentId = group,
                });
        }
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var shell = new PhoneShell(home, db.Provider.GetRequiredService<TimerStatusBarViewModel>(),
            db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        try
        {
            await home.LoadCommand.ExecuteAsync(null);
            PrivateDbHost.Pump();
            home.SelectRowCommand.Execute(home.Rows.Single(r => r.HabitNodeId == group));
            for (var i = 0; i < 200 && !(shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true } && !shell.Today.IsNavigating); i++)
            {
                await Task.Delay(10);
                PrivateDbHost.Pump();
            }
            for (var i = 0; i < 30; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }

            var page = shell.Today.CurrentPage.Should().BeOfType<PhoneHabitPage>().Subject;
            foreach (var n in names)
            {
                var block = page.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.Text == n && t.IsEffectivelyVisible && t.FindAncestorOfType<HabitRow>() is not null)
                    .Should().ContainSingle(n).Subject;
                // Il piano: si accorciano le colonne, non si taglia il nome (questi nomi stanno interi a 360 px).
                var whole = new TextLayout(n, new Typeface(block.FontFamily, block.FontStyle, block.FontWeight),
                    block.FontSize, Brushes.Black);
                block.Bounds.Width.Should().BeGreaterThanOrEqualTo(whole.Width - 0.5, $"\"{n}\" si legge intero");
                var row = block.FindAncestorOfType<HabitRow>()!;
                HomeRowsMetrics.GetTouch(row).Should().BeTrue("anche le righe della panoramica sono da dito");
                row.FindControl<Grid>("MenuHost")!.Bounds.Height.Should().BeGreaterThanOrEqualTo(MinTarget, n);
            }
            ScreenshotProbeTests.Capture(window, $"phone-group-overview-{theme}");
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = before;
        }
    }
}
