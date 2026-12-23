using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.History;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.Group;
using Recordum.UI.Views.HabitScreen.History;
using Recordum.UI.Views.Rows;
using Xunit;

namespace Recordum.UI.Tests.HabitScreen;

/// <summary>La schermata del gruppo (onda 2b): la testa con l'avanzamento, la colonna Panoramica (Oggi, Insieme, la mappa).
/// DB privato, oggi mercoledì 28/10/2026 alle 10:00, reset a mezzanotte.</summary>
public class GroupScreenTests(ITestOutputHelper output)
{
    private static readonly PrivateDbHost Host = new("recordum-ui-group");
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);
    private const string Color = "#2F8FB0";

    private sealed record Opened(IServiceScope Scope, HabitScreenViewModel Vm, HabitScreenView View, Window Window, Guid GroupId,
        Guid A, Guid B, Guid? C) : IDisposable
    {
        public GroupHeadView Head => View.GetVisualDescendants().OfType<GroupHeadView>().Single();
        public PanoramicaColumnView Column => View.GetVisualDescendants().OfType<PanoramicaColumnView>().Single();
        public void Dispose() => Window.Close();
    }

    /// <summary>Gruppo con due azioni A e B (A fatta oggi se <paramref name="aDone"/>); con <paramref name="rich"/> anche un
    /// sottogruppo S con uno stato C dentro.</summary>
    /// <remarks>Con <paramref name="brief"/> il gruppo dei PNG del Task 9: A fatta oggi (e nei giorni prima), un sottogruppo con
    /// "Lettura" dentro, un'astinenza in corso da dieci giorni; niente B.</remarks>
    private static async Task<Opened> OpenAsync(bool aDone = true, bool rich = false, bool empty = false, double width = 1000,
        bool brief = false, ThemeVariant? theme = null, string? name = null)
    {
        Host.Clock.Now = Now;
        var scope = Host.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        var nodes = sp.GetRequiredService<IHabitNodeService>();
        async Task<Guid> Make(string name, NodeType nt, HabitType? ht, Guid? parent) => await nodes.CreateAsync(new HabitNode
        {
            NodeType = nt, HabitType = ht, Name = $"{name} {Guid.NewGuid():N}"[..14], Color = Color, ParentId = parent,
        });
        var group = await Make("Gruppo", NodeType.Group, null, null);
        if (name is not null) await nodes.UpdateAsync(group, n => n.Name = name);
        Guid a = default, b = default; Guid? c = null;
        if (!empty)
        {
            a = await Make("Acqua", NodeType.Habit, HabitType.Action, group);
            if (brief)
            {
                var s = await Make("Sera", NodeType.Group, null, group);
                b = await Make("Lettura", NodeType.Habit, HabitType.Action, s);
                c = await Make("Zucchero", NodeType.Habit, HabitType.Resistance, group);
                Host.Clock.Now = Now.AddDays(-10);
                await sp.GetRequiredService<IAbstinenceService>().StartAsync(c.Value);
                Host.Clock.Now = Now;
                foreach (var d in new[] { 2, 3, 5, 8, 9, 13 })
                {
                    var at = Now.AddDays(-d);
                    await sp.GetRequiredService<ICompletionService>().RecordAsync(new Completion
                    { HabitNodeId = d % 2 == 0 ? a : b, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds() });
                }
            }
            else
                b = await Make("Stretching", NodeType.Habit, HabitType.Action, group);
            if (rich)
            {
                var s = await Make("Sera", NodeType.Group, null, group);
                c = await Make("Umore", NodeType.Habit, HabitType.State, s);
            }
            if (aDone)
                await sp.GetRequiredService<ICompletionService>().RecordAsync(new Completion
                { HabitNodeId = a, CompletedAt = Now.UtcDateTime, CompletedAtMs = Now.ToUnixTimeMilliseconds() });
        }
        var vm = sp.GetRequiredService<HabitScreenViewModel>();
        await vm.LoadAsync(group);
        vm.IsPanoramicaOpen = true;
        var view = new HabitScreenView { DataContext = vm };
        var w = new Window { Width = width, Height = 1500, Content = view, RequestedThemeVariant = theme ?? ThemeVariant.Light };
        w.Show();
        Pump();
        var o = new Opened(scope, vm, view, w, group, a, b, c);
        if (!empty) await UntilAsync(() => o.Column.GetVisualDescendants().OfType<HabitRow>().Any() && o.Vm.GroupFigures!.Items.Length > 0);
        Pump();
        return o;
    }

    private static void Pump() => PrivateDbHost.Pump();

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 150 && !done(); i++) { await Task.Delay(20); Pump(); }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Click(Window w, Control c)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Pump();
    }

    private void Shoot(Opened o, string name)
    {
        Pump();
        output.WriteLine(ScreenshotProbeTests.Capture(o.Window, name));
    }

    private static Button QuickLog(Opened o, Guid id) => o.Column.GetVisualDescendants().OfType<HabitRow>()
        .Single(r => ((Recordum.Presentation.ViewModels.HomeRowViewModel)r.DataContext!).HabitNodeId == id)
        .GetVisualDescendants().OfType<Button>().Single(b => b.Name == "QuickLog");

    [AvaloniaFact]
    public async Task Group_head_shows_progress_and_figures()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        Named<TextBlock>(o.Head, "ProgressCount").Text.Should().Be("1 di 2");
        Named<TextBlock>(o.Head, "ProgressCaption").Text.Should().Be("fatte oggi");
        var bar = Named<ProgressBar>(o.Head, "ProgressBar");
        var fill = bar.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Indicator");
        bar.Bounds.Width.Should().BeInRange(50, 150.5, "la barra sta nel blocco di 150 px, non oltre il margine");
        fill.Bounds.Width.Should().BeApproximately(bar.Bounds.Width / 2, 1.5, "1 di 2: la barra è a metà");
        Named<TextBlock>(o.Head, "Subtitle").Text.Should().Be("2 abitudini · la giornata comincia alle 00:00");
        o.Head.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "Figures").ItemCount.Should().BeGreaterThan(0);
        Shoot(o, "group-head-light");
    }

    [AvaloniaFact]
    public async Task Group_head_has_no_record_command()
    {
        using var o = await OpenAsync();
        o.Head.GetVisualDescendants().OfType<Button>().Should().NotContain(b => b.Classes.Contains("record"));
        o.Head.GetVisualDescendants().OfType<ToggleButton>().Where(t => t.IsVisible).Select(t => t.Name)
            .Should().Equal("ChipPanoramica", "ChipNote", "ChipConfigura");
    }

    [AvaloniaFact]
    public async Task Overview_rows_are_home_rows()
    {
        using var o = await OpenAsync(rich: true);
        o.Column.GetVisualDescendants().OfType<HabitRow>().Count().Should().Be(3);
        o.Column.GetVisualDescendants().OfType<GroupRow>().Count().Should().Be(1);
        Shoot(o, "group-overview-light");
    }

    [AvaloniaFact]
    public async Task Quick_log_from_the_group_marks_the_child()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(aDone: true);
        Click(o.Window, QuickLog(o, o.B));
        await UntilAsync(() => Named<TextBlock>(o.Head, "ProgressCount").Text == "2 di 2");
        var fill = Named<ProgressBar>(o.Head, "ProgressBar").GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Indicator");
        fill.Bounds.Width.Should().BeApproximately(Named<ProgressBar>(o.Head, "ProgressBar").Bounds.Width, 1.5);
    }

    [AvaloniaFact]
    public async Task Clicking_a_form_child_opens_it()
    {
        using var o = await OpenAsync(rich: true);
        Guid? opened = null;
        o.Vm.Panoramica.ChildSelected += (_, id) => opened = id;
        Click(o.Window, QuickLog(o, o.C!.Value));
        await UntilAsync(() => opened is not null);
        opened.Should().Be(o.C);
    }

    [AvaloniaFact]
    public async Task Clicking_a_row_name_opens_the_child()
    {
        using var o = await OpenAsync();
        Guid? opened = null;
        o.Vm.Panoramica.ChildSelected += (_, id) => opened = id;
        var name = o.Column.GetVisualDescendants().OfType<HabitRow>().First(r => ((Recordum.Presentation.ViewModels.HomeRowViewModel)r.DataContext!).HabitNodeId == o.B)
            .GetVisualDescendants().OfType<TextBlock>().First(t => t.Text?.StartsWith("Stretching", StringComparison.Ordinal) == true);
        Click(o.Window, name);
        await UntilAsync(() => opened is not null);
        opened.Should().Be(o.B);
    }

    [AvaloniaFact]
    public async Task A_row_in_the_group_column_has_no_menu()
    {
        using var o = await OpenAsync();
        var row = o.Column.GetVisualDescendants().OfType<HabitRow>().First();
        var host = Named<Control>(row, "MenuHost");
        host.RaiseEvent(new ContextRequestedEventArgs());
        Pump();
        host.ContextMenu.Should().BeNull("il menu della riga lo dà la Home");
    }

    [AvaloniaFact]
    public async Task Together_has_a_row_per_child()
    {
        using var o = await OpenAsync(rich: true);
        await UntilAsync(() => Named<TogetherGrid>(o.Column, "Together").RowCount == 3);
        var grid = Named<TogetherGrid>(o.Column, "Together");
        grid.Bounds.Height.Should().BeGreaterThan(3 * TogetherGrid.RowMin - 1);
        Shoot(o, "group-together-year-light");
    }

    [AvaloniaFact]
    public async Task Together_follows_the_period()
    {
        using var o = await OpenAsync(rich: true);
        var grid = Named<TogetherGrid>(o.Column, "Together");
        await UntilAsync(() => grid.RowCount == 3);
        Named<RadioButton>(o.Column, "WeekPeriod").IsChecked = true;
        await UntilAsync(() => grid.Rows![0].Cells.Count == 7);
        grid.Rows!.Should().OnlyContain(r => r.Cells.Count == 7);
        grid.ShowHeader.Should().BeTrue();
        grid.CellSize.Should().Be(TogetherGrid.MaxCell);
        Shoot(o, "group-together-week-light");
        Named<RadioButton>(o.Column, "MonthPeriod").IsChecked = true;
        await UntilAsync(() => grid.Rows![0].Cells.Count == 31);
        grid.ShowHeader.Should().BeTrue();
        Shoot(o, "group-together-month-light");
        Named<RadioButton>(o.Column, "YearPeriod").IsChecked = true;
        await UntilAsync(() => grid.Rows![0].Cells.Count == 365);
        grid.ShowHeader.Should().BeFalse();
        // B8 (variante A): un anno è una cella per settimana, i mesi sopra, e ci sta senza scorrere.
        grid.Weekly.Should().BeTrue();
        grid.Columns.Should().BeInRange(53, 54);
        grid.Months.Should().HaveCount(12);
        await UntilAsync(() => grid.Scroll.Viewport.Width > 0 && grid.Scroll.Extent.Width > grid.Scroll.Viewport.Width - grid.Pitch);
        grid.Scroll.Extent.Width.Should().BeLessThanOrEqualTo(grid.Scroll.Viewport.Width + 0.5, "niente scorrimento né linea orfana");
        grid.Scroll.Extent.Width.Should().BeGreaterThan(grid.Scroll.Viewport.Width - grid.Pitch, "le settimane arrivano al bordo");
    }

    [AvaloniaFact]
    public async Task Together_year_opens_day_by_day_and_back()
    {
        // B8 (variante C dietro un pulsante): "Mostra i giorni" apre ogni figlia nella sua mappa 7 × settimane.
        using var o = await OpenAsync(rich: true);
        var grid = Named<TogetherGrid>(o.Column, "Together");
        await UntilAsync(() => grid.Days == 365 && grid.RowCount == 3);
        var toggle = Named<Button>(o.Column, "TogetherToggle");
        toggle.IsEffectivelyVisible.Should().BeTrue("su un anno le righe sono settimane e si possono aprire");
        var weeksHeight = grid.Bounds.Height;

        Click(o.Window, toggle);
        await UntilAsync(() => grid.Expanded);
        Pump();
        grid.Bounds.Height.Should().BeGreaterThan(3 * 7 * grid.Pitch, "tre mappe di sette righe");
        grid.Bounds.Height.Should().BeGreaterThan(weeksHeight * 3);
        grid.CellSize.Should().BeLessThanOrEqualTo(TogetherGrid.MaxDayMapCell);
        toggle.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible).Text
            .Should().Be(Recordum.Presentation.Resources.Strings.Group_Together_ShowWeeks);
        Shoot(o, "group-together-year-days-light");

        Click(o.Window, toggle);
        await UntilAsync(() => !grid.Expanded);
        Pump();
        grid.Bounds.Height.Should().BeApproximately(weeksHeight, 0.5);

        Named<RadioButton>(o.Column, "MonthPeriod").IsChecked = true;
        await UntilAsync(() => grid.Days == 31);
        Pump();
        toggle.IsEffectivelyVisible.Should().BeFalse("un mese è già giorno per giorno");
    }

    [AvaloniaFact]
    public async Task Together_cells_never_shrink_below_4px()
    {
        using var o = await OpenAsync(rich: true, width: 460);
        var grid = Named<TogetherGrid>(o.Column, "Together");
        await UntilAsync(() => grid.Days == 365);
        grid.CellSize.Should().BeGreaterThanOrEqualTo(4, "(460-140)/365 sarebbe 0,9 px: si scorre, non si rimpicciolisce");
        var cells = grid.Scroll.Content as Control;
        cells!.Bounds.Width.Should().BeGreaterThanOrEqualTo(grid.Columns * 4);
        Shoot(o, "group-together-year-narrow-light");
        o.Window.RequestedThemeVariant = ThemeVariant.Dark;
        Pump();
        Shoot(o, "group-together-year-narrow-dark");
    }

    [AvaloniaFact]
    public async Task Together_long_periods_scroll_to_today()
    {
        // Stretta: anche a settimane un anno non ci sta e si scorre.
        using var o = await OpenAsync(rich: true, width: 400);
        var grid = Named<TogetherGrid>(o.Column, "Together");
        await UntilAsync(() => grid.Days == 365);
        await UntilAsync(() => grid.Scroll.Extent.Width > grid.Scroll.Viewport.Width);
        await UntilAsync(() => grid.Scroll.Offset.X > 0);
        var pitch = grid.Pitch;
        var today = grid.ColumnOf(grid.Rows![0].Cells.ToList().FindIndex(c => c.IsToday));
        var x = today * pitch;
        x.Should().BeInRange(grid.Scroll.Offset.X, grid.Scroll.Offset.X + grid.Scroll.Viewport.Width - grid.CellSize, "oggi sta nella finestra");
        ((today + 1) * pitch).Should().BeApproximately(grid.Scroll.Offset.X + grid.Scroll.Viewport.Width, pitch + 1, "oggi è all'estremo destro");
    }

    [AvaloniaFact]
    public async Task Group_map_is_the_year_by_default()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        o.Vm.Period.Period.Should().Be(HistoryPeriod.Year);
        Named<TextBlock>(o.Column, "MapTitle").Text.Should().Be("2026");
        var map = Named<HistoryMapView>(o.Column, "Map");
        await UntilAsync(() => o.Vm.Panoramica.Map.Weeks.Count >= 52);
        map.Selectable.Should().BeFalse("scegliere un giorno non fa niente per un gruppo");
        var grid = map.GetVisualDescendants().OfType<HeatGrid>().Single(g => g.Name == "Weeks");
        grid.Selectable.Should().BeFalse();
        grid.Cursor.Should().BeNull();
        grid.Focusable.Should().BeFalse();
        Named<TextBlock>(o.Column, "MapLegend").Text.Should().Be("Più il colore è pieno, più abitudini del gruppo hai fatto quel giorno. Tutto pieno vuol dire tutte quelle previste.");
        Shoot(o, "group-map-year-light");
    }

    [AvaloniaFact]
    public async Task Narrow_group_map_opens_on_today_and_stays_where_the_user_scrolls_it()
    {
        // UX2B-3: a 480 px l'anno non ci sta, e la mappa si apriva su gennaio con i giorni fatti fuori vista.
        using var o = await OpenAsync(width: 480);
        var map = Named<HistoryMapView>(o.Column, "Map");
        var scroll = Named<ScrollViewer>(map, "HeatmapBlock");
        var grid = Named<HeatGrid>(map, "Weeks");
        await UntilAsync(() => o.Vm.Panoramica.Map.Weeks.Count >= 52 && scroll.Extent.Width > scroll.Viewport.Width + 100);
        await UntilAsync(() => scroll.Offset.X > 0);
        var column = o.Vm.Panoramica.Map.Weeks.ToList().FindIndex(w => w.Any(c => c.IsToday));
        (column * grid.Pitch).Should().BeGreaterThanOrEqualTo(scroll.Offset.X, "oggi sta nella finestra");
        ((column + 1) * grid.Pitch).Should().BeApproximately(scroll.Offset.X + scroll.Viewport.Width, grid.Pitch + 1, "oggi è all'estremo destro");
        (scroll.Viewport.Height - grid.Top - 7 * grid.Pitch).Should().BeGreaterThanOrEqualTo(6, "la barra di scorrimento non copre l'ultima riga di giorni");
        Shoot(o, "group-map-narrow-light");

        // Chi guarda marzo e registra resta su marzo: la mappa si ricarica, il periodo è lo stesso.
        scroll.Offset = new Vector(40, 0);
        Pump();
        Click(o.Window, QuickLog(o, o.B));
        await UntilAsync(() => o.Vm.Panoramica.CompletedToday == 2);
        await UntilAsync(() => o.Vm.Panoramica.Map.Weeks.SelectMany(w => w).Single(c => c.IsToday).Step == 4);
        Pump();
        scroll.Offset.X.Should().Be(40);
    }

    /// <summary>A tutta larghezza l'anno ci sta e non c'è niente da scorrere; poi la colonna si stringe (si apre Configura accanto) e la
    /// mappa restava su gennaio, coi giorni di adesso fuori vista. Chi invece ha scorso da sé resta dov'era.</summary>
    [AvaloniaFact]
    public async Task A_map_that_stops_fitting_keeps_today_in_view()
    {
        using var o = await OpenAsync(width: 1100);
        var map = Named<HistoryMapView>(o.Column, "Map");
        var (scroll, grid) = (Named<ScrollViewer>(map, "HeatmapBlock"), Named<HeatGrid>(map, "Weeks"));
        await UntilAsync(() => o.Vm.Panoramica.Map.Weeks.Count >= 52 && scroll.Viewport.Width > 0);
        Pump();
        scroll.Extent.Width.Should().BeLessThanOrEqualTo(scroll.Viewport.Width + 1, "l'anno ci sta tutto");
        void TodayIsAtTheRightEdge(string when) =>
            ((o.Vm.Panoramica.Map.Weeks.ToList().FindIndex(w => w.Any(c => c.IsToday)) + 1) * grid.Pitch)
                .Should().BeApproximately(scroll.Offset.X + scroll.Viewport.Width, grid.Pitch + 1, when);

        // La finestra e non Configura: le colonne aperte restano nel database, che le altre prove condividono.
        o.Window.Width = 540;
        await UntilAsync(() => scroll.Extent.Width > scroll.Viewport.Width + 60);
        Pump();
        TodayIsAtTheRightEdge("stretta");
        o.Window.Width = 480;
        Pump();
        TodayIsAtTheRightEdge("ancora più stretta");
        o.Window.Width = 560;
        Pump();
        TodayIsAtTheRightEdge("di nuovo larga");

        scroll.Offset = new Vector(20, 0);
        Pump();
        o.Window.Width = 500;
        Pump();
        scroll.Offset.X.Should().Be(20, "ha scorso da sé");
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Empty_group_has_no_numbers_and_offers_a_habit(string variant)
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync(empty: true, theme: variant == "dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        Named<TextBlock>(o.Column, "EmptyText").IsEffectivelyVisible.Should().BeTrue();
        Named<ItemsControl>(o.Column, "TodayRows").IsVisible.Should().BeFalse();
        // UX2B-2: «0 di 0», «0 giorni completi di fila» e «0%» sembrano un giudizio, e non c'è niente da giudicare.
        Named<StackPanel>(o.Head, "Progress").IsVisible.Should().BeFalse();
        o.Vm.GroupFigures!.Items.Should().BeEmpty();
        o.Column.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("primary")).Should().BeEmpty();

        var add = Named<Button>(o.Column, "AddHabitButton");
        add.IsEffectivelyVisible.Should().BeTrue();
        add.Content.Should().Be("Aggiungi un'abitudine");
        Guid? asked = null;
        o.Vm.Panoramica.NewHabitRequested += (_, id) => asked = id;
        Shoot(o, $"group-empty-{variant}");
        Click(o.Window, add);
        asked.Should().Be(o.GroupId);
    }

    [AvaloniaFact]
    public async Task A_group_with_habits_shows_its_progress_and_no_invitation()
    {
        using var o = await OpenAsync();
        Named<StackPanel>(o.Head, "Progress").IsVisible.Should().BeTrue();
        Named<Button>(o.Column, "AddHabitButton").IsEffectivelyVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Narrow_group_head_has_no_overlap()
    {
        using var o = await OpenAsync(width: 480);
        Rect R(Control c) => new(c.TranslatePoint(new Point(0, 0), o.Window)!.Value, c.Bounds.Size);
        var parts = new Control[] { Named<TextBlock>(o.Head, "HabitName"), Named<TextBlock>(o.Head, "Subtitle"), Named<StackPanel>(o.Head, "Progress"),
            Named<ItemsControl>(o.Head, "Figures"), Named<Panel>(o.Head, "ColumnButtons") };
        for (var i = 0; i < parts.Length; i++)
            for (var j = i + 1; j < parts.Length; j++)
                R(parts[i]).Intersects(R(parts[j])).Should().BeFalse($"{parts[i].Name} e {parts[j].Name} non si sovrappongono");
        R(parts[2]).Right.Should().BeLessThanOrEqualTo(480 + 0.5);
        Shoot(o, "group-head-narrow-light");
    }

    /// <summary>Come per un'abitudine: un nome lungo va a capo e poi si accorcia, senza passare sopra il conto di oggi.</summary>
    [AvaloniaTheory]
    [InlineData(700)]
    [InlineData(420)]
    public async Task A_long_group_name_never_covers_the_count(double width)
    {
        using var o = await OpenAsync(width: width, name: "Le cose della mattina che faccio prima di uscire di casa per andare al lavoro in bicicletta");
        Rect R(Visual c) => new(c.TranslatePoint(default, o.Window)!.Value, c.Bounds.Size);
        var name = Named<TextBlock>(o.Head, "HabitName");
        R(name).Intersects(R(Named<StackPanel>(o.Head, "Progress"))).Should().BeFalse("nome e conto non si coprono");
        R(name).Right.Should().BeLessThanOrEqualTo(width - 15);
        name.TextLayout.TextLines.Should().HaveCount(2);
    }

    /// <summary>Task 9: le schermate del gruppo in chiaro e in scuro, ognuna con la sua asserzione. Il gruppo ha tre figlie: una
    /// fatta oggi, un sottogruppo (la sua abitudine conta), un'astinenza in corso (conta come fatta: giorno pulito).</summary>
    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Group_screens_render_in_both_themes(string variant)
    {
        using var culture = TestCulture.Pin();
        var theme = variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var v = variant.ToLowerInvariant();
        using (var o = await OpenAsync(brief: true, theme: theme))
        {
            o.Window.ActualThemeVariant.Should().Be(theme);
            Named<TextBlock>(o.Head, "ProgressCount").Text.Should().Be("2 di 3", "Acqua fatta e l'astinenza pulita; Lettura no");
            o.Column.GetVisualDescendants().OfType<HabitRow>().Count().Should().Be(3);
            o.Column.GetVisualDescendants().OfType<GroupRow>().Count().Should().Be(1);
            Shoot(o, $"group-brief-overview-{v}");

            var grid = Named<TogetherGrid>(o.Column, "Together");
            await UntilAsync(() => grid.RowCount == 3);
            foreach (var (radio, days, name) in new[] { ("WeekPeriod", 7, "week"), ("MonthPeriod", 31, "month"), ("YearPeriod", 365, "year") })
            {
                Named<RadioButton>(o.Column, radio).IsChecked = true;
                await UntilAsync(() => grid.Rows![0].Cells.Count == days);
                grid.Rows!.Should().HaveCount(3).And.OnlyContain(r => r.Cells.Count == days);
                grid.Bounds.Height.Should().BeGreaterThan(3 * TogetherGrid.RowMin - 1);
                grid.BringIntoView();
                Shoot(o, $"group-brief-together-{name}-{v}");
            }
            grid.Expanded = true;
            Pump();
            grid.BringIntoView();
            Shoot(o, $"group-brief-together-year-days-{v}");
            grid.Expanded = false;
        }

        using (var e = await OpenAsync(empty: true, theme: theme))
        {
            Named<TextBlock>(e.Column, "EmptyText").IsEffectivelyVisible.Should().BeTrue();
            Named<TextBlock>(e.Head, "ProgressCount").Text.Should().Be("0 di 0");
            Shoot(e, $"group-brief-empty-{v}");
        }

        using (var n = await OpenAsync(brief: true, width: 480, theme: theme))
        {
            var head = n.Head;
            head.TranslatePoint(new Point(head.Bounds.Width, 0), n.Window)!.Value.X.Should().BeLessThanOrEqualTo(480 + 0.5);
            Named<TogetherGrid>(n.Column, "Together").CellSize.Should().BeGreaterThanOrEqualTo(4);
            Shoot(n, $"group-brief-narrow-{v}");
        }
    }

    /// <summary>Il PNG della Settimana mostrava "lunmamergiovensabdom": tre lettere a 10 px non stanno su una cella di 14.</summary>
    [AvaloniaFact]
    public void Week_header_labels_fit_their_cell()
    {
        using var culture = TestCulture.Pin();
        var typeface = new Avalonia.Media.Typeface(Avalonia.Media.FontFamily.Default);
        for (var d = new DateOnly(2026, 10, 26); d < new DateOnly(2026, 11, 2); d = d.AddDays(1))
        {
            var label = TogetherGrid.HeaderLabel(d, week: true);
            var t = new Avalonia.Media.FormattedText(label, System.Globalization.CultureInfo.CurrentCulture,
                Avalonia.Media.FlowDirection.LeftToRight, typeface, 10, Avalonia.Media.Brushes.Black);
            t.Width.Should().BeLessThanOrEqualTo(TogetherGrid.MaxCell, $"'{label}' sta sulla sua cella");
        }
    }

    [AvaloniaFact]
    public async Task The_menu_of_the_head_asks_to_export_the_group()
    {
        using var o = await OpenAsync();
        var asked = 0;
        o.Vm.ExportRequested += (_, _) => asked++;
        var button = o.Head.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MenuButton");
        button.IsEffectivelyVisible.Should().BeTrue();
        button.Flyout!.ShowAt(button);
        PrivateDbHost.Pump();
        ((MenuFlyout)button.Flyout).Items.OfType<MenuItem>().Single(i => i.Name == "ExportItem").Command!.Execute(null);
        asked.Should().Be(1);
    }
}
