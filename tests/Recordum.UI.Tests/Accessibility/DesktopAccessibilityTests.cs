using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Enums;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Tests.HabitScreen;
using Recordum.UI.Views.HabitBuilder;
using Recordum.UI.Views.HabitScreen;
using Xunit;

namespace Recordum.UI.Tests.Accessibility;

/// <summary>TEL5-22 sul computer: ogni colonna di ogni caso d'abitudine, con le sezioni di Configura aperte, si deve poter
/// ascoltare. Le schermate fotografate le controlla già <see cref="ScreenshotProbeTests.Capture"/>.</summary>
public sealed class DesktopAccessibilityTests
{
    private static readonly PrivateDbHost Host = new("recordum-ui-a11y");

    [AvaloniaTheory]
    [InlineData(HabitCase.Action)]
    [InlineData(HabitCase.CounterTap)]
    [InlineData(HabitCase.Measured)]
    [InlineData(HabitCase.Series)]
    [InlineData(HabitCase.Session)]
    [InlineData(HabitCase.State)]
    [InlineData(HabitCase.Abstinence)]
    [InlineData(HabitCase.Journal)]
    public async Task Every_column_of_a_habit_can_be_heard(HabitCase habitCase)
    {
        using var culture = TestCulture.Pin();
        using var scope = Host.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        await HabitScreenColumnsTests.ResetColumnStateAsync(scope);
        var id = await HabitCaseSeeds.SeedAsync(sp, habitCase);
        foreach (var column in new[] { "Cronologia", "Dettaglio", "Note", "Configura", "Diario" })
        {
            var vm = sp.GetRequiredService<HabitScreenViewModel>();
            await vm.LoadAsync(id);
            (vm.IsCronologiaOpen, vm.IsDettaglioOpen, vm.IsNoteOpen, vm.IsConfiguraOpen, vm.IsDiarioOpen) =
                (column == "Cronologia", column == "Dettaglio", column == "Note", column == "Configura", column == "Diario");
            var window = new Window { Width = 1300, Height = 2600, Content = new HabitScreenView { DataContext = vm } };
            window.Show();
            await Task.Delay(150);
            PrivateDbHost.Pump();
            var sections = window.GetVisualDescendants().OfType<ToggleButton>().Where(t => t.Classes.Contains("configrow")).ToList();
            foreach (var section in sections) section.IsChecked = true;
            PrivateDbHost.Pump();
            await Task.Delay(60);
            PrivateDbHost.Pump();
            try
            {
                if (column == "Configura") sections.Count.Should().BeGreaterThan(3, "le sezioni di Configura devono essere aperte per essere controllate");
                AccessibilityProbe.Problems(window).Should().BeEmpty($"{habitCase}, colonna {column}");
            }
            finally { window.Close(); }
        }
    }

    /// <summary>Un selettore di data è una casella più un pulsante: il nome dato al selettore non arrivava a nessuno dei due.</summary>
    [AvaloniaFact]
    public void A_date_picker_says_its_name_on_the_field_and_what_its_button_does()
    {
        using var culture = TestCulture.Pin();
        var picker = new CalendarDatePicker();
        AutomationProperties.SetName(picker, "Dal");
        var window = new Window { Width = 300, Height = 200, Content = picker };
        window.Show();
        PrivateDbHost.Pump();
        try
        {
            string? Said<T>(string part) where T : Control => ControlAutomationPeer
                .CreatePeerForElement(picker.GetVisualDescendants().OfType<T>().Single(c => c.Name == part)).GetName();
            Said<TextBox>("PART_TextBox").Should().Be("Dal");
            Said<Button>("PART_Button").Should().Be("Apri il calendario");
            picker.GetVisualDescendants().OfType<TextBox>().Single().PlaceholderText.Should().Be("Scegli un giorno", "e non «<dd/MM/yyyy>»");
            AccessibilityProbe.Problems(window).Should().BeEmpty();
        }
        finally { window.Close(); }
    }

    [Fact]
    public void Every_date_picker_of_the_app_has_a_name()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Recordum.slnx"))) dir = dir.Parent;
        var pickers = Directory.EnumerateFiles(Path.Combine(dir!.FullName, "src", "Recordum.UI", "Views"), "*.axaml", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"<CalendarDatePicker\s[^>]*>").Select(m => (File: Path.GetFileName(f), Text: m.Value)))
            .ToList();
        pickers.Should().HaveCountGreaterThan(4);
        pickers.Where(p => !p.Text.Contains("AutomationProperties.Name=", StringComparison.Ordinal)).Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Every_piece_of_the_creator_can_be_heard()
    {
        using var culture = TestCulture.Pin();
        using var scope = Host.Provider.CreateScope();
        var vm = scope.ServiceProvider.GetRequiredService<HabitBuilderViewModel>();
        await vm.InitializeAsync();
        vm.Name = "Corsa";
        var window = new Window { Width = 1100, Height = 2400, Content = new HabitBuilderView { DataContext = vm } };
        window.Show();
        PrivateDbHost.Pump();
        foreach (var nature in Enum.GetValues<FieldNature>())
        {
            if (vm.AddFieldCommand.CanExecute(nature)) vm.AddFieldCommand.Execute(nature);
            PrivateDbHost.Pump();
        }
        foreach (var expander in window.GetVisualDescendants().OfType<Expander>()) expander.IsExpanded = true;
        PrivateDbHost.Pump();
        try
        {
            vm.Fields.Should().NotBeEmpty();
            AccessibilityProbe.Problems(window).Should().BeEmpty();
        }
        finally { window.Close(); }
    }
}
