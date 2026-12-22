using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Detail;
using Recordum.UI.Charts;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.Detail;
using Xunit;

namespace Recordum.UI.Tests.HabitScreen;

/// <summary>La colonna Dettaglio sull'archivio vero: che cosa mostra per ogni tipo di abitudine, come si sceglie il periodo, e
/// che chiusa non costa niente.</summary>
public sealed class DetailColumnTests(ITestOutputHelper output)
{
    private static readonly PrivateDbHost Host = new("recordum-ui-detail");

    private sealed record Opened(IServiceScope Scope, HabitScreenViewModel Vm, HabitScreenView View, Window Window) : IDisposable
    {
        public DetailColumnView Column => View.GetVisualDescendants().OfType<DetailColumnView>().Single();
        public T Named<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public void Click(Control on)
        {
            on.BringIntoView();
            PrivateDbHost.Pump();
            var p = on.TranslatePoint(new Point(on.Bounds.Width / 2, on.Bounds.Height / 2), Window)!.Value;
            Window.MouseDown(p, MouseButton.Left);
            Window.MouseUp(p, MouseButton.Left);
            PrivateDbHost.Pump();
        }

        public void Dispose() { Window.Close(); Scope.Dispose(); }
    }

    private static async Task<Opened> OpenAsync(HabitCase c, string variant = "Light", double width = 760, Func<IServiceProvider, Guid, Task>? extra = null, bool open = true, double height = 1000)
    {
        var scope = Host.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        await HabitScreenColumnsTests.ResetColumnStateAsync(scope);
        var id = await HabitCaseSeeds.SeedAsync(sp, c);
        if (extra is not null) await extra(sp, id);
        var vm = sp.GetRequiredService<HabitScreenViewModel>();
        await vm.LoadAsync(id);
        (vm.IsCronologiaOpen, vm.IsConfiguraOpen, vm.IsNoteOpen, vm.IsDiarioOpen) = (false, false, false, false);
        var view = new HabitScreenView { DataContext = vm };
        var w = new Window { Width = width, Height = height, Content = view, RequestedThemeVariant = variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light };
        ChartHost.SetRegistry(w, ChartRegistry.WithRenderer());
        w.Show();
        PrivateDbHost.Pump();
        var o = new Opened(scope, vm, view, w);
        if (!open) return o;
        vm.IsDettaglioOpen = true;
        await UntilAsync(() => vm.Detail.ShowRuns || vm.Detail.ShowTrend);
        await vm.Detail.Trend.Pending;
        await Task.Delay(60);
        PrivateDbHost.Pump();
        return o;
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static readonly string[] Sections = ["GoalSection", "TrendSection", "RunsSection", "HoursSection"];

    private static string[] Shown(Opened o) => [.. o.Column.GetVisualDescendants().OfType<Control>().Where(c => Sections.Contains(c.Name) && c.IsEffectivelyVisible).Select(c => c.Name!)];

    [AvaloniaFact]
    public async Task Closed_it_builds_nothing_and_its_button_opens_it()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(HabitCase.Action, open: false);
        o.View.GetVisualDescendants().OfType<DetailColumnView>().Should().BeEmpty();
        o.View.GetVisualDescendants().OfType<ChartPlot>().Should().BeEmpty();

        var chip = o.Named<ToggleButton>("ChipDettaglio");
        chip.GetVisualDescendants().OfType<TextBlock>().Single().Text.Should().Be("Dettaglio");
        o.Click(chip);
        o.Vm.ShowDettaglio.Should().BeTrue();
        await UntilAsync(() => o.View.GetVisualDescendants().OfType<ChartPlot>().Any(p => p.IsEffectivelyVisible));
        o.Named<Border>("DettaglioColumn").Bounds.Width.Should().BeGreaterThan(320);

        o.Click(chip);
        o.View.GetVisualDescendants().OfType<DetailColumnView>().Should().BeEmpty("chiusa si butta");
    }

    [AvaloniaTheory]
    [InlineData(HabitCase.Action, new[] { "GoalSection", "TrendSection", "RunsSection", "HoursSection" })]
    [InlineData(HabitCase.State, new[] { "GoalSection", "TrendSection", "RunsSection", "HoursSection" })]
    [InlineData(HabitCase.Journal, new[] { "GoalSection", "TrendSection", "RunsSection", "HoursSection" })]
    [InlineData(HabitCase.Abstinence, new[] { "RunsSection" })]
    public async Task Each_type_has_its_panels(HabitCase c, string[] expected)
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(c);
        Shown(o).Should().Equal(expected);
    }

    /// <summary>«Quando capita»: né giorni di fila né obiettivo, che per lei non vogliono dire niente.</summary>
    [AvaloniaFact]
    public async Task A_habit_without_a_schedule_has_no_streak_and_no_goal()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(HabitCase.Measured, extra: (sp, id) => sp.GetRequiredService<IHabitConfigService>().UpsertAsync(id, x => x.ScheduleType = ScheduleType.Free).AsTask());
        Shown(o).Should().Equal("TrendSection", "HoursSection");
    }

    [AvaloniaFact]
    public async Task The_period_is_chosen_with_one_click()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(HabitCase.Measured);
        var segments = o.Named<Panel>("TrendRanges").GetVisualDescendants().OfType<RadioButton>().ToList();
        segments.Select(s => s.Content).Should().Equal("30 giorni", "90 giorni", "Un anno", "Tutto");
        segments[0].IsChecked.Should().BeTrue();
        var before = o.Vm.Detail.Trend.Chart!.XAxis;

        o.Click(segments[1]);
        await o.Vm.Detail.Trend.Pending;
        PrivateDbHost.Pump();
        o.Vm.Detail.Trend.Range.Should().Be(TrendRange.Days90);
        o.Named<ChartHost>("TrendChart").Model!.XAxis.From.Should().BeLessThan(before.From!.Value);
        segments[0].IsChecked.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_measure_is_offered_only_when_there_is_a_choice()
    {
        using var culture = TestCulture.Pin();
        using (var one = await OpenAsync(HabitCase.Action)) one.Named<ComboBox>("TrendMeasure").IsEffectivelyVisible.Should().BeFalse();
        using var o = await OpenAsync(HabitCase.Series);
        var box = o.Named<ComboBox>("TrendMeasure");
        box.IsEffectivelyVisible.Should().BeTrue();
        box.SelectedIndex.Should().Be(0);
        box.SelectedIndex = 1;
        await o.Vm.Detail.Trend.Pending;
        PrivateDbHost.Pump();
        o.Vm.Detail.Trend.SelectedMeasure.Should().BeSameAs(o.Vm.Detail.Trend.Measures[1]);
        o.Named<ChartHost>("TrendChart").Model!.Title.Should().Contain(o.Vm.Detail.Trend.Measures[1].Name);
    }

    [AvaloniaFact]
    public async Task The_chart_tells_itself_to_a_screen_reader()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(HabitCase.Measured);
        var plot = o.Named<ChartHost>("TrendChart").GetVisualDescendants().OfType<ChartPlot>().Single();
        var name = ControlAutomationPeer.CreatePeerForElement(plot).GetName();
        name.Should().StartWith("Andamento").And.Contain("In media");
    }

    [AvaloniaFact]
    public async Task Without_a_goal_it_offers_to_set_one()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(HabitCase.Action);
        o.Named<TextBlock>("NoGoalText").IsEffectivelyVisible.Should().BeTrue();
        o.Click(o.Named<Button>("SetGoalButton"));
        o.Vm.ShowConfigura.Should().BeTrue();
        o.Vm.Editor.Goal.IsExpanded.Should().BeTrue();
    }

    private static Task Goal(IServiceProvider sp, Guid id) => sp.GetRequiredService<IGoalService>().CreateAsync(new Goal
    {
        HabitNodeId = id, TargetValue = 20, PeriodType = GoalPeriodType.Rolling, RollingDays = 30, Name = "Venti volte",
    }).AsTask();

    [AvaloniaFact]
    public async Task With_a_goal_it_says_how_far_one_is()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(HabitCase.Action, extra: Goal);
        o.Named<TextBlock>("GoalProgress").Text.Should().Be("11 di 20 volte");
        o.Named<ProgressBar>("GoalBar").Value.Should().BeApproximately(0.55, 0.001);
        o.Named<ProgressBar>("GoalBar").Maximum.Should().Be(1);
        o.Named<Button>("SetGoalButton").IsEffectivelyVisible.Should().BeFalse();
    }

    /// <summary>Una registrazione nuova si vede subito, e il grafico resta quello che era: chi lo stava leggendo non perde il posto.</summary>
    [AvaloniaFact]
    public async Task A_new_record_updates_the_chart_in_place()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(HabitCase.CounterTap);
        var view = o.Named<ChartHost>("TrendChart").Child;
        var before = o.Vm.Detail.Trend.Chart!.Series[0].Points.Sum(p => p.Y);
        var at = Host.Clock.Now.UtcDateTime;
        await o.Scope.ServiceProvider.GetRequiredService<ICompletionService>().RecordAsync(new Completion { HabitNodeId = o.Vm.Node!.Id, CompletedAt = at, CompletedAtMs = Host.Clock.UtcNowMs }, null);
        await UntilAsync(() => o.Vm.Detail.Trend.Chart!.Series[0].Points.Sum(p => p.Y) > before);
        o.Named<ChartHost>("TrendChart").Child.Should().BeSameAs(view);
    }

    [AvaloniaTheory]
    [InlineData(HabitCase.Action)]
    [InlineData(HabitCase.Measured)]
    [InlineData(HabitCase.Series)]
    [InlineData(HabitCase.Session)]
    [InlineData(HabitCase.State)]
    [InlineData(HabitCase.Abstinence)]
    public async Task Gallery(HabitCase c)
    {
        using var culture = TestCulture.Pin();
        foreach (var variant in new[] { "Light", "Dark" })
        {
            using var o = await OpenAsync(c, variant, extra: c == HabitCase.Action ? Goal : null);
            output.WriteLine(ScreenshotProbeTests.Capture(o.Window, $"detail-{c.ToString().ToLowerInvariant()}-{variant.ToLowerInvariant()}"));
            foreach (var plot in o.Column.GetVisualDescendants().OfType<ChartPlot>().Where(p => p.IsEffectivelyVisible))
                plot.Scene.IsEmpty.Should().BeFalse("i dati di esempio ci sono");
            o.Column.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.TextLayout.TextLines.Any(l => l.HasCollapsed)).Select(t => t.Text)
                .Should().BeEmpty("niente si tronca a questa larghezza");
        }
    }

    /// <summary>A 320 px, il minimo di una colonna, tutto sta dentro.</summary>
    [AvaloniaTheory]
    [InlineData(HabitCase.Series)]
    [InlineData(HabitCase.Abstinence)]
    public async Task At_its_narrowest_nothing_sticks_out(HabitCase c)
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(c, width: 344);
        output.WriteLine(ScreenshotProbeTests.Capture(o.Window, $"detail-narrow-{c.ToString().ToLowerInvariant()}"));
        var column = o.Column;
        foreach (var control in column.GetVisualDescendants().OfType<Control>().Where(x => x is TextBlock or RadioButton or ChartPlot or ComboBox && x.IsEffectivelyVisible && x.Bounds.Width > 0))
        {
            var right = control.TranslatePoint(new Point(control.Bounds.Width, 0), column)!.Value.X;
            right.Should().BeLessThanOrEqualTo(column.Bounds.Width + 0.5, $"{control.GetType().Name} «{(control as TextBlock)?.Text}» sta nella colonna");
        }
    }
}
