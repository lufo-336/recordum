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
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Recordum.UI.Views.Rows;
using Xunit;

namespace Recordum.UI.Tests;

/// <summary>Visto nell'app: Invio nella casella di rinomina lasciava la Home vuota, con i dati al loro posto. Servizi e bus veri.</summary>
public class HomeRenameTests
{
    private static readonly PrivateDbHost Host = new("recordum-ui-home-rename");

    [AvaloniaFact]
    public async Task Renaming_with_Enter_keeps_the_list_on_screen()
    {
        using var scope = Host.Provider.CreateScope();
        var nodes = scope.ServiceProvider.GetRequiredService<IHabitNodeService>();
        foreach (var name in new[] { "Camminata", "Lettura" })
            await nodes.CreateAsync(new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = name, Color = "#2F8FB0" });
        var vm = scope.ServiceProvider.GetRequiredService<HomeViewModel>();
        var view = new HomeView { DataContext = vm };
        var w = new Window { Width = 900, Height = 600, Content = view };
        w.Show();
        await vm.LoadCommand.ExecuteAsync(null);
        PrivateDbHost.Pump();

        vm.Rows.Single(r => r.Name == "Camminata").BeginRenameCommand.Execute(null);
        PrivateDbHost.Pump();
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible && b.Text == "Camminata");
        box.Focus();
        box.SelectAll();
        w.KeyTextInput("Passeggiata");
        w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        for (var i = 0; i < 10; i++) { await Task.Delay(20); PrivateDbHost.Pump(); }

        vm.Rows.Select(r => r.Name).Should().Contain("Passeggiata");
        view.GetVisualDescendants().OfType<HabitRow>().Count(r => r.IsEffectivelyVisible).Should().Be(2, "l'elenco resta a schermo");
        w.Close();
    }
}
