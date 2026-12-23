using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels;
using Recordum.UI.Charts;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Recordum.UI.Views.Charts;
using Xunit;

namespace Recordum.UI.Tests.Charts;

/// <summary>Le Statistiche dentro la finestra: come ci si arriva, e che cosa fanno i tasti mentre la Home non si vede.</summary>
public sealed class ChartsWindowTests
{
    private static readonly PrivateDbHost Host = new("recordum-ui-charts-window");
    private static Guid _habit;

    private static async Task<(MainWindow Window, MainWindowViewModel Vm)> OpenAsync()
    {
        using var scope = Host.Provider.CreateScope();
        if (_habit == Guid.Empty)
            _habit = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(
                new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "Corsa", Color = "#2F7FC1" });
        var charts = scope.ServiceProvider.GetRequiredService<IChartService>();
        foreach (var old in await charts.ListAsync()) await charts.DeleteAsync(old.Id);
        return await ShellFixture.OpenMainWindowAsync(Host.Provider.GetRequiredService<MainWindowViewModel>());
    }

    private static void Press(Window w, PhysicalKey key, RawInputModifiers with = RawInputModifiers.None)
    {
        w.KeyPressQwerty(key, with);
        w.KeyReleaseQwerty(key, with);
        PrivateDbHost.Pump();
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static T Named<T>(Window w, string name) where T : Control => w.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);

    [AvaloniaFact]
    public async Task Ctrl_4_opens_them_and_nothing_is_built_before()
    {
        using var culture = TestCulture.Pin();
        var (window, vm) = await OpenAsync();
        try
        {
            window.GetVisualDescendants().OfType<ChartsView>().Should().BeEmpty();
            Press(window, PhysicalKey.Digit4, RawInputModifiers.Control);
            await UntilAsync(() => vm.Charts.IsEmpty);
            var view = window.GetVisualDescendants().OfType<ChartsView>().Single();
            view.IsEffectivelyVisible.Should().BeTrue();
            window.GetVisualDescendants().OfType<HomeView>().Single().IsEffectivelyVisible.Should().BeFalse();
            await UntilAsync(() => Named<Button>(window, "CreateFirstButton").IsFocused);

            Press(window, PhysicalKey.Digit1, RawInputModifiers.Control);
            view.IsEffectivelyVisible.Should().BeFalse();
            window.GetVisualDescendants().OfType<HomeView>().Single().IsEffectivelyVisible.Should().BeTrue();

            // Dalla barra è la stessa vista, non una nuova.
            var rail = Named<Button>(window, "ChartsButton");
            var p = rail.TranslatePoint(new Point(16, 16), window)!.Value;
            window.MouseDown(p, MouseButton.Left);
            window.MouseUp(p, MouseButton.Left);
            PrivateDbHost.Pump();
            window.GetVisualDescendants().OfType<ChartsView>().Single().Should().BeSameAs(view);
            view.IsEffectivelyVisible.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    /// <summary>Canc con la Home nascosta sposterebbe nel cestino un'abitudine che non si vede.</summary>
    [AvaloniaFact]
    public async Task The_keys_of_the_home_do_nothing_while_it_is_not_on_screen()
    {
        using var culture = TestCulture.Pin();
        var (window, vm) = await OpenAsync();
        try
        {
            vm.Home.SelectedRow = vm.Home.Rows.Single(r => r.HabitNodeId == _habit);
            await UntilAsync(() => vm.Workspace.ActiveSubjectTab?.Screen.HasNode == true);
            var screen = vm.Workspace.ActiveSubjectTab!.Screen;
            screen.IsCronologiaOpen = true;
            PrivateDbHost.Pump();

            Press(window, PhysicalKey.Digit4, RawInputModifiers.Control);
            await UntilAsync(() => vm.Charts.IsEmpty);
            window.FocusManager!.Focus(null);
            foreach (var key in new[] { PhysicalKey.Delete, PhysicalKey.F2, PhysicalKey.Escape, PhysicalKey.Space, PhysicalKey.ArrowLeft }) Press(window, key);
            Press(window, PhysicalKey.W, RawInputModifiers.Control);
            Press(window, PhysicalKey.E, RawInputModifiers.Control);
            await Task.Delay(50);
            PrivateDbHost.Pump();

            vm.CurrentWorkspace.Should().Be(AppWorkspace.Charts);
            vm.Workspace.Tabs.Should().ContainSingle("la scheda nascosta resta aperta");
            screen.IsCronologiaOpen.Should().BeTrue("e le sue colonne pure");
            vm.Home.SelectedRow.Should().NotBeNull("Canc sposta nel cestino, ma solo ciò che si vede");
            vm.Home.SelectedRow!.IsRenaming.Should().BeFalse();
            vm.Home.DaysBack.Should().Be(0);
            vm.Home.SelectedRow.IsCompletedToday.Should().BeFalse("Spazio registra, ma solo ciò che si vede");
            using var scope = Host.Provider.CreateScope();
            var node = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().GetAsync(_habit);
            node.Should().NotBeNull("l'abitudine non è finita nel cestino");
            node!.IsArchived.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    /// <summary>Un modulo a metà resta lì: si va a controllare una cosa nella Home e si torna. Esc e Invio, altrove, non lo toccano.</summary>
    [AvaloniaFact]
    public async Task A_form_left_halfway_is_still_there()
    {
        using var culture = TestCulture.Pin();
        var (window, vm) = await OpenAsync();
        try
        {
            Press(window, PhysicalKey.Digit4, RawInputModifiers.Control);
            await UntilAsync(() => vm.Charts.IsEmpty);
            vm.Charts.NewCommand.Execute(null);
            await UntilAsync(() => vm.Charts.Builder.Habits is { Count: > 0 });
            PrivateDbHost.Pump();
            vm.Charts.Builder.Series[0].SelectedHabit = vm.Charts.Builder.Habits![0];
            Named<TextBox>(window, "NameBox").Text = "Le mie corse";
            Press(window, PhysicalKey.Escape);
            vm.Charts.IsBuilderOpen.Should().BeTrue("Esc non butta via quello che si è scritto");

            Press(window, PhysicalKey.Digit1, RawInputModifiers.Control);
            Press(window, PhysicalKey.Enter);
            Press(window, PhysicalKey.Escape);
            await Task.Delay(50);
            vm.Charts.IsBuilderOpen.Should().BeTrue();
            Press(window, PhysicalKey.Digit4, RawInputModifiers.Control);
            await UntilAsync(() => window.GetVisualDescendants().OfType<TextBox>().Any(t => t.Name == "NameBox" && t.IsEffectivelyVisible));
            Named<TextBox>(window, "NameBox").Text.Should().Be("Le mie corse");
        }
        finally { window.Close(); }
    }
}
