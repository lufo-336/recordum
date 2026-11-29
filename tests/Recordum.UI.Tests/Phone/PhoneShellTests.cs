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
using Recordum.Presentation.ViewModels.Timer;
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

    private sealed record Shown(Window Window, PhoneShell Shell, HomeViewModel Home, TrackingFactory Factory);

    private static async Task<Shown> ShowAsync(PrivateDbHost db)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var timer = db.Provider.GetRequiredService<TimerStatusBarViewModel>();
        var factory = new TrackingFactory(db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var shell = new PhoneShell(home, timer, factory);
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        await home.LoadCommand.ExecuteAsync(null);
        PrivateDbHost.Pump();
        return new Shown(window, shell, home, factory);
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

    /// <summary>Il tocco vero su una riga: HomeView esegue SelectRowCommand (prima volta seleziona, poi SelectedRowClicked).</summary>
    private static async Task TapAsync(Shown s, Guid id)
    {
        s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
        await WaitForPageAsync(s);
    }

    private static async Task WaitForPageAsync(Shown s)
    {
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
            await TapAsync(s, id);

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
            await TapAsync(s, id);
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
            await TapAsync(s, id);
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

    [Theory]
    [InlineData(800, true, 497, 303, 303)]   // S21: vista 800, tastiera aperta dalla 497 in giù
    [InlineData(800, false, 497, 303, 0)]    // chiusa
    [InlineData(800, true, 800, 0, 0)]       // aperta ma senza area coperta (tastiera fisica)
    public void Keyboard_inset_is_the_covered_height_only_while_open(double view, bool open, double top, double height, double expected)
    {
        var state = open ? Avalonia.Controls.Platform.InputPaneState.Open : Avalonia.Controls.Platform.InputPaneState.Closed;
        PhoneShell.KeyboardInset(view, state, new Rect(0, top, 360, height)).Should().Be(expected);
    }

    private static async Task BackAsync(Shown s)
    {
        s.Shell.HandleBack().Should().BeTrue();
        for (var i = 0; i < 100 && (s.Shell.Today.StackDepth > 1 || s.Shell.Today.IsNavigating); i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
    }

    [AvaloniaFact]
    public async Task Tapping_the_selected_row_again_after_back_reopens_it()
    {
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            await BackAsync(s);

            await TapAsync(s, id);   // la riga è rimasta scelta: è SelectedRowClicked ad aprire

            s.Shell.Today.StackDepth.Should().Be(2);
            s.Factory.Scopes.Should().HaveCount(2);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_home_restoring_its_selection_does_not_open_a_page()
    {
        // GIO-11: dopo un filtro o una ricarica la Home rimette la selezione da sola; non è un tocco dell'utente.
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            await BackAsync(s);
            var before = s.Home.SelectedRow;

            s.Home.DaysBack += 1;
            for (var i = 0; i < 20; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }

            s.Home.SelectedRow.Should().NotBeSameAs(before, "la Home ha rifatto le righe e rimesso la selezione");
            s.Shell.Today.StackDepth.Should().Be(1);
            s.Factory.Scopes.Should().ContainSingle();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_while_a_page_is_entering_is_absorbed_and_the_late_load_is_harmless()
    {
        // Review Argon 2: indietro a metà spinta non fa un Pop concorrente né manda l'app in secondo piano.
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
            s.Shell.Today.IsNavigating.Should().BeTrue("la spinta è ancora in corso");
            s.Shell.HandleBack().Should().BeTrue();
            await WaitForPageAsync(s);
            await BackAsync(s);

            s.Shell.Today.StackDepth.Should().Be(1);
            s.Factory.Scopes.Should().ContainSingle().Which.Disposed.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }
}
