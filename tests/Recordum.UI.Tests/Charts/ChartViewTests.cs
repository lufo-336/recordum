using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Recordum.Plugins.Contracts.Charts;
using Recordum.UI.Charts;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Charts;

/// <summary>Il grafico a schermo: si legge col mouse, con le frecce e con un lettore di schermo, in chiaro e in scuro.</summary>
public sealed class ChartViewTests
{
    private static readonly DateOnly First = new(2026, 12, 1);

    private static ChartPoint Day(int i, double km) => new(First.AddDays(i).DayNumber, km, First.AddDays(i).ToString("dddd d MMMM"), $"{km:0.#} km");

    private static ChartSeriesModel Run(params double[] km) => new("Corsa", "#3B7A57", [.. km.Select((v, i) => Day(i, v))]);
    private static ChartSeriesModel Bike(params double[] km) => new("Bici", "#C2703D", [.. km.Select((v, i) => Day(i, v))]);

    private static ChartRenderModel Model(ChartKind kind, params ChartSeriesModel[] series) => new(kind, "Allenamento", series,
        new ChartAxisModel(Scale: ChartScale.Time) { From = First.DayNumber, To = First.DayNumber + 13 }, new ChartAxisModel("km"))
    {
        Summary = "In media 5 km al giorno.", EmptyText = "Nessuna registrazione in questo periodo",
    };

    private static Window Show(Control content, ThemeVariant? variant = null, double width = 520, double height = 260)
    {
        var window = new Window { Width = width, Height = height, Content = new Border { Padding = new Thickness(16), Child = content }, RequestedThemeVariant = variant ?? ThemeVariant.Light };
        window.Show();
        Settle();
        return window;
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static ChartPlot Plot(ChartView view) => view.GetVisualDescendants().OfType<ChartPlot>().Single();

    private static void MoveTo(Window window, ChartPlot plot, double x, double y)
    {
        window.MouseMove(plot.TranslatePoint(new Point(x, y), window)!.Value);
        Settle();
    }

    [AvaloniaFact]
    public void The_mouse_over_a_day_says_which_day_and_how_much()
    {
        using var culture = TestCulture.Pin();
        var view = new ChartView { Model = Model(ChartKind.Bar, Run(5, 0, 7.5)) };
        var window = Show(view);
        var plot = Plot(view);
        plot.Reading.Should().BeNull();

        MoveTo(window, plot, plot.Scene.Stops[2].X, 60);
        plot.Reading.Should().Be("giovedì 3 dicembre\n7,5 km");

        window.MouseMove(new Point(1, 1));
        Settle();
        plot.Reading.Should().BeNull("il mouse è andato via");
        window.Close();
    }

    [AvaloniaFact]
    public void With_more_than_one_series_each_says_its_name()
    {
        using var culture = TestCulture.Pin();
        var view = new ChartView { Model = Model(ChartKind.Line, Run(5, 6), Bike(20)) };
        var window = Show(view);
        var plot = Plot(view);
        MoveTo(window, plot, plot.Scene.Stops[0].X, 60);
        plot.Reading.Should().Be("martedì 1 dicembre\nCorsa: 5 km\nBici: 20 km");
        MoveTo(window, plot, plot.Scene.Stops[1].X, 60);
        plot.Reading.Should().Be("mercoledì 2 dicembre\nCorsa: 6 km");
        window.Close();
    }

    [AvaloniaFact]
    public void The_arrows_walk_through_the_days()
    {
        using var culture = TestCulture.Pin();
        var view = new ChartView { Model = Model(ChartKind.Bar, Run(5, 6, 7)) };
        var window = Show(view);
        var plot = Plot(view);

        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        Settle();
        plot.IsFocused.Should().BeTrue("ci si arriva con Tab");
        plot.Reading.Should().Contain("7 km", "si comincia dall'ultimo giorno, il più recente");

        void Press(Key key, PhysicalKey physical) { window.KeyPress(key, RawInputModifiers.None, physical, null); Settle(); }
        Press(Key.Left, PhysicalKey.ArrowLeft);
        plot.Reading.Should().Contain("6 km");
        Press(Key.Home, PhysicalKey.Home);
        plot.Reading.Should().Contain("5 km");
        Press(Key.Left, PhysicalKey.ArrowLeft);
        plot.Reading.Should().Contain("5 km", "prima del primo non c'è niente");
        Press(Key.End, PhysicalKey.End);
        Press(Key.Right, PhysicalKey.ArrowRight);
        plot.Reading.Should().Contain("7 km");
        window.Close();
    }

    [AvaloniaFact]
    public void A_screen_reader_hears_the_summary_and_then_each_day()
    {
        using var culture = TestCulture.Pin();
        var view = new ChartView { Model = Model(ChartKind.Bar, Run(5, 6, 7)) };
        var window = Show(view);
        var plot = Plot(view);
        var peer = ControlAutomationPeer.CreatePeerForElement(plot);
        peer.GetName().Should().Be("Allenamento. In media 5 km al giorno.");
        peer.IsKeyboardFocusable().Should().BeTrue();

        var heard = new List<object?>();
        peer.PropertyChanged += (_, e) => { if (e.Property == ValuePatternIdentifiers.ValueProperty) heard.Add(e.NewValue); };
        plot.Focus(NavigationMethod.Tab);
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        Settle();
        heard.Should().Equal("giovedì 3 dicembre, 7 km", "mercoledì 2 dicembre, 6 km");
        peer.GetProvider<IValueProvider>()!.Value.Should().Be("mercoledì 2 dicembre, 6 km");
        peer.GetProvider<IValueProvider>()!.IsReadOnly.Should().BeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public void The_theme_can_change_while_the_chart_is_open()
    {
        using var culture = TestCulture.Pin();
        var view = new ChartView { Model = Model(ChartKind.Bar, Run(5, 6, 7)) };
        var window = Show(view);
        var plot = Plot(view);
        static Color Of(IBrush? b) => ((ISolidColorBrush)b!).Color;
        var (text, line) = (Of(plot.TextBrush), Of(plot.GridBrush));

        window.RequestedThemeVariant = ThemeVariant.Dark;
        Settle();
        Of(plot.TextBrush).Should().NotBe(text);
        Of(plot.GridBrush).Should().NotBe(line);
        window.TryFindResource("Brush.TextMuted", ThemeVariant.Dark, out var dark).Should().BeTrue();
        Of(plot.TextBrush).Should().Be(Of((IBrush)dark!));
        window.Close();
    }

    [AvaloniaFact]
    public void Without_a_colour_of_its_own_a_series_takes_the_one_of_the_habit_on_screen()
    {
        using var culture = TestCulture.Pin();
        var view = new ChartView { Model = Model(ChartKind.Bar, new ChartSeriesModel("Corsa", null, [Day(0, 5)])) };
        var host = new Border { Child = view };
        host.Resources["Brush.Habit"] = new SolidColorBrush(Colors.Crimson);
        var window = Show(host);
        Plot(view).SeriesBrush.Should().BeAssignableTo<ISolidColorBrush>().Which.Color.Should().Be(Colors.Crimson);
        window.Close();
    }

    [AvaloniaFact]
    public void The_legend_is_there_when_there_is_something_to_tell_apart()
    {
        using var culture = TestCulture.Pin();
        static List<string?> Legend(ChartView v) => [.. v.FindControl<Panel>("Legend")!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text)];

        var one = new ChartView { Model = Model(ChartKind.Bar, Run(5)) };
        var window = Show(one);
        Legend(one).Should().BeEmpty("di una serie sola il nome sta già nel titolo");
        one.Model = Model(ChartKind.Bar, Run(5), Bike(9));
        Settle();
        Legend(one).Should().Equal("Corsa", "Bici");
        one.Model = Model(ChartKind.Bar, Run(5), Bike(9)) with { ShowLegend = false };
        Settle();
        Legend(one).Should().BeEmpty();
        // Una torta senza legenda non dice di chi è una fetta, nemmeno se è una sola.
        one.Model = Model(ChartKind.Pie, Run(5), Bike(15));
        Settle();
        Legend(one).Should().Equal("Corsa", "5 km · 25%", "Bici", "15 km · 75%");
        window.Close();
    }

    [AvaloniaFact]
    public void With_nothing_to_show_it_says_so_and_takes_no_focus()
    {
        using var culture = TestCulture.Pin();
        var view = new ChartView { Model = Model(ChartKind.Line, new ChartSeriesModel("Corsa", null, [])) };
        var window = Show(view);
        var text = view.FindControl<TextBlock>("Empty")!;
        text.IsEffectivelyVisible.Should().BeTrue();
        text.Text.Should().Be("Nessuna registrazione in questo periodo");
        Plot(view).IsEffectivelyVisible.Should().BeFalse();

        view.Model = Model(ChartKind.Line, Run(5));
        Settle();
        text.IsEffectivelyVisible.Should().BeFalse();
        Plot(view).IsEffectivelyVisible.Should().BeTrue();
        window.Close();
    }

    [AvaloniaFact]
    public void New_data_do_not_throw_away_the_day_one_was_reading()
    {
        using var culture = TestCulture.Pin();
        var view = new ChartView { Model = Model(ChartKind.Bar, Run(5, 6, 7)) };
        var window = Show(view);
        var plot = Plot(view);
        plot.Focus(NavigationMethod.Tab);
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        Settle();

        view.Model = Model(ChartKind.Bar, Run(5, 6.5, 7, 8));
        Settle();
        plot.IsFocused.Should().BeTrue();
        plot.Reading.Should().Be("mercoledì 2 dicembre\n6,5 km");

        view.Model = Model(ChartKind.Bar, Run(5));
        Settle();
        plot.Reading.Should().BeNull("quel giorno non c'è più");
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(ChartKind.Line)]
    [InlineData(ChartKind.Area)]
    [InlineData(ChartKind.Bar)]
    [InlineData(ChartKind.StackedBar)]
    [InlineData(ChartKind.Scatter)]
    [InlineData(ChartKind.Pie)]
    public void Every_kind_draws_its_colours(ChartKind kind)
    {
        using var culture = TestCulture.Pin();
        var view = new ChartView { Model = Model(kind, Run(5, 6, 3, 8), Bike(9, 4, 6, 2)) };
        var window = Show(view);
        var seen = Pixels.Of(window, Plot(view));
        seen.Count(Color.Parse("#3B7A57")).Should().BeGreaterThan(20, "si vede la prima serie");
        seen.Count(Color.Parse("#C2703D")).Should().BeGreaterThan(20, "e la seconda");
        window.Close();
    }

    [AvaloniaFact]
    public void A_tiny_space_does_not_break_it()
    {
        using var culture = TestCulture.Pin();
        foreach (var kind in Enum.GetValues<ChartKind>())
            foreach (var size in new[] { new Size(40, 30), new Size(120, 40), new Size(34, 300) })
            {
                var window = Show(new ChartView { Model = Model(kind, Run(5, 6, 3, 8), Bike(9)) }, null, size.Width, size.Height);
                window.Close();
            }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public void Gallery(string theme)
    {
        using var culture = TestCulture.Pin();
        var random = new Random(3);
        double[] Noise(int n, double around, double by) => [.. Enumerable.Range(0, n).Select(_ => Math.Round(around + (random.NextDouble() - 0.5) * by, 1))];
        var mood = Model(ChartKind.Line, new ChartSeriesModel("Umore", "#6A5ACD", [.. Enumerable.Range(0, 14).Where(i => i != 6).Select(i => Day(i, 1 + (i * 7 % 5)))])) with
        {
            YAxis = new ChartAxisModel { From = 1, To = 5, Ticks = [new(1, "Pessimo"), new(2, "Basso"), new(3, "Così così"), new(4, "Buono"), new(5, "Ottimo")] },
        };
        var sleep = Model(ChartKind.Bar, new ChartSeriesModel("Sonno", null, [.. Noise(14, 7 * 3600, 9000).Select((v, i) => Day(i, v))])) with
        {
            YAxis = new ChartAxisModel("ore di sonno", ChartScale.Duration), References = [new(8 * 3600, "obiettivo 8 h")],
        };
        var grid = new Grid { ColumnDefinitions = new("*,*"), RowDefinitions = new("*,*,*,*"), ColumnSpacing = 24, RowSpacing = 16 };
        ChartRenderModel[] models =
        [
            Model(ChartKind.Bar, Run(Noise(14, 5, 6))), mood,
            Model(ChartKind.Bar, Run(Noise(14, 5, 6)), Bike(Noise(14, 14, 10))), Model(ChartKind.StackedBar, Run(Noise(14, 5, 6)), Bike(Noise(14, 14, 10))),
            Model(ChartKind.Area, Run(Noise(14, 6, 6)), Bike(Noise(14, 14, 6))), Model(ChartKind.Pie, Run(12), Bike(30), new ChartSeriesModel("Nuoto", "#2F6DB3", [Day(0, 8)])),
            sleep, Model(ChartKind.Scatter, Run(Noise(14, 6, 6))),
        ];
        for (var i = 0; i < models.Length; i++)
        {
            var view = new ChartView { Model = models[i] };
            Grid.SetRow(view, i / 2);
            Grid.SetColumn(view, i % 2);
            grid.Children.Add(view);
        }
        var window = Show(grid, theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light, 1040, 920);
        var hovered = Plot((ChartView)grid.Children[2]);
        MoveTo(window, hovered, hovered.Scene.Stops[5].X, 40);
        hovered.Reading.Should().NotBeNull();
        ScreenshotProbeTests.Capture(window, $"charts-gallery-{theme}");
        grid.Children.OfType<ChartView>().Should().OnlyContain(v => !Plot(v).Scene.IsEmpty && Plot(v).Bounds.Height > 100);
        window.Close();
    }
}
