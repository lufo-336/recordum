using Recordum.Plugins.Contracts.Charts;
using Recordum.Plugins.Contracts.ExtensionPoints;
using Recordum.Plugins.ExtensionPoints;
using Recordum.Plugins.Hosting;
using Recordum.Plugins.Management;
using Recordum.Plugins.Permissions;
using Xunit;

namespace Recordum.Plugins.ChartEngine.Tests;

public sealed class ChartEngineActivatorTests
{
    private sealed class Renderer : IChartRenderer
    {
        public ExtensionPointId PointId => WellKnownExtensionPoints.ChartRenderer;
        public string PluginId => ChartEngineManifest.PluginId;
        public bool CanRender(ChartKind kind) => true;
        public object CreateView(ChartRenderModel model) => new();
    }

    private readonly ExtensionPointRegistry _registry = new();
    private readonly PluginManager _manager;

    public ChartEngineActivatorTests() => _manager = new PluginManager(new InProcessPluginHost(), new AlwaysAllowPermissionBroker(), _registry);

    [Fact]
    public async Task The_plugin_starts_and_its_renderer_can_be_found()
    {
        var renderer = new Renderer();
        await new ChartEngineActivator(_manager, _registry, [renderer]).ActivateAsync();

        Assert.Same(renderer, Assert.Single(_registry.GetExtensions(WellKnownExtensionPoints.ChartRenderer)));
        Assert.Equal("io.recordum.chart-engine", Assert.Single(_manager.ListActivatedManifests()).Id);
    }

    [Fact]
    public async Task Starting_twice_does_not_register_it_twice()
    {
        var activator = new ChartEngineActivator(_manager, _registry, [new Renderer()]);
        await activator.ActivateAsync();
        await activator.ActivateAsync(); // must not throw "already loaded".

        Assert.Single(_manager.ListActivatedManifests());
        Assert.Single(_registry.GetExtensions(WellKnownExtensionPoints.ChartRenderer));
    }

    /// <summary>Una testa che non disegna grafici (il telefono, per ora) accende il plugin lo stesso.</summary>
    [Fact]
    public async Task Without_a_renderer_it_starts_all_the_same()
    {
        await new ChartEngineActivator(_manager, _registry, []).ActivateAsync();
        Assert.Empty(_registry.GetExtensions(WellKnownExtensionPoints.ChartRenderer));
        Assert.Single(_manager.ListActivatedManifests());
    }
}
