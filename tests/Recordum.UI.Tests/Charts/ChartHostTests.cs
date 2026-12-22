using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FluentAssertions;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Plugins.Contracts.ExtensionPoints;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Plugins.ExtensionPoints;
using Recordum.UI.Charts;
using Recordum.UI.Diagnostics;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Charts;

/// <summary>Il posto di un grafico: chi disegna lo dice il registro dei plugin, e senza nessuno lo si dice all'utente.</summary>
public sealed class ChartHostTests
{
    private static ChartRenderModel Model(double y, ChartKind kind = ChartKind.Bar) =>
        new(kind, "Corsa", [new ChartSeriesModel("Corsa", "#3B7A57", [new ChartPoint(1, y, "ieri", $"{y} km")])], new ChartAxisModel(), new ChartAxisModel());

    private sealed class Renderer(Func<ChartRenderModel, object> create, Func<ChartKind, bool>? can = null) : IChartRenderer
    {
        public ExtensionPointId PointId => WellKnownExtensionPoints.ChartRenderer;
        public string PluginId => "prova";
        public bool CanRender(ChartKind kind) => can?.Invoke(kind) ?? true;
        public object CreateView(ChartRenderModel model) => create(model);
    }

    private static Window Show(ChartHost host, IExtensionPointRegistry? registry)
    {
        var window = new Window { Width = 400, Height = 240, Content = new Border { Child = host } };
        if (registry is not null) ChartHost.SetRegistry(window, registry);
        window.Show();
        PrivateDbHost.Pump();
        return window;
    }

    private static string? Said(ChartHost host) => host.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => t.IsEffectivelyVisible && t.Classes.Contains("help"))?.Text;

    [AvaloniaFact]
    public void The_window_says_who_draws_and_the_view_stays_when_only_the_data_change()
    {
        var host = new ChartHost { Model = Model(5) };
        var window = Show(host, ChartRegistry.WithRenderer());
        var view = host.Child.Should().BeOfType<ChartView>().Subject;
        view.Bounds.Width.Should().BeGreaterThan(300);

        host.Model = Model(7);
        PrivateDbHost.Pump();
        host.Child.Should().BeSameAs(view, "dopo una registrazione cambiano i dati, non il posto dove si stava leggendo");
        view.Model!.Series[0].Points[0].Y.Should().Be(7);

        host.Model = null;
        host.Child.Should().BeNull();
        window.Close();
    }

    [AvaloniaFact]
    public void Another_renderer_can_take_a_kind_of_chart()
    {
        var registry = ChartRegistry.WithRenderer(new Renderer(_ => new Button { Content = "torta di un altro" }, k => k == ChartKind.Pie));
        registry.Register(new(new AvaloniaChartRenderer().PluginId, WellKnownExtensionPoints.ChartRenderer, new AvaloniaChartRenderer()));
        var host = new ChartHost { Model = Model(5, ChartKind.Pie) };
        var window = Show(host, registry);
        host.Child.Should().BeOfType<Button>();
        host.Model = Model(5);
        host.Child.Should().BeOfType<ChartView>("quel plugin fa solo le torte");
        window.Close();
    }

    [AvaloniaFact]
    public void Without_anyone_who_draws_it_says_so_instead_of_leaving_a_hole()
    {
        using var culture = TestCulture.Pin();
        var host = new ChartHost { Model = Model(5) };
        var window = Show(host, new ExtensionPointRegistry());
        Said(host).Should().Be("I grafici non sono partiti. Chiudi Recordum e riaprilo.");
        window.Close();
    }

    [AvaloniaFact]
    public void A_plugin_that_breaks_does_not_take_the_screen_with_it()
    {
        using var culture = TestCulture.Pin();
        var host = new ChartHost { Model = Model(5) };
        var window = Show(host, ChartRegistry.WithRenderer(new Renderer(_ => throw new InvalidOperationException("rotto"))));
        Said(host).Should().Be("I grafici non sono partiti. Chiudi Recordum e riaprilo.");
        window.Close();
        var other = new ChartHost { Model = Model(5) };
        window = Show(other, ChartRegistry.WithRenderer(new Renderer(_ => "non è una vista")));
        Said(other).Should().NotBeNull();
        window.Close();
    }
}
