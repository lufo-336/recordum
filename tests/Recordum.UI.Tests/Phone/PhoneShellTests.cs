using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>La cornice del telefono (Task 5 dell'onda 4): quattro voci in basso, pagine spinte su Oggi, indietro.</summary>
public class PhoneShellTests
{
    /// <summary>Lo scope della schermata, osservabile: dice se la cornice l'ha liberato alla Pop.</summary>
    private sealed class TrackingScope(IDisposable inner) : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() { Disposed = true; inner.Dispose(); }
    }

    private sealed class TrackingFactory(ISubjectScreenFactory inner) : ISubjectScreenFactory
    {
        public List<TrackingScope> Scopes { get; } = [];
        public SubjectScreen Create()
        {
            var real = inner.Create();
            var scope = new TrackingScope(real.Scope);
            Scopes.Add(scope);
            return real with { Scope = scope };
        }
    }

    private sealed record Shown(Window Window, PhoneShell Shell, MainWindowViewModel Main, TrackingFactory Factory);

    private static async Task<Shown> ShowAsync(PrivateDbHost db)
    {
        var main = db.Provider.GetRequiredService<MainWindowViewModel>();
        var factory = new TrackingFactory(db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var shell = new PhoneShell(main, factory);
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        await main.InitializeAsync();
        PrivateDbHost.Pump();
        return new Shown(window, shell, main, factory);
    }

    private static PrivateDbHost NewDb() => new("phoneshell", s => s.AddRecordumPhoneShell());

    private static async Task<Guid> CreateHabitAsync(PrivateDbHost db, string name)
    {
        using var scope = db.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = name, Color = "#2563EB",
        });
    }

    private static async Task ActivateAsync(Shown s, Guid id)
    {
        await s.Main.Home.LoadCommand.ExecuteAsync(null);
        s.Main.Home.SelectedRow = s.Main.Home.Rows.Single(r => r.HabitNodeId == id);
        s.Main.Home.ActivateSelected();
        // Fino a schermata caricata: chi poi agisce sulla pagina non la trova a metà (spinta in corso, Node ancora null).
        for (var i = 0; i < 200 && !(s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true } && !s.Shell.Today.IsNavigating); i++)
        {
            await Task.Delay(10);
            PrivateDbHost.Pump();
        }
    }

    [AvaloniaFact]
    public async Task Has_four_tabs_in_order()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            s.Shell.Tabs.TabPlacement.Should().Be(TabPlacement.Bottom);
            s.Shell.Tabs.Pages.Cast<Page>().Select(p => p.Header).Should().Equal(
                Strings.Phone_Tab_Today, Strings.Phone_Tab_Search, Strings.Phone_Tab_Statistics, Strings.Phone_Tab_Settings);
            s.Shell.Tabs.SelectedPage.Should().BeSameAs(s.Shell.Today);
            s.Window.GetVisualDescendants().OfType<Views.HomeView>().Should().ContainSingle();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Activating_a_habit_pushes_its_page_on_Today()
    {
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            await ActivateAsync(s, id);

            s.Shell.Today.StackDepth.Should().Be(2);
            var page = s.Shell.Today.CurrentPage.Should().BeOfType<PhoneHabitPage>().Subject;
            page.Header.Should().Be("Leggere");
            page.Subject.Screen.Node!.Id.Should().Be(id);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_pops_a_pushed_page_and_disposes_its_scope()
    {
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            await ActivateAsync(s, id);
            var scope = s.Factory.Scopes.Should().ContainSingle().Subject;

            s.Shell.HandleBack().Should().BeTrue();
            for (var i = 0; i < 100 && (s.Shell.Today.StackDepth > 1 || s.Shell.Today.IsNavigating); i++) { await Task.Delay(10); PrivateDbHost.Pump(); }

            s.Shell.Today.StackDepth.Should().Be(1);
            scope.Disposed.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_on_the_root_of_Settings_selects_Today()
    {
        var s = await ShowAsync(NewDb());
        try
        {
            s.Shell.Tabs.SelectedIndex = 3;
            PrivateDbHost.Pump();

            s.Shell.HandleBack().Should().BeTrue();
            PrivateDbHost.Pump();

            s.Shell.Tabs.SelectedPage.Should().BeSameAs(s.Shell.Today);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_on_the_root_of_Today_is_not_handled()
    {
        var s = await ShowAsync(NewDb());
        try
        {
            s.Shell.HandleBack().Should().BeFalse("alla radice di Oggi la testa fa MoveTaskToBack");
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Disposing_the_shell_releases_the_pushed_pages()
    {
        // RebuildShell butta la cornice vecchia: la pagina aperta si chiude col suo scope (Review Focus 1).
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            await ActivateAsync(s, id);
            s.Shell.Dispose();
            s.Factory.Scopes.Should().ContainSingle().Which.Disposed.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_shell_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb();
        await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            PrivateDbHost.Pump();
            var labels = s.Window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            labels.Should().Contain([Strings.Phone_Tab_Today, Strings.Phone_Tab_Search, Strings.Phone_Tab_Statistics, Strings.Phone_Tab_Settings]);
            ScreenshotProbeTests.Capture(s.Window, $"phone-shell-{theme}");
        }
        finally
        {
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }
}
