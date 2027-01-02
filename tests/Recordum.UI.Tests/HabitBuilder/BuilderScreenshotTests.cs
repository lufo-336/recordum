using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Services;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Recordum.UI.Views.HabitBuilder;
using Xunit;

namespace Recordum.UI.Tests.HabitBuilder;

/// <summary>F2b-9.3: il selettore dei template e il builder con anteprima, in chiaro e in scuro. I PNG si guardano;
/// ogni schermata ha la sua asserzione strutturale (mai il PNG da solo).</summary>
public class BuilderScreenshotTests(ITestOutputHelper output)
{
    private static readonly PrivateDbHost Host = new("recordum-ui-bshots");

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 150 && !done(); i++) { await Task.Delay(20); PrivateDbHost.Pump(); }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static ThemeVariant Theme(string variant) => variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task The_template_picker_renders_in_both_themes(string variant)
    {
        using var culture = TestCulture.Pin();
        using (var scope = Host.Provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("ui.workspace", new WorkspaceState().ToJson());
        var (window, vm) = await ShellFixture.OpenMainWindowAsync(Host.Provider.GetRequiredService<MainWindowViewModel>());
        var launcher = (AvaloniaHabitTemplatePickerLauncher)Host.Provider.GetRequiredService<IHabitTemplatePickerLauncher>();
        Window? picker = null;
        launcher.WindowCreatedForTests += w => { picker = w; w.RequestedThemeVariant = Theme(variant); };
        _ = vm.Home.OpenNewHabitCommand.ExecuteAsync(null);
        try
        {
            await UntilAsync(() => picker is { IsVisible: true });
            PrivateDbHost.Pump();
            output.WriteLine(ScreenshotProbeTests.Capture(picker!, $"picker-{variant.ToLowerInvariant()}"));

            picker!.ActualThemeVariant.Should().Be(Theme(variant));
            var options = picker.GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.IsEffectivelyVisible).ToList();
            options.Should().HaveCountGreaterThanOrEqualTo(8, "i template ufficiali sono visibili");
            options.Select(o => o.Bounds.Height).Should().OnlyContain(h => h > 20, "ogni voce e' disegnata, non collassata");
        }
        finally { picker?.Close(); window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task The_builder_with_a_live_preview_renders_in_both_themes(string variant)
    {
        using var culture = TestCulture.Pin();
        using var scope = Host.Provider.CreateScope();
        var vm = scope.ServiceProvider.GetRequiredService<HabitBuilderViewModel>();
        await vm.InitializeAsync();
        var view = new HabitBuilderView { DataContext = vm };
        // Lo sfondo della finestra vera (RecordumWindow): senza, il PNG in scuro usciva su nero puro.
        var frame = new Border { Child = view };
        frame[!Border.BackgroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("Brush.Background");
        var w = new Window { Width = 1100, Height = 900, Content = frame, RequestedThemeVariant = Theme(variant) };
        try
        {
            vm.Name = "Acqua";
            w.Show();
            PrivateDbHost.Pump();
            view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AddQuantityButton")
                .Command!.Execute(Recordum.Core.Enums.FieldNature.Quantity);
            PrivateDbHost.Pump();
            vm.DerivedType.Should().Be(Recordum.Core.Bridge.HabitType.Counter);
            output.WriteLine(ScreenshotProbeTests.Capture(w, $"builder-{variant.ToLowerInvariant()}"));

            w.ActualThemeVariant.Should().Be(Theme(variant));
            var host = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PreviewHost");
            var pane = host.Child.Should().BeOfType<BuilderPreviewPane>().Subject;
            pane.IsEffectivelyVisible.Should().BeTrue();
            pane.GetVisualDescendants().OfType<TextBlock>().Should().Contain(t => t.Text == "Acqua", "l'anteprima porta il nome scritto");
            var row = pane.GetVisualDescendants().OfType<Recordum.UI.Controls.RowPreview>().Should().ContainSingle("la riga d'anteprima nuova (2b)").Subject;
            row.Model.Should().BeSameAs(vm.Preview!.HomeRow);
            row.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Tint").IsEffectivelyVisible.Should().BeTrue();
            view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NameBox").Text.Should().Be("Acqua");
        }
        finally { w.Close(); }
    }

    // ---- Onda 3a Task 5: i cinque blocchi ---------------------------------------------------------------

    private static async Task<(IServiceScope Scope, HabitBuilderViewModel Vm, HabitBuilderView View, Window Window)> OpenFramedAsync(
        string variant, double width, double height)
    {
        var scope = Host.Provider.CreateScope();
        var vm = scope.ServiceProvider.GetRequiredService<HabitBuilderViewModel>();
        await vm.InitializeAsync();
        var view = new HabitBuilderView { DataContext = vm };
        var frame = new Border { Child = view };
        frame[!Border.BackgroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("Brush.Background");
        var w = new Window { Width = width, Height = height, Content = frame, RequestedThemeVariant = Theme(variant) };
        w.Show();
        PrivateDbHost.Pump();
        return (scope, vm, view, w);
    }

    private static void Settle()
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        PrivateDbHost.Pump();
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task The_creator_shows_its_blocks(string variant)
    {
        using var culture = TestCulture.Pin();
        var (scope, vm, view, w) = await OpenFramedAsync(variant, 1100, 1000);
        try
        {
            vm.Name = "Acqua";
            vm.AddFieldCommand.Execute(Recordum.Core.Enums.FieldNature.Quantity);
            vm.Fields[0].Name = "Bicchieri";
            Settle();
            output.WriteLine(ScreenshotProbeTests.Capture(w, $"builder-blocks-{variant.ToLowerInvariant()}"));

            var stack = BuilderBlocksTests.Named<StackPanel>(view, "BlocksStack");
            BuilderBlocksTests.BlockTitles(stack).OrderBy(t => BuilderBlocksTests.Top(t, view)).Select(t => t.Text).Should().Equal(
                Strings.Editor_Block_Identity, Strings.Editor_Block_Record, Strings.Editor_Block_When);
            var home = BuilderBlocksTests.BlockTitles(BuilderBlocksTests.Named<Border>(view, "PreviewHost")).Should().ContainSingle().Subject;
            home.Text.Should().Be(Strings.Editor_Block_Home);
            BuilderBlocksTests.Left(home, view).Should().BeGreaterThan(stack.Bounds.Right, "la Home e' la colonna di destra");
            foreach (var n in new[] { "AddQuantityButton", "AddTimeButton", "AddScaleButton", "AddTextButton" })
                BuilderBlocksTests.Named<Button>(view, n).Bounds.Height.Should().BeGreaterThan(40, $"{n}: la tessera porta titolo e riga");
        }
        finally { w.Close(); scope.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task The_creator_shows_what_each_choice_asks_beside_it(string variant)
    {
        using var culture = TestCulture.Pin();
        var (scope, vm, view, w) = await OpenFramedAsync(variant, 1100, 1300);
        try
        {
            vm.Name = "Corsa";
            vm.AddFieldCommand.Execute(Recordum.Core.Enums.FieldNature.Quantity);
            vm.GoalBrick.HasGoal = true;
            vm.GoalBrick.Target = 3m;
            vm.GoalBrick.Period = Recordum.Presentation.ViewModels.Goals.GoalPeriodChoice.LastDays;
            vm.SessionBrick.HasSession = true;
            Settle();
            BuilderBlocksTests.Named<ScrollViewer>(view, "BlocksScroll").ScrollToEnd();
            Settle();
            output.WriteLine(ScreenshotProbeTests.Capture(w, $"builder-choices-{variant.ToLowerInvariant()}"));

            foreach (var n in new[] { "RollingDaysBox", "SegmentsList", "GoalPeriodBox", "GoalTargetUnit", "StreakModeHelp", "StreakRecoveryHelp" })
            {
                var c = BuilderBlocksTests.Named<Control>(view, n);
                c.IsEffectivelyVisible.Should().BeTrue(n);
                c.Bounds.Height.Should().BeGreaterThan(0, n);
            }
            BuilderBlocksTests.Named<TextBox>(view, "RollingDaysBox").Text.Should().Be("7");
            BuilderBlocksTests.Named<Button>(view, "LaunchButton").IsEffectivelyEnabled.Should().BeTrue();
        }
        finally { w.Close(); scope.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task The_narrow_creator_puts_the_preview_above_the_blocks(string variant)
    {
        using var culture = TestCulture.Pin();
        var (scope, vm, view, w) = await OpenFramedAsync(variant, 600, 1000);
        try
        {
            vm.Name = "Acqua";
            vm.AddFieldCommand.Execute(Recordum.Core.Enums.FieldNature.Quantity);
            vm.GoalBrick.HasGoal = true;
            vm.GoalBrick.Target = 3m;
            vm.GoalBrick.Period = Recordum.Presentation.ViewModels.Goals.GoalPeriodChoice.LastDays;
            vm.SessionBrick.HasSession = true;
            Settle();
            output.WriteLine(ScreenshotProbeTests.Capture(w, $"builder-narrow-{variant.ToLowerInvariant()}"));

            var host = BuilderBlocksTests.Named<Border>(view, "PreviewHost");
            host.IsEffectivelyVisible.Should().BeTrue();
            // Telefono onda 4, Task 8b: stretto, l'anteprima della riga sta in cima (mockup della cornice, schermo 3b).
            BuilderBlocksTests.Top(host, view).Should().BeLessThan(
                BuilderBlocksTests.Top(BuilderBlocksTests.Named<StackPanel>(view, "WhenBlock"), view), "l'anteprima sale sopra i blocchi");
            var overflow = view.GetVisualDescendants().OfType<Control>()
                .Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0)
                .Select(c => (c, right: c.TranslatePoint(new Avalonia.Point(c.Bounds.Width, 0), view)!.Value.X))
                .Where(x => x.right > 600.5)
                .Select(x => $"{x.c.GetType().Name}#{x.c.Name} → {x.right:F0}")
                .ToList();
            overflow.Should().BeEmpty("a 600 px nessun controllo esce dal bordo destro");
            var blocks = BuilderBlocksTests.Named<StackPanel>(view, "BlocksStack");
            host.Parent.Should().BeSameAs(blocks, "a 600 px l'anteprima sta fra i blocchi");
            blocks.Children.IndexOf(host).Should().Be(0, "a 600 px l'anteprima è il primo blocco");
            // GIO-25: il titolo di una tessera sta nella sua colonna ("Testo libero" finiva sotto il "+").
            foreach (var tile in new[] { "AddQuantityButton", "AddTimeButton", "AddScaleButton", "AddTextButton" })
            {
                var title = BuilderBlocksTests.Named<Button>(view, tile).GetVisualDescendants().OfType<Grid>().First()
                    .Children.OfType<TextBlock>().Single();
                title.TextLayout.WidthIncludingTrailingWhitespace.Should().BeLessThanOrEqualTo(title.Bounds.Width + 0.5, tile);
            }

            // Di nuovo largo: l'anteprima torna colonna fissa a destra.
            w.Width = 1100;
            Settle();
            var grid = BuilderBlocksTests.Named<Grid>(view, "LayoutGrid");
            host.Parent.Should().BeSameAs(grid);
            Grid.GetColumn(host).Should().Be(1);
            grid.ColumnDefinitions[1].ActualWidth.Should().BeApproximately(360, 0.5);
            BuilderBlocksTests.Left(host, view).Should().BeGreaterThan(BuilderBlocksTests.Named<ScrollViewer>(view, "BlocksScroll").Bounds.Right - 1);
        }
        finally { w.Close(); scope.Dispose(); }
    }

    // ---- Onda 3a Task 7: il creatore caricato da un modello ufficiale, in italiano --------------------------------

    /// <summary>Il blocco «Serie» qui non ha un posto: lo dicono l'anteprima, che ne chiede i campi, e la riga «Dal modello arrivano anche».</summary>
    [AvaloniaFact]
    public async Task A_template_with_two_blocks_shows_what_it_brings()
    {
        using var culture = TestCulture.Pin();
        var (scope, vm, view, w) = await OpenFramedAsync("Light", 1100, 1100);
        try
        {
            await vm.LoadTemplateAsync(Guid.Parse("00000003-0000-0000-0000-000000000002"));   // Workout log
            Settle();
            output.WriteLine(ScreenshotProbeTests.Capture(w, "builder-from-blocks-template-light"));

            var line = BuilderBlocksTests.Named<TextBlock>(view, "BroughtByTemplate");
            (line.IsEffectivelyVisible, line.Text).Should().Be((true, "Dal modello arrivano anche: Serie. Si cambiano in Configura."));
            view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).Should().Contain("Ripetizioni", "l'anteprima chiede anche i campi del blocco");
            vm.SessionBrick.Segments.Select(s => s.Name).Should().Equal("Lavoro", "Riposo");
        }
        finally { w.Close(); scope.Dispose(); }
    }

    [AvaloniaFact]
    public async Task The_creator_loaded_from_the_sleep_template_speaks_italian()
    {
        using var culture = TestCulture.Pin();
        var (scope, vm, view, w) = await OpenFramedAsync("Light", 1100, 1100);
        try
        {
            await vm.LoadTemplateAsync(Guid.Parse("00000003-0000-0000-0000-000000000005"));   // Sleep tracker
            Settle();
            BuilderBlocksTests.Named<ScrollViewer>(view, "BlocksScroll").Offset = new Vector(0, 0);
            Settle();
            output.WriteLine(ScreenshotProbeTests.Capture(w, "builder-from-template-light"));

            BuilderBlocksTests.Named<TextBox>(view, "NameBox").Text.Should().Be("Monitor del sonno");
            vm.Fields.Select(f => f.Name).Should().Equal("Ore dormite", "Qualità del sonno");
            var record = BuilderBlocksTests.Named<StackPanel>(view, "BlocksStack");
            record.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text)
                .Should().Contain(["Ore dormite", "Qualità del sonno", "Notte", "Pisolino"], "campi e serie sono nel blocco, tradotti");
            BuilderBlocksTests.Named<ItemsControl>(view, "FieldList").GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible).Select(t => t.Text)
                .Should().Contain([Strings.HabitBuilder_Field_Unit, Strings.Editor_Field_Scale], "ogni tendina ha la sua etichetta (UX-12)");
            BuilderBlocksTests.Named<CheckBox>(view, "RepeatableCheck").IsChecked.Should().BeTrue();
            var pane = BuilderBlocksTests.Named<Border>(view, "PreviewHost").Child.Should().BeOfType<BuilderPreviewPane>().Subject;
            pane.GetVisualDescendants().OfType<TextBlock>().Should().Contain(t => t.Text == "Monitor del sonno", "l'anteprima porta il nome tradotto");
            BuilderBlocksTests.Named<Button>(view, "LaunchButton").IsEffectivelyEnabled.Should().BeTrue("il modello si crea cosi' com'e'");
        }
        finally { w.Close(); scope.Dispose(); }
    }
}
