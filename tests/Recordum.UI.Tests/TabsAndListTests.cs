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
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Recordum.UI.Views.Rows;
using Xunit;

namespace Recordum.UI.Tests;

/// <summary>L'elenco a sinistra e le schede a destra dicono la stessa cosa: la riga accesa è quella dell'abitudine che si guarda.</summary>
public sealed class TabsAndListTests : IDisposable
{
    private readonly IDisposable _culture = TestCulture.Pin();
    private readonly PrivateDbHost _host = new("recordum-ui-tabslist");
    private MainWindow? _window;
    public void Dispose()
    {
        _window?.Close();
        _culture.Dispose();
    }

    private async Task<Guid> HabitAsync(string name)
    {
        using var scope = _host.Provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(
            new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = name, Color = "#2F7FC1" });
    }

    private static async Task SettleAsync()
    {
        for (var i = 0; i < 20; i++) { PrivateDbHost.Pump(); await Task.Delay(10); }
    }

    /// <summary>Due abitudini aperte dall'elenco, ognuna nella sua scheda fissata; davanti c'è la seconda.</summary>
    private async Task<(MainWindowViewModel Vm, Guid First, Guid Second)> TwoTabsAsync()
    {
        var (first, second) = (await HabitAsync("Corsa"), await HabitAsync("Lettura"));
        var (window, vm) = await ShellFixture.OpenMainWindowAsync(_host.Provider.CreateScope().ServiceProvider.GetRequiredService<MainWindowViewModel>());
        _window = window;
        foreach (var id in new[] { first, second })
        {
            vm.Home.SelectRowCommand.Execute(vm.Home.Rows.Single(r => r.HabitNodeId == id));
            await SettleAsync();
            vm.Home.ActivateSelected();   // Invio: la scheda resta
            await SettleAsync();
        }
        vm.Workspace.Tabs.Select(t => t.SubjectId).Should().Equal(first, second);
        vm.Workspace.ActiveSubjectTab!.SubjectId.Should().Be(second);
        return (vm, first, second);
    }

    [AvaloniaFact]
    public async Task The_row_lit_in_the_list_is_the_one_of_the_tab_in_front()
    {
        var (vm, first, second) = await TwoTabsAsync();

        vm.Workspace.ActivateTab(vm.Workspace.Tabs[0]);   // dalla striscia
        await SettleAsync();
        vm.Home.SelectedRow!.HabitNodeId.Should().Be(first);
        vm.Workspace.ActiveSubjectTab!.SubjectId.Should().Be(first);

        vm.Workspace.CloseTab(vm.Workspace.Tabs[0]);
        await SettleAsync();
        vm.Home.SelectedRow!.HabitNodeId.Should().Be(second, "chiusa una scheda, davanti c'è l'altra");

        vm.Workspace.CloseTab(vm.Workspace.Tabs[0]);
        await SettleAsync();
        vm.Home.SelectedRow.Should().BeNull("non si guarda più nessuna abitudine");
    }

    /// <summary>Alla pressione del tasto destro l'abitudine si apriva, l'elenco si stringeva, e al rilascio sotto il puntatore non
    /// c'era più la riga: con l'elenco a tutta larghezza il menu non compariva mai.</summary>
    [AvaloniaFact]
    public async Task A_right_click_in_the_full_width_list_shows_the_menu_and_leaves_the_list_as_it_is()
    {
        await HabitAsync("Corsa");
        var (window, vm) = await ShellFixture.OpenMainWindowAsync(_host.Provider.CreateScope().ServiceProvider.GetRequiredService<MainWindowViewModel>());
        _window = window;
        await SettleAsync();
        var row = window.GetVisualDescendants().OfType<HabitRow>().Single();
        var p = row.TranslatePoint(new Point(row.Bounds.Width * 0.6, row.Bounds.Height / 2), window)!.Value;

        window.MouseDown(p, MouseButton.Right);
        await SettleAsync();
        window.MouseUp(p, MouseButton.Right);
        await SettleAsync();

        var menu = row.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "MenuHost").ContextMenu;
        menu.Should().NotBeNull();
        menu!.IsOpen.Should().BeTrue();
        vm.Workspace.Tabs.Should().BeEmpty();
    }

    /// <summary>Un clic dopo l'altro sull'elenco riusa la stessa scheda, sul giorno che l'elenco mostra.</summary>
    [AvaloniaFact]
    public async Task A_click_after_another_reuses_the_preview_and_keeps_its_row_lit()
    {
        var (first, second) = (await HabitAsync("Corsa"), await HabitAsync("Lettura"));
        var (window, vm) = await ShellFixture.OpenMainWindowAsync(_host.Provider.CreateScope().ServiceProvider.GetRequiredService<MainWindowViewModel>());
        _window = window;
        vm.Home.PreviousDayCommand.Execute(null);
        foreach (var id in new[] { first, second, first })
        {
            vm.Home.SelectRowCommand.Execute(vm.Home.Rows.Single(r => r.HabitNodeId == id));
            await SettleAsync();

            vm.Workspace.Tabs.Should().ContainSingle().Which.SubjectId.Should().Be(id);
            vm.Workspace.ActiveSubjectTab!.SubjectId.Should().Be(id);
            vm.Workspace.ActiveSubjectTab.Screen.SelectedDay.Should().Be(vm.Home.SelectedDay);
            vm.Home.SelectedRow!.HabitNodeId.Should().Be(id);
        }
    }

    /// <summary>Cercare un'altra abitudine nasconde la riga di quella che si guarda: la schermata resta, e finita la ricerca la riga
    /// torna accesa.</summary>
    [AvaloniaFact]
    public async Task A_search_does_not_close_what_one_is_looking_at()
    {
        var (vm, _, second) = await TwoTabsAsync();

        vm.Home.SearchText = "corsa";
        await SettleAsync();
        vm.Home.Rows.Should().ContainSingle();
        vm.Workspace.ActiveSubjectTab!.SubjectId.Should().Be(second);
        vm.Home.SelectedRow.Should().BeNull();

        vm.Home.SearchText = null;
        await SettleAsync();
        vm.Home.SelectedRow!.HabitNodeId.Should().Be(second);
        vm.Workspace.ActiveSubjectTab!.SubjectId.Should().Be(second);
    }

    /// <summary>Archiviare l'abitudine che si guarda la toglie da questo elenco: si torna all'elenco, come per dire che è successo. La sua
    /// scheda resta nella striscia.</summary>
    [AvaloniaFact]
    public async Task Archiving_what_one_is_looking_at_goes_back_to_the_list()
    {
        var (vm, first, second) = await TwoTabsAsync();

        await vm.Home.Rows.Single(r => r.HabitNodeId == second).ArchiveCommand.ExecuteAsync(null);
        await SettleAsync();

        vm.Home.Rows.Select(r => r.HabitNodeId).Should().Equal(first);
        vm.Workspace.ActiveSubjectTab.Should().BeNull();
        vm.Home.SelectedRow.Should().BeNull();
        vm.Workspace.Tabs.Should().HaveCount(2);
    }

    /// <summary>Cestinarla chiude anche la sua scheda: davanti viene quella accanto, come chiudendola a mano.</summary>
    [AvaloniaFact]
    public async Task Trashing_what_one_is_looking_at_shows_the_tab_beside()
    {
        var (vm, first, second) = await TwoTabsAsync();

        await vm.Home.Rows.Single(r => r.HabitNodeId == second).SoftDeleteCommand.ExecuteAsync(null);
        await SettleAsync();

        vm.Workspace.Tabs.Should().ContainSingle();
        vm.Workspace.ActiveSubjectTab!.SubjectId.Should().Be(first);
        vm.Home.SelectedRow!.HabitNodeId.Should().Be(first);
    }

    /// <summary>Più righe scelte servono a spostarle o cestinarle insieme: tornano all'elenco intero e restano scelte.</summary>
    [AvaloniaFact]
    public async Task Choosing_several_rows_keeps_them_chosen()
    {
        var (vm, first, second) = await TwoTabsAsync();

        vm.Home.SelectInteractive(vm.Home.Rows.Single(r => r.HabitNodeId == first), ctrl: true, shift: false);
        await SettleAsync();
        vm.Workspace.ActiveSubjectTab.Should().BeNull();
        vm.Home.Rows.Where(r => r.IsSelected).Select(r => r.HabitNodeId).Should().BeEquivalentTo([first, second]);

        vm.Workspace.ActivateTab(vm.Workspace.Tabs[0]);
        await SettleAsync();
        vm.Home.Rows.Where(r => r.IsSelected).Select(r => r.HabitNodeId).Should().Equal(first);
    }

    /// <summary>Registrare ricarica l'elenco, e l'elenco rimette la sua riga scelta: prima quella riga riportava davanti la sua scheda, e
    /// chi aveva appena segnato la corsa si trovava sulla lettura.</summary>
    [AvaloniaFact]
    public async Task Recording_in_a_tab_does_not_bring_another_one_to_the_front()
    {
        var (vm, first, _) = await TwoTabsAsync();
        vm.Workspace.ActivateTab(vm.Workspace.Tabs[0]);
        await SettleAsync();

        await ((ActionQuickAddViewModel)vm.Workspace.ActiveSubjectTab!.Screen.QuickAdd!).ToggleCommand.ExecuteAsync(null);
        await SettleAsync();

        vm.Home.Rows.Single(r => r.HabitNodeId == first).IsDoneOnDay.Should().BeTrue("l'elenco si è ricaricato");
        vm.Workspace.ActiveSubjectTab!.SubjectId.Should().Be(first);
        vm.Home.SelectedRow!.HabitNodeId.Should().Be(first);
    }
}
