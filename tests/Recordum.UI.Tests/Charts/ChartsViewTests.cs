using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Charts;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.UI.Charts;
using Recordum.UI.Controls;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Charts;
using Xunit;

namespace Recordum.UI.Tests.Charts;

/// <summary>Le Statistiche come le usa una persona, col mouse, sull'archivio vero: fare un grafico, cambiarlo, toglierlo.</summary>
public sealed class ChartsViewTests(ITestOutputHelper output)
{
    private static readonly Answer Confirm = new();
    private static readonly PrivateDbHost Host = new("recordum-ui-charts", s => s.AddSingleton<IConfirmationDialog>(Confirm));

    private sealed class Answer : IConfirmationDialog
    {
        public bool Yes { get; set; } = true;
        public string? Asked { get; private set; }
        public Task<bool> ConfirmAsync(string title, string message, string confirmLabel) { Asked = message; return Task.FromResult(Yes); }
    }

    private sealed record Opened(IServiceScope Scope, ChartsWorkspaceViewModel Vm, ChartsView View, Window Window) : IDisposable
    {
        public IChartService Charts => Scope.ServiceProvider.GetRequiredService<IChartService>();

        public IEnumerable<T> All<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().Where(c => c.Name == name && c.IsEffectivelyVisible);
        public T Named<T>(string name) where T : Control => All<T>(name).Single();
        public bool Shows(string name) => All<Control>(name).Any();
        public string Text(string name) => Named<TextBlock>(name).Text ?? "";

        public void Click(Control on)
        {
            on.BringIntoView();
            PrivateDbHost.Pump();
            var p = on.TranslatePoint(new Point(on.Bounds.Width / 2, on.Bounds.Height / 2), Window)!.Value;
            Window.MouseDown(p, MouseButton.Left);
            Window.MouseUp(p, MouseButton.Left);
            PrivateDbHost.Pump();
        }

        public void Choose(string segment)
        {
            Click(View.GetVisualDescendants().OfType<RadioButton>().Single(r => r.IsEffectivelyVisible && (r.Content as string == segment || Avalonia.Automation.AutomationProperties.GetName(r) == segment)));
        }

        /// <summary>Sceglie l'abitudine nella riga, come farebbe il menu a discesa, e aspetta le sue misure.</summary>
        public async Task PickAsync(int row, Guid habit)
        {
            var box = All<ComboBox>("HabitBox").ElementAt(row);
            box.SelectedItem = box.Items.OfType<HomeTreeRow>().Single(h => h.HabitNodeId == habit);
            await Vm.Builder.Series[row].WhenMeasuresLoaded;
            await PreviewAsync();
        }

        public async Task PreviewAsync()
        {
            await Vm.Builder.RefreshPreviewAsync();
            PrivateDbHost.Pump();
        }

        public async Task SaveAsync()
        {
            Click(Named<Button>("SaveButton"));
            await UntilAsync(() => !Vm.IsBuilderOpen);
            await Vm.Pending;
            PrivateDbHost.Pump();
        }

        public void Dispose() { Window.Close(); Scope.Dispose(); }
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static readonly Dictionary<HabitCase, Guid> Seeded = [];

    private static async Task<Guid> HabitAsync(HabitCase c, string name, string color)
    {
        if (Seeded.TryGetValue(c, out var id)) return id;
        using var scope = Host.Provider.CreateScope();
        id = await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, c);
        await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().UpdateAsync(id, n => (n.Name, n.Color) = (name, color));
        return Seeded[c] = id;
    }

    private static Task<Guid> ReadingAsync() => HabitAsync(HabitCase.Measured, "Lettura", "#2F7FC1");
    private static Task<Guid> MoodAsync() => HabitAsync(HabitCase.State, "Umore", "#C98A1E");
    private static Task<Guid> GymAsync() => HabitAsync(HabitCase.Series, "Palestra", "#5F9A3C");

    private static async Task<Opened> OpenAsync(string variant = "Light", double width = 1180, double height = 760, Func<IChartService, Task>? seed = null, PrivateDbHost? host = null)
    {
        var scope = (host ?? Host).Provider.CreateScope();
        var charts = scope.ServiceProvider.GetRequiredService<IChartService>();
        foreach (var old in await charts.ListAsync()) await charts.DeleteAsync(old.Id);
        if (seed is not null) await seed(charts);
        var vm = scope.ServiceProvider.GetRequiredService<ChartsWorkspaceViewModel>();
        var view = new ChartsView { DataContext = vm };
        var w = new Window { Width = width, Height = height, Content = view, RequestedThemeVariant = variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light };
        ChartHost.SetRegistry(w, ChartRegistry.WithRenderer());
        w.Show();
        await vm.LoadAsync();
        PrivateDbHost.Pump();
        return new Opened(scope, vm, view, w);
    }

    private static Task SaveChartAsync(IChartService charts, string name, ChartKind kind, ChartConfig config, params ChartSeries[] rows)
        => charts.CreateAsync(new Chart { Name = name, ChartType = ChartKindParser.ToToken(kind), ConfigJson = config.ToJson() }, [.. rows.Select((r, i) => { r.SortOrder = i; return r; })]).AsTask();

    private static ChartSeries Of(Guid habit) => new() { Id = Guid.NewGuid(), HabitNodeId = habit };

    // ---- il primo grafico ----

    [AvaloniaFact]
    public async Task With_no_charts_it_says_what_they_are_for_and_offers_to_make_one()
    {
        using var culture = TestCulture.Pin();
        await ReadingAsync();
        using var o = await OpenAsync();
        o.Shows("EmptyState").Should().BeTrue();
        o.Shows("ChartList").Should().BeFalse();
        o.View.GetVisualDescendants().OfType<ChartBuilderView>().Should().BeEmpty("il modulo si costruisce quando serve");

        o.Click(o.Named<Button>("CreateFirstButton"));
        await UntilAsync(() => o.Shows("HabitBox"));
        o.Shows("EmptyState").Should().BeFalse();
        o.Text("BuilderTitle").Should().Be("Nuovo grafico");
        o.Text("PreviewEmpty").Should().Be("Scegli un'abitudine: il grafico compare qui.");
        o.Named<Button>("SaveButton").IsEffectivelyEnabled.Should().BeFalse("senza un'abitudine non c'è niente da salvare");
        o.Named<ComboBox>("HabitBox").IsKeyboardFocusWithin.Should().BeTrue("il pulsante appena premuto non c'è più: si continua da qui");
    }

    [AvaloniaFact]
    public async Task A_habit_is_chosen_seen_and_saved()
    {
        using var culture = TestCulture.Pin();
        var reading = await ReadingAsync();
        using var o = await OpenAsync();
        o.Click(o.Named<Button>("CreateFirstButton"));
        await UntilAsync(() => o.Shows("HabitBox"));
        await o.PickAsync(0, reading);

        o.Shows("PreviewEmpty").Should().BeFalse();
        o.Text("PictureTitle").Should().Be("Lettura · pagine");
        o.Text("PictureCaption").Should().Be("31 lug – 28 ott 2026, settimana per settimana");
        o.View.GetVisualDescendants().OfType<ChartPlot>().Should().ContainSingle(p => p.IsEffectivelyVisible);
        o.Named<TextBox>("NameBox").PlaceholderText.Should().Be("Lettura · pagine");

        await o.SaveAsync();
        o.Shows("SaveButton").Should().BeFalse();
        o.Named<ListBox>("ChartList").ItemCount.Should().Be(1);
        o.Text("ChartTitle").Should().Be("Lettura · pagine");
        o.Text("ChartCaption").Should().Be("31 lug – 28 ott 2026, settimana per settimana");
        o.View.GetVisualDescendants().OfType<ChartPlot>().Should().ContainSingle(p => p.IsEffectivelyVisible);
        o.View.GetVisualDescendants().OfType<ChartBuilderView>().Should().BeEmpty("il modulo chiuso si butta");
    }

    [AvaloniaFact]
    public async Task Without_habits_it_says_so_in_the_form()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(host: new PrivateDbHost("recordum-ui-charts-none"));
        o.Click(o.Named<Button>("CreateFirstButton"));
        await UntilAsync(() => o.Shows("NoHabitsText"));
        o.Text("NoHabitsText").Should().Be("Non ci sono ancora abitudini da mostrare.");
        o.Shows("AddSeriesButton").Should().BeFalse();
    }

    // ---- il modulo ----

    [AvaloniaFact]
    public async Task A_name_written_by_hand_is_not_overwritten()
    {
        using var culture = TestCulture.Pin();
        var (reading, mood) = (await ReadingAsync(), await MoodAsync());
        using var o = await OpenAsync();
        o.Click(o.Named<Button>("CreateFirstButton"));
        await UntilAsync(() => o.Shows("HabitBox"));
        await o.PickAsync(0, reading);
        o.Click(o.Named<TextBox>("NameBox"));
        o.Window.KeyTextInput("Le mie sere");
        PrivateDbHost.Pump();
        await o.PickAsync(0, mood);
        o.Named<TextBox>("NameBox").Text.Should().Be("Le mie sere");
        o.Named<TextBox>("NameBox").PlaceholderText.Should().Be("Umore");
        o.Text("PictureTitle").Should().Be("Le mie sere");

        // E il nome di una linea, che si chiede con la matita.
        o.Shows("LabelBox").Should().BeFalse();
        o.Click(o.Named<Button>("RenameButton"));
        o.Named<TextBox>("LabelBox").IsKeyboardFocusWithin.Should().BeTrue();
        o.Window.KeyTextInput("Sera");
        PrivateDbHost.Pump();
        await o.PickAsync(0, reading);
        o.Named<TextBox>("LabelBox").Text.Should().Be("Sera");
        await o.SaveAsync();
        var saved = (await o.Charts.GetAsync((await o.Charts.ListAsync()).Single().Id))!;
        (saved.Name, saved.Series.Single().Label).Should().Be(("Le mie sere", "Sera"));
    }

    [AvaloniaFact]
    public async Task Saving_without_touching_anything_leaves_the_chart_as_it_was()
    {
        using var culture = TestCulture.Pin();
        var (reading, mood) = (await ReadingAsync(), await MoodAsync());
        using var o = await OpenAsync(seed: async c => await SaveChartAsync(c, "Sere", ChartKind.Line, new ChartConfig("1y", Bucket: "monthly"), Of(reading), Of(mood)));
        o.Click(o.Named<Button>("EditButton"));
        await UntilAsync(() => o.All<ComboBox>("HabitBox").Count() == 2);
        o.Text("BuilderTitle").Should().Be("Modifica il grafico");
        o.All<ComboBox>("HabitBox").Select(b => ((HomeTreeRow)b.SelectedItem!).Name).Should().Equal("Lettura", "Umore");
        o.All<ColorSwatchPicker>("SwatchPicker").Select(p => p.Color).Should().Equal("#2F7FC1", "#C98A1E");
        o.Named<TextBox>("NameBox").Text.Should().Be("Sere");

        await o.SaveAsync();
        var saved = (await o.Charts.GetAsync((await o.Charts.ListAsync()).Single().Id))!;
        (saved.Name, saved.ChartType).Should().Be(("Sere", "line"));
        ChartConfig.Parse(saved.ConfigJson).Should().BeEquivalentTo(new { Range = "1y", Bucket = "monthly" });
        saved.Series.Should().OnlyContain(s => s.Color == null && s.Label == null, "sono quelli dell'abitudine finché non si cambiano").And.HaveCount(2);
    }

    [AvaloniaFact]
    public async Task Cancel_leaves_the_chart_as_it_was()
    {
        using var culture = TestCulture.Pin();
        var reading = await ReadingAsync();
        using var o = await OpenAsync(seed: async c => await SaveChartAsync(c, "Sere", ChartKind.Bar, new ChartConfig(Bucket: "weekly"), Of(reading)));
        o.Click(o.Named<Button>("EditButton"));
        await UntilAsync(() => o.Shows("HabitBox"));
        o.Choose("Linea");
        o.Vm.Builder.Kind.Should().Be(ChartKind.Line);
        o.Click(o.Named<Button>("CancelButton"));
        await UntilAsync(() => o.Shows("ChartList"));
        (await o.Charts.ListAsync()).Single().ChartType.Should().Be("bar");
    }

    [AvaloniaFact]
    public async Task The_form_asks_only_what_the_choice_needs()
    {
        using var culture = TestCulture.Pin();
        var (reading, gym) = (await ReadingAsync(), await GymAsync());
        using var o = await OpenAsync();
        o.Click(o.Named<Button>("CreateFirstButton"));
        await UntilAsync(() => o.Shows("HabitBox"));
        o.Shows("MeasureBox").Should().BeFalse();
        o.Shows("SwatchPicker").Should().BeFalse("senza un'abitudine non c'è un colore");
        o.Shows("RemoveButton").Should().BeFalse("una riga c'è sempre");
        await o.PickAsync(0, gym);
        o.Named<ComboBox>("MeasureBox").Items.OfType<ChartMeasure>().Select(m => m.Name).Should().HaveCountGreaterThan(1);

        o.Shows("Spans").Should().BeTrue();
        o.Choose("Torta");
        o.Shows("Spans").Should().BeFalse("una torta dice il totale");
        o.Choose("Barre");

        o.Shows("CustomRange").Should().BeFalse();
        o.Choose("Personalizzato");
        o.Shows("CustomRange").Should().BeTrue();
        o.Named<CalendarDatePicker>("FromPicker").SelectedDate.Should().Be(new DateTime(2026, 7, 31));
        o.Named<CalendarDatePicker>("FromPicker").SelectedDate = new DateTime(2026, 10, 1);
        await o.PreviewAsync();
        o.Text("PictureCaption").Should().Be("1–28 ott 2026, settimana per settimana");

        o.Click(o.Named<Button>("AddSeriesButton"));
        o.All<ComboBox>("HabitBox").Should().HaveCount(2);
        o.All<ComboBox>("HabitBox").Last().IsKeyboardFocusWithin.Should().BeTrue();
        await o.PickAsync(1, reading);
        o.All<Button>("RemoveButton").Should().HaveCount(2);
        o.Click(o.All<Button>("RemoveButton").First());
        o.Vm.Builder.Series.Single().SelectedHabit!.Name.Should().Be("Lettura", "si è tolta la prima, e l'altra è rimasta com'era");
    }

    [AvaloniaFact]
    public async Task A_habit_in_the_trash_is_said_in_its_row()
    {
        using var culture = TestCulture.Pin();
        var reading = await ReadingAsync();
        using var scope = Host.Provider.CreateScope();
        var nodes = scope.ServiceProvider.GetRequiredService<IHabitNodeService>();
        var gone = await nodes.CreateAsync(new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "Yoga", Color = "#7A5BC4" });
        using var o = await OpenAsync(seed: async c => await SaveChartAsync(c, "Sere", ChartKind.Bar, new ChartConfig(Bucket: "weekly"), Of(gone), Of(reading)));
        await nodes.SoftDeleteAsync(gone);
        await o.Vm.LoadAsync();
        PrivateDbHost.Pump();
        o.View.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).Should().Contain("la sua abitudine è nel cestino");

        o.Click(o.Named<Button>("EditButton"));
        await UntilAsync(() => o.All<ComboBox>("HabitBox").Count() == 2);
        o.All<TextBlock>("GoneText").Should().ContainSingle().Which.Text.Should().Be("Questa abitudine è nel cestino. Scegline un'altra, o togli la riga.");
    }

    // ---- i grafici fatti ----

    [AvaloniaFact]
    public async Task Each_yardstick_has_its_panel_and_each_line_its_numbers()
    {
        using var culture = TestCulture.Pin();
        var (reading, mood) = (await ReadingAsync(), await MoodAsync());
        Guid still;
        using (var scope = Host.Provider.CreateScope())
            still = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "Chitarra", Color = "#7A5BC4" });
        using var o = await OpenAsync(seed: async c => await SaveChartAsync(c, "Sere", ChartKind.Line, new ChartConfig("30d", Bucket: "daily"), Of(reading), Of(mood), Of(still)));

        var hosts = o.View.GetVisualDescendants().OfType<ChartHost>().Where(h => h.IsEffectivelyVisible).ToList();
        hosts.Should().HaveCount(2, "pagine e umore non stanno sullo stesso metro");
        hosts.Should().OnlyContain(h => h.Bounds.Height == 200);
        hosts.Select(h => h.GetVisualDescendants().OfType<ChartPlot>().Single().Scene.Plot.X).Distinct().Should().ContainSingle("gli stessi giorni stanno in colonna");
        var lines = o.Named<ItemsControl>("LinesList").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        lines.Should().Contain("Lettura · Volte").And.Contain("Umore").And.Contain("Chitarra").And.Contain("niente in questo periodo");
        // I nomi stanno in colonna: i numeri cominciano tutti alla stessa altezza.
        o.Named<ItemsControl>("LinesList").GetVisualDescendants().OfType<TextBlock>().Where((_, i) => i % 2 == 1)
            .Select(t => Math.Round(t.TranslatePoint(default, o.Window)!.Value.X)).Distinct().Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task Deleting_asks_first_and_then_goes_to_the_next()
    {
        using var culture = TestCulture.Pin();
        var reading = await ReadingAsync();
        using var o = await OpenAsync(seed: async c =>
        {
            await SaveChartAsync(c, "Alfa", ChartKind.Bar, new ChartConfig(), Of(reading));
            await SaveChartAsync(c, "Beta", ChartKind.Pie, new ChartConfig(), Of(reading));
        });
        o.Named<ListBox>("ChartList").SelectedIndex.Should().Be(0);
        Confirm.Yes = false;
        o.Click(o.Named<Button>("DeleteButton"));
        o.Named<ListBox>("ChartList").ItemCount.Should().Be(2);
        Confirm.Asked.Should().Contain("«Alfa»");

        Confirm.Yes = true;
        o.Click(o.Named<Button>("DeleteButton"));
        await UntilAsync(() => o.Vm.Charts.Count == 1);
        o.Text("ChartTitle").Should().Be("Beta");
        o.Named<ListBox>("ChartList").SelectedIndex.Should().Be(0);
        o.Click(o.Named<Button>("DeleteButton"));
        await UntilAsync(() => o.Shows("EmptyState"));
    }

    [AvaloniaFact]
    public async Task The_arrows_go_through_the_charts()
    {
        using var culture = TestCulture.Pin();
        var reading = await ReadingAsync();
        using var o = await OpenAsync(seed: async c =>
        {
            await SaveChartAsync(c, "Alfa", ChartKind.Bar, new ChartConfig(), Of(reading));
            await SaveChartAsync(c, "Beta", ChartKind.Pie, new ChartConfig(), Of(reading));
        });
        o.Named<ListBox>("ChartList").IsKeyboardFocusWithin.Should().BeTrue();
        o.Window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        await o.Vm.Pending;
        PrivateDbHost.Pump();
        o.Text("ChartTitle").Should().Be("Beta");
        o.Text("ChartCaption").Should().Be("31 lug – 28 ott 2026", "una torta dice il totale del periodo");
    }

    [AvaloniaFact]
    public async Task The_theme_can_change_while_it_is_open()
    {
        using var culture = TestCulture.Pin();
        var reading = await ReadingAsync();
        using var o = await OpenAsync(seed: async c => await SaveChartAsync(c, "Sere", ChartKind.Bar, new ChartConfig("30d", Bucket: "daily"), Of(reading)));
        var plot = o.View.GetVisualDescendants().OfType<ChartPlot>().Single();
        var blue = Color.Parse("#2F7FC1");
        Pixels.Of(o.Window, plot).Count(blue).Should().BeGreaterThan(300);
        var light = Pixels.Of(o.Window, o.View).Seen.MaxBy(p => p.Value).Key;

        o.Window.RequestedThemeVariant = ThemeVariant.Dark;
        PrivateDbHost.Pump();
        var dark = Pixels.Of(o.Window, o.View).Seen.MaxBy(p => p.Value).Key;
        (light.R > 200 && dark.R < 60).Should().BeTrue($"lo sfondo passa da {light} a {dark}");
        o.View.GetVisualDescendants().OfType<ChartPlot>().Single().Should().BeSameAs(plot);
        Pixels.Of(o.Window, plot).Count(blue).Should().BeGreaterThan(300, "le barre restano del colore dell'abitudine");
    }

    // ---- come si presenta ----

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task It_looks_right_everywhere(string variant)
    {
        using var culture = TestCulture.Pin();
        var (reading, mood, gym) = (await ReadingAsync(), await MoodAsync(), await GymAsync());
        using (var o = await OpenAsync(variant))
        {
            NothingSticksOut(o);
            output.WriteLine(ScreenshotProbeTests.Capture(o.Window, $"statistiche-vuoto-{variant}"));
        }
        async Task Seed(IChartService c)
        {
            await SaveChartAsync(c, "Umore accanto alla lettura", ChartKind.Line, new ChartConfig("30d", Bucket: "daily"), Of(mood), Of(reading));
            await SaveChartAsync(c, "Lettura al mese", ChartKind.Bar, new ChartConfig("1y", Bucket: "monthly"), Of(reading));
            await SaveChartAsync(c, "Dove va il mio tempo libero durante la settimana", ChartKind.Pie, new ChartConfig("90d"), Of(reading), Of(gym));
        }
        foreach (var width in new[] { 1180d, 828d })
        {
            using var o = await OpenAsync(variant, width, seed: Seed);
            o.Named<ListBox>("ChartList").SelectedIndex = 2;
            await o.Vm.Pending;
            PrivateDbHost.Pump();
            NothingSticksOut(o);
            AccessibilityProbe.Problems(o.View).Should().BeEmpty();
            output.WriteLine(ScreenshotProbeTests.Capture(o.Window, $"statistiche-elenco-{width:0}-{variant}"));
            o.Named<ListBox>("ChartList").SelectedIndex = 0;
            await o.Vm.Pending;
            PrivateDbHost.Pump();
            output.WriteLine(ScreenshotProbeTests.Capture(o.Window, $"statistiche-torta-{width:0}-{variant}"));
            o.Named<ListBox>("ChartList").SelectedIndex = 1;
            await o.Vm.Pending;
            PrivateDbHost.Pump();
            output.WriteLine(ScreenshotProbeTests.Capture(o.Window, $"statistiche-mesi-{width:0}-{variant}"));

            o.Named<ListBox>("ChartList").SelectedIndex = 2;
            await o.Vm.Pending;
            o.Click(o.Named<Button>("EditButton"));
            await UntilAsync(() => o.All<ComboBox>("HabitBox").Count() == 2);
            await o.PreviewAsync();
            NothingSticksOut(o);
            AccessibilityProbe.Problems(o.View).Should().BeEmpty();
            output.WriteLine(ScreenshotProbeTests.Capture(o.Window, $"statistiche-modulo-{width:0}-{variant}"));
        }
    }

    /// <summary>Niente di cliccabile finisce fuori dalla finestra, e nessuna scritta di un pulsante è tagliata.</summary>
    private static void NothingSticksOut(Opened o)
    {
        foreach (var c in o.View.GetVisualDescendants().OfType<Control>().Where(c => c is Button or ComboBox or TextBox or ListBoxItem && c.IsEffectivelyVisible))
        {
            var left = c.TranslatePoint(default, o.Window)!.Value.X;
            left.Should().BeGreaterThanOrEqualTo(0, $"{c.GetType().Name}#{c.Name}");
            (left + c.Bounds.Width).Should().BeLessThanOrEqualTo(o.Window.ClientSize.Width + 0.5, $"{c.GetType().Name}#{c.Name}");
        }
        foreach (var t in o.View.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).SelectMany(b => b.GetVisualDescendants().OfType<TextBlock>()))
            t.TextLayout.TextLines.Should().OnlyContain(l => !l.HasCollapsed && !l.HasOverflowed, $"«{t.Text}» si deve leggere");
    }
}
