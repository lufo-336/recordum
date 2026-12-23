using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Quick;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Recordum.UI.Views.Rows;
using Xunit;

namespace Recordum.UI.Tests;

/// <summary>Archivio e Cestino a schermo: sulla riga c'è «Ripristina» al posto dei comandi per registrare, il menu dice che cosa torna,
/// e i tasti fanno quello che fa il menu.</summary>
public class HomeArchiveAndTrashViewTests
{
    private sealed class Asker : IConfirmationDialog
    {
        public bool Answer { get; set; }
        public List<string> Asked { get; } = [];
        public Task<bool> ConfirmAsync(string title, string message, string confirmLabel) { Asked.Add(message); return Task.FromResult(Answer); }
    }

    private sealed record Lists(Window W, HomeView View, HomeViewModel Vm, FakeHabitNodeService Nodes, FakePurgeService Purge, Asker Ask, Guid Group)
    {
        public Control Row(string name) => View.GetVisualDescendants().OfType<UserControl>()
            .Single(c => c is HabitRow or GroupRow && ((HomeRowViewModel)c.DataContext!).Name == name);
        public Button Button(string row, string name) => Row(row).GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
        public void Press(PhysicalKey key, RawInputModifiers with = RawInputModifiers.None) { W.KeyPressQwerty(key, with); Pump(); }
    }

    private static void Pump()
    {
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    }

    private static Lists Show(HomeTab tab, double width = 900)
    {
        var group = Guid.NewGuid();
        HomeTreeRow[] rows =
        [
            RowFixture.Row(group, "Mente", "#7A5AC8", type: null, childCount: 1) with { IsArchived = tab == HomeTab.Archived },
            RowFixture.Row(Guid.NewGuid(), "Lettura", type: HabitType.Counter, parent: group) with { HasSessionTimer = true, SortOrder = 1 },
        ];
        var query = new FakeHabitTreeQueryService();
        (tab == HomeTab.Trash ? query.Trash : query.Rows).AddRange(rows);
        var (nodes, purge, ask) = (new FakeHabitNodeService(), new FakePurgeService(), new Asker());
        var vm = new HomeViewModel(query, nodes, purge, quickActions: new QuickActionHandlerSelector([]), confirm: ask);
        var view = new HomeView { DataContext = vm };
        var w = new Window { Width = width, Height = 500, Content = view };
        w.Show();
        vm.LoadCommand.Execute(null);
        if (tab != HomeTab.Active) vm.SwitchTabCommand.Execute(tab);
        Pump();
        return new Lists(w, view, vm, nodes, purge, ask, group);
    }

    [AvaloniaTheory]
    [InlineData(HomeTab.Active)]
    [InlineData(HomeTab.Archived)]
    [InlineData(HomeTab.Trash)]
    public void Out_of_the_home_the_button_of_a_row_brings_it_back(HomeTab tab)
    {
        using var _ = TestCulture.Pin();
        var h = Show(tab);
        var away = tab != HomeTab.Active;

        h.Button("Mente", "BringBack").IsEffectivelyVisible.Should().Be(away);
        h.Button("Lettura", "BringBack").IsEffectivelyVisible.Should().Be(away);
        h.Button("Lettura", "SessionToggle").IsEffectivelyVisible.Should().Be(!away);
        h.Button("Lettura", "TodayIncrement").IsEffectivelyVisible.Should().Be(!away);
        if (!away) { h.W.Close(); return; }

        // Il pulsante sta dove stava quello per registrare, uno sotto l'altro, e dice a voce che cosa torna.
        var (group, child) = (h.Button("Mente", "BringBack"), h.Button("Lettura", "BringBack"));
        group.TranslatePoint(new Point(group.Bounds.Width, 0), h.View)!.Value.X
            .Should().BeApproximately(child.TranslatePoint(new Point(child.Bounds.Width, 0), h.View)!.Value.X, 8);
        AutomationProperties.GetName(group).Should().Be(tab == HomeTab.Trash ? "Ripristina" : "Ripristina dall'archivio");
        AutomationProperties.GetName(child).Should().Be("Ripristina il gruppo «Mente»");
        ToolTip.GetTip(child).Should().Be("Ripristina il gruppo «Mente»");

        var at = child.TranslatePoint(new Point(child.Bounds.Width / 2, child.Bounds.Height / 2), h.W)!.Value;
        h.W.MouseMove(at);
        h.W.MouseDown(at, MouseButton.Left);
        h.W.MouseUp(at, MouseButton.Left);
        Pump();
        if (tab == HomeTab.Trash) h.Nodes.Restored.Should().Equal(h.Group);
        else h.Nodes.ArchivedCalls.Should().Equal((h.Group, false));
        h.W.Close();
    }

    [AvaloniaTheory]
    [InlineData(HomeTab.Archived)]
    [InlineData(HomeTab.Trash)]
    public void The_menu_of_a_habit_of_a_group_says_that_the_group_comes_back(HomeTab tab)
    {
        using var _ = TestCulture.Pin();
        var h = Show(tab);
        IEnumerable<object?> Menu(string row)
        {
            var host = h.Row(row).GetLogicalDescendants().OfType<Grid>().Single(g => g.Name == "MenuHost");
            host.RaiseEvent(new ContextRequestedEventArgs());
            Pump();
            var shown = host.ContextMenu!.Items.OfType<MenuItem>().Where(i => i.IsVisible).Select(i => i.Header).ToList();
            host.ContextMenu.Close();
            Pump();
            return shown;
        }

        Menu("Lettura").Should().Contain("Ripristina il gruppo «Mente»");
        Menu("Mente").Should().Contain(tab == HomeTab.Trash ? "Ripristina" : "Ripristina dall'archivio");
        h.W.Close();
    }

    [AvaloniaFact]
    public void In_the_trash_Canc_asks_to_delete_for_good_and_Ctrl_E_does_nothing()
    {
        var h = Show(HomeTab.Trash);
        h.Vm.SelectedRow = h.Vm.Rows.Single(r => r.Name == "Lettura");
        Pump();

        h.Press(PhysicalKey.E, RawInputModifiers.Control);
        h.Nodes.ArchivedCalls.Should().BeEmpty("ciò che è nel cestino non si archivia: il servizio lo rifiuterebbe con un errore");

        h.Press(PhysicalKey.Delete);
        h.Ask.Asked.Should().ContainSingle();
        h.Purge.Purged.Should().BeEmpty("ha risposto no");
        h.Nodes.SoftDeleted.Should().BeEmpty();

        h.Ask.Answer = true;
        h.Press(PhysicalKey.Delete);
        h.Purge.Purged.Should().ContainSingle();
        h.W.Close();
    }

    [AvaloniaFact]
    public void In_the_archive_Ctrl_E_brings_the_group_back_from_one_of_its_habits()
    {
        var h = Show(HomeTab.Archived);
        h.Vm.SelectedRow = h.Vm.Rows.Single(r => r.Name == "Lettura");
        Pump();

        h.Press(PhysicalKey.E, RawInputModifiers.Control);

        h.Nodes.ArchivedCalls.Should().Equal((h.Group, false));
        h.W.Close();
    }
}
