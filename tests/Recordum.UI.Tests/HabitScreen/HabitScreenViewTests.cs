using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.Head;
using Recordum.UI.Views.HabitScreen.Today;
using Xunit;

namespace Recordum.UI.Tests.HabitScreen;

public class HabitScreenViewTests
{
    // Due colori lontani fra loro e dal default dell'app (#3B82F6 chiaro, #60A5FA scuro).
    private const string Red = "#E11D48";
    private const string Amber = "#F59E0B";

    private static async Task<Guid> CreateHabitAsync(string name, string color, NodeType type = NodeType.Habit)
    {
        using var scope = ShellFixture.Shared.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = type, HabitType = type == NodeType.Habit ? HabitType.Action : null, Name = name, Color = color,
        });
    }

    private static async Task<(HabitScreenViewModel Vm, HabitScreenView View, Window Window)> OpenAsync(Guid id)
    {
        var vm = ShellFixture.Shared.Services.CreateScope().ServiceProvider.GetRequiredService<HabitScreenViewModel>();
        await vm.LoadAsync(id);
        var view = new HabitScreenView { DataContext = vm };
        var w = new Window { Width = 800, Height = 600, Content = view };
        w.Show();
        Pump();
        return (vm, view, w);
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Un quadrato che usa Brush.Accent, in basso a destra, e il suo centro letto dal frame.</summary>
    private static Border AddAccentProbe(HabitScreenView view)
    {
        var probe = new Border { Width = 40, Height = 40, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom };
        probe.Bind(Border.BackgroundProperty, probe.GetResourceObservable("Brush.Accent"));
        Grid.SetRowSpan(probe, 5);
        ((Grid)view.Content!).Children.Add(probe);
        return probe;
    }

    private static Color Pixel(Window w, Control c, double dx = 0, double dy = 0)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2 + dx, c.Bounds.Height / 2 + dy), w)!.Value;
        using var frame = w.CaptureRenderedFrame()!;
        var buffer = new byte[4];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try { frame.CopyPixels(new PixelRect((int)p.X, (int)p.Y, 1, 1), handle.AddrOfPinnedObject(), 4, 4); }
        finally { handle.Free(); }
        return frame.Format == Avalonia.Platform.PixelFormats.Bgra8888
            ? Color.FromRgb(buffer[2], buffer[1], buffer[0]) : Color.FromRgb(buffer[0], buffer[1], buffer[2]);
    }

    // La selezione di lista e' una tinta traslucida: li' si verifica che il colore penda verso quello
    // dell'abitudine (rosso e ambra hanno R > B, il default dell'app e' blu: B > R).
    private static bool Matches(string key, Color c, string hex) =>
        key.StartsWith("ListAccent", StringComparison.Ordinal) || key.Contains("Stroke", StringComparison.Ordinal) ? c.R > c.B + 10 : Near(c, hex);

    private static bool Near(Color a, string hex)
    {
        var b = Color.Parse(hex);
        return Math.Abs(a.R - b.R) <= 3 && Math.Abs(a.G - b.G) <= 3 && Math.Abs(a.B - b.B) <= 3;
    }

    [AvaloniaFact]
    public async Task The_screen_accent_is_the_habit_colour()
    {
        var red = await CreateHabitAsync("Rossa", Red);
        var amber = await CreateHabitAsync("Ambra", Amber);
        var (vm, view, w) = await OpenAsync(red);
        var probe = AddAccentProbe(view);
        var grid = (Grid)view.Content!;
        var box = new CheckBox { IsChecked = true, Content = "x", HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom };
        var slider = new Slider { Minimum = 0, Maximum = 100, Value = 100, Width = 200, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center };
        var list = new ListBox { Width = 120, Height = 40, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top, ItemsSource = new[] { "a" }, SelectedIndex = 0 };
        var text = new TextBox { Width = 120, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in new Control[] { box, slider, list, text }) { Grid.SetRowSpan(c, 5); grid.Children.Add(c); }
        Pump();
        text.Focus();
        Pump();

        // Ogni chiave d'accento che la view scrive e' letta da UN controllo Fluent in UNO stato; ogni riga qui
        // misura quel pixel. Gli stati hover/premuto si forzano con la pseudoclasse. Togliere una chiave da
        // ApplyAccent fa tornare il pixel al blu dell'app.
        var probes = new (string Key, Func<Color> Read)[]
        {
            ("CheckBoxCheckBackgroundFillChecked", () => Check(box, null)),
            ("CheckBoxCheckBackgroundFillCheckedPointerOver", () => Check(box, ":pointerover")),
            ("CheckBoxCheckBackgroundFillCheckedPressed", () => Check(box, ":pressed")),
            ("CheckBoxCheckBackgroundStrokeCheckedPointerOver", () => CheckEdge(box, ":pointerover")),
            ("SliderTrackValueFill", () => Fill(slider, null)),
            ("SliderTrackValueFillPointerOver", () => Fill(slider, ":pointerover")),
            ("SliderTrackValueFillPressed", () => Fill(slider, ":pressed")),
            ("ListAccent", () => Sel(list, null)),
            ("ListAccentPointerOver", () => Sel(list, ":pointerover")),
            ("ListAccentPressed", () => Sel(list, ":pressed")),
            ("TextControlBorderBrushFocused", () => Focus(text)),
        };
        Color Check(CheckBox b, string? pc) => State(b, pc, () => Pixel(w, b.GetVisualDescendants().OfType<Border>().First(x => x.Name == "NormalRectangle"), -8, -8));
        Color CheckEdge(CheckBox b, string pc) => State(b, pc, () => Pixel(w, b.GetVisualDescendants().OfType<Border>().First(x => x.Name == "NormalRectangle"), -b.GetVisualDescendants().OfType<Border>().First(x => x.Name == "NormalRectangle").Bounds.Width / 2 + 0.5, 0));
        Color Fill(Slider sl, string? pc) => State(sl, pc, () => Pixel(w, sl.GetVisualDescendants().OfType<RepeatButton>().First(x => x.Name == "PART_DecreaseButton").GetVisualDescendants().OfType<Border>().First()));
        Color Sel(ListBox l, string? pc) => State(l.GetVisualDescendants().OfType<ListBoxItem>().First(), pc, () => Pixel(w, l.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First()));
        Color Focus(TextBox t) => Pixel(w, t, 0, t.Bounds.Height / 2 - 1);
        Color State(StyledElement el, string? pc, Func<Color> read)
        {
            if (pc is not null) ((Avalonia.Controls.IPseudoClasses)el.Classes).Set(pc, true);
            Pump();
            var c = read();
            if (pc is not null) ((Avalonia.Controls.IPseudoClasses)el.Classes).Set(pc, false);
            Pump();
            return c;
        }

        foreach (var (key, read) in probes)
            Matches(key, read(), Red).Should().BeTrue($"{key} dentro la schermata e' il colore dell'abitudine (letto: {read()})");
        Near(Pixel(w, probe), Red).Should().BeFalse("Brush.Accent resta l'inchiostro: il colore dell'abitudine e' solo per registrare");

        await vm.LoadAsync(amber);   // stesso tab, altra abitudine: la view non si ricostruisce
        Pump();
        foreach (var (key, read) in probes)
            Matches(key, read(), Amber).Should().BeTrue($"{key}: cambiando Node l'accento segue (letto: {read()})");
        w.Close();
    }

    [AvaloniaFact]
    public async Task The_accent_survives_a_theme_switch()
    {
        var red = await CreateHabitAsync("Rossa2", Red);
        var (_, view, w) = await OpenAsync(red);
        var probe = AddAccentProbe(view);
        w.RequestedThemeVariant = ThemeVariant.Light;
        Pump();
        var header = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "HabitName");
        // A destra del nome, che ora occupa tutta la larghezza che gli resta.
        var lightBg = Pixel(w, header, 60, 0);
        Near(lightBg, "#F4F3F1").Should().BeTrue("sfondo chiaro (Brush.Surface)");

        w.RequestedThemeVariant = ThemeVariant.Dark;
        Pump();
        Near(Pixel(w, probe), "#E6E5E1").Should().BeTrue("Brush.Accent resta l'inchiostro anche in scuro");
        Near(Pixel(w, header, 60, 0), "#181817").Should().BeTrue("lo sfondo segue il tema (Brush.Surface scuro)");
        w.Close();
    }

    [AvaloniaFact]
    public async Task The_header_shows_the_habit_name()
    {
        var id = await CreateHabitAsync("Nome visibile", Red);
        var (_, view, w) = await OpenAsync(id);
        view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "HabitName").Text.Should().Be("Nome visibile");
        w.Close();
    }

    [AvaloniaFact]
    public async Task The_column_buttons_are_log_detail_notes_and_configure()
    {
        var id = await CreateHabitAsync("Chip", Red);
        var (_, view, w) = await OpenAsync(id);
        var chips = view.GetVisualDescendants().OfType<ToggleButton>().Where(c => c.Classes.Contains("column")).ToList();
        chips.Should().HaveCount(5);
        chips.Where(c => c.IsVisible).Select(c => c.Name).Should().Equal("ChipCronologia", "ChipDettaglio", "ChipNote", "ChipConfigura");
        w.Close();
    }

    [AvaloniaFact]
    public async Task The_menu_of_the_head_asks_to_export_this_habit()
    {
        var id = await CreateHabitAsync("Da esportare", Red);
        var (vm, view, w) = await OpenAsync(id);
        var asked = 0;
        vm.ExportRequested += (_, _) => asked++;
        var menu = view.GetVisualDescendants().OfType<HeadMenuButton>().Single(m => m.IsEffectivelyVisible);
        var button = menu.FindControl<Button>("MenuButton")!;
        Avalonia.Automation.AutomationProperties.GetName(button).Should().Be(Recordum.Presentation.Resources.Strings.Head_More);

        button.Flyout!.ShowAt(button);
        Pump();
        var item = ((MenuFlyout)button.Flyout).Items.OfType<MenuItem>().Single(i => i.Name == "ExportItem");
        item.Header.Should().Be(Recordum.Presentation.Resources.Strings.Export_Run);
        item.IsEffectivelyEnabled.Should().BeTrue();
        item.Command!.Execute(null);
        asked.Should().Be(1);
        w.Close();
    }

    [AvaloniaFact]
    public async Task The_cronologia_chip_toggles_its_column()
    {
        var id = await CreateHabitAsync("Colonna", Red);
        var (vm, view, w) = await OpenAsync(id);
        var chip = view.GetVisualDescendants().OfType<ToggleButton>().Single(c => c.Name == "ChipCronologia");
        var column = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CronologiaColumn");

        var wasOpen = vm.IsCronologiaOpen;
        chip.IsChecked.Should().Be(wasOpen);
        chip.IsChecked = !wasOpen;   // cio' che fa il clic
        Pump();
        vm.IsCronologiaOpen.Should().Be(!wasOpen);
        column.IsVisible.Should().Be(!wasOpen);
        chip.IsChecked = wasOpen;
        Pump();
        column.IsVisible.Should().Be(wasOpen);
        foreach (var n in new[] { "Map", "RecordsHost" })
            view.GetVisualDescendants().OfType<Control>().Should().Contain(b => b.Name == n);
        w.Close();
    }

    [AvaloniaFact]
    public async Task A_group_shows_its_own_header_with_overview_notes_and_configura()
    {
        var id = await CreateHabitAsync("Gruppo", Amber, NodeType.Group);
        var (_, view, w) = await OpenAsync(id);
        view.GetVisualDescendants().OfType<ToggleButton>().Where(c => c.IsEffectivelyVisible && c.Classes.Contains("column")).Select(c => c.Name)
            .Should().Equal("ChipPanoramica", "ChipNote", "ChipConfigura");
        view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "HabitName" && t.IsEffectivelyVisible).Text.Should().Be("Gruppo");
        w.Close();
    }

    // Copre punto 7 della review: ActionTodayView nasconde serie e Pct30 per un'abitudine Action con frequenza Libera.
    [AvaloniaFact]
    public void Free_action_hides_streak_and_pct30_in_today_strip()
    {
        // ActionTodayView si vede nell'anteprima del creatore (BuilderPreviewPane): la si monta da sola.
        using var scope = ShellFixture.Shared.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var content = new Recordum.Presentation.ViewModels.HabitScreen.Today.ActionTodayContent(
            sp.GetRequiredService<ICompletionService>(), sp.GetRequiredService<IStreakAggregator>(),
            sp.GetRequiredService<IHourlyDistributionQueryService>(), sp.GetRequiredService<Recordum.Core.Abstractions.IClock>())
        {
            CurrentStreak = 3,
            Pct30 = 80,
        };
        var view = new ActionTodayView { DataContext = content };
        var w = new Window { Width = 600, Height = 200, Content = view };
        w.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            TextBlock Streak() => view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "Streak");
            TextBlock Pct() => view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text != null && t.Text.Contains('%'));
            Streak().IsEffectivelyVisible.Should().BeTrue();
            Pct().IsEffectivelyVisible.Should().BeTrue();

            content.IsFreeSchedule = true;
            Dispatcher.UIThread.RunJobs();

            Streak().IsEffectivelyVisible.Should().BeFalse();
            Pct().IsEffectivelyVisible.Should().BeFalse();
        }
        finally { w.Close(); }
    }
}
