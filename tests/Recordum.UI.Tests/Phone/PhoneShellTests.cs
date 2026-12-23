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

    private static async Task<Guid> CreateHabitAsync(PrivateDbHost db, string name, Guid? parent = null)
    {
        using var scope = db.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = name, Color = "#2563EB", ParentId = parent,
        });
    }

    private static async Task<Guid> CreateGroupAsync(PrivateDbHost db, string name)
    {
        using var scope = db.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Group, Name = name, Color = "#808080",
        });
    }

    private static async Task PumpAsync(int times = 30)
    {
        for (var i = 0; i < times; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
    }

    private static PhoneHabitPage Top(Shown s) => s.Shell.Today.CurrentPage.Should().BeOfType<PhoneHabitPage>().Subject;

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

    [AvaloniaTheory]
    [InlineData("it-IT", "Scheda 1 di 4: Oggi", "Scheda 3 di 4: Statistiche")]
    [InlineData("en-US", "Tab 1 of 4: Today", "Tab 3 of 4: Statistics")]
    public async Task The_page_in_front_is_announced_in_the_language_of_the_app(string culture, string first, string third)
    {
        using var _ = TestCulture.Pin(culture);
        var s = await ShowAsync(NewDb());
        try
        {
            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(s.Shell.Tabs);
            peer.GetName().Should().Be(first);
            s.Shell.Tabs.SelectedIndex = 2;
            PrivateDbHost.Pump();
            peer.GetName().Should().Be(third);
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
            page.Header.Should().BeNull();
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;
            view.GetVisualDescendants().OfType<TextBlock>()
                .Single(t => t.Name == "HabitName" && t.IsEffectivelyVisible).Text.Should().Be("Leggere");
            page.Subject.Screen.Node!.Id.Should().Be(id);
        }
        finally { s.Window.Close(); }
    }

    /// <summary>Di ciò che è nel cestino non c'è una schermata da aprire: dalla riga si ripristina.</summary>
    [AvaloniaFact]
    public async Task A_row_of_the_trash_opens_no_page()
    {
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        using (var scope = db.Provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().SoftDeleteAsync(id);
        var s = await ShowAsync(db);
        try
        {
            await s.Home.SwitchTabCommand.ExecuteAsync(HomeTab.Trash);
            PrivateDbHost.Pump();

            s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
            await PumpAsync();

            s.Shell.Today.StackDepth.Should().Be(1);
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
    public async Task Back_from_a_page_leaves_no_selection_border_on_the_row()
    {
        // TEL5-25 (d): tornati dalla pagina la riga restava evidenziata, un segno senza significato sul telefono.
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            await BackAsync(s);
            await PumpAsync();

            s.Home.Rows.Single(r => r.HabitNodeId == id).IsSelected.Should().BeTrue("la selezione resta: la usa SelectedRowClicked");
            var block = s.Window.GetVisualDescendants().OfType<Border>()
                .Single(b => b.Classes.Contains("habitblock") && b.DataContext is HomeRowViewModel { HabitNodeId: var h } && h == id);
            block.BorderThickness.Should().Be(default(Thickness));
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_day_arrows_do_not_move_when_the_date_label_grows()
    {
        // TEL5-25 (a): dopo «Giorno prima» l'etichetta diventa «… · ieri» e le frecce si spostavano: il secondo tocco andava a vuoto.
        var db = NewDb();
        await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            Button Arrow(string name) => s.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
            double X(string name) => Arrow(name).TranslatePoint(default, s.Window)!.Value.X;
            await PumpAsync();
            var prevBefore = X("PrevDayButton");
            var nextBefore = X("NextDayButton");

            s.Home.PreviousDayCommand.Execute(null);
            await PumpAsync();

            X("PrevDayButton").Should().Be(prevBefore);
            X("NextDayButton").Should().Be(nextBefore);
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

    [AvaloniaFact]
    public async Task A_group_opens_on_today_even_with_the_home_on_another_day()
    {
        // Come sul computer: un gruppo resta su oggi, come la sua Panoramica (review Argon, secondo giro, 1).
        var db = NewDb();
        var group = await CreateGroupAsync(db, "Mattina");
        await CreateHabitAsync(db, "Meditare", group);
        var s = await ShowAsync(db);
        try
        {
            s.Home.PreviousDayCommand.Execute(null);
            await PumpAsync();
            await TapAsync(s, group);

            var screen = Top(s).Subject.Screen;
            screen.SelectedDay.Should().Be(screen.CurrentDay);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_habit_opened_from_another_day_lands_on_that_day()
    {
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            s.Home.PreviousDayCommand.Execute(null);
            await PumpAsync();
            var yesterday = s.Home.SelectedDay;
            await TapAsync(s, id);

            Top(s).Subject.Screen.SelectedDay.Should().Be(yesterday);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Tapping_a_child_in_the_group_overview_opens_the_child()
    {
        var db = NewDb();
        var group = await CreateGroupAsync(db, "Mattina");
        var child = await CreateHabitAsync(db, "Meditare", group);
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, group);
            Top(s).Subject.Screen.Panoramica.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == child));
            for (var i = 0; i < 200 && !(s.Shell.Today.StackDepth == 3 && !s.Shell.Today.IsNavigating && Top(s).Subject.Screen.HasNode); i++)
                await PumpAsync(1);

            s.Shell.Today.StackDepth.Should().Be(3);
            Top(s).HabitNodeId.Should().Be(child);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_selection_change_while_a_page_is_open_does_not_push_another()
    {
        // Frecce sulla tastiera o una selezione multipla ridotta a una riga: la Home non è a schermo, non si apre niente.
        var db = NewDb();
        var a = await CreateHabitAsync(db, "Leggere");
        var b = await CreateHabitAsync(db, "Correre");
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, a);
            s.Home.SelectedRow = s.Home.Rows.Single(r => r.HabitNodeId == b);
            await PumpAsync();

            s.Shell.Today.StackDepth.Should().Be(2);
            Top(s).HabitNodeId.Should().Be(a);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Opening_the_habit_already_on_top_from_another_tab_goes_back_to_it()
    {
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var page = Top(s);
            s.Shell.Tabs.SelectedIndex = 3;
            PrivateDbHost.Pump();

            (await s.Shell.PushHabitAsync(id, "Leggere", null)).Should().BeSameAs(page);

            s.Shell.Tabs.SelectedPage.Should().BeSameAs(s.Shell.Today);
            s.Shell.Today.StackDepth.Should().Be(2);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Pop_to_root_disposes_every_pushed_scope()
    {
        var db = NewDb();
        var group = await CreateGroupAsync(db, "Mattina");
        var child = await CreateHabitAsync(db, "Meditare", group);
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, group);
            (await s.Shell.PushHabitAsync(child, "Meditare", null)).Should().NotBeNull();
            s.Factory.Scopes.Should().HaveCount(2);

            await s.Shell.Today.PopToRootAsync();
            await PumpAsync();

            s.Factory.Scopes.Should().OnlyContain(x => x.Disposed);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_with_a_sheet_open_over_a_pushed_page_closes_only_the_sheet()
    {
        // Review Focus 3 del piano.
        var db = NewDb();
        var id = await CreateHabitAsync(db, "Leggere");
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var shown = s.Shell.Sheet.ShowAsync(new TextBlock { Text = "foglio" });
            PrivateDbHost.Pump();

            s.Shell.HandleBack().Should().BeTrue();
            PrivateDbHost.Pump();

            shown.IsCompleted.Should().BeTrue("indietro chiude il foglio");
            (await shown).Should().BeNull();
            s.Shell.Sheet.IsOpen.Should().BeFalse();
            s.Shell.Today.StackDepth.Should().Be(2, "la pagina spinta resta");
        }
        finally { s.Window.Close(); }
    }


    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_confirm_png(string theme)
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
            var shell = s.Shell;
            var asked = new PhoneConfirmationDialog(() => shell.Sheet)
                .ConfirmAsync("Eliminare definitivamente?", "«Lettura» e il suo contenuto verranno rimossi e non potranno essere recuperati.", Strings.Confirm_Delete);
            for (var i = 0; i < 30; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }

            var buttons = s.Window.GetVisualDescendants().OfType<Button>()
                .Where(b => Equals(b.Content, Strings.Confirm_Delete) || Equals(b.Content, Strings.Dialog_Cancel)).ToList();
            buttons.Should().HaveCount(2);
            buttons.Should().OnlyContain(b => b.Bounds.Width >= 300, "i pulsanti sono larghi quanto il foglio, vicini al pollice");
            buttons[0].Bounds.Width.Should().BeApproximately(buttons[1].Bounds.Width, 0.5);
            buttons[0].Content.Should().Be(Strings.Confirm_Delete, "il distruttivo sta sopra");
            ScreenshotProbeTests.Capture(s.Window, $"phone-confirm-{theme}");

            shell.Sheet.Close(null);
            (await asked).Should().BeFalse();
        }
        finally
        {
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }
}
