using Recordum.Plugins.Contracts.ExtensionPoints;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Plugins.ExtensionPoints;
using Recordum.UI.Charts;

namespace Recordum.UI.Tests.Fixtures;

/// <summary>Il registro dei plugin come lo lascia l'avvio del computer: con il disegnatore di casa.</summary>
internal static class ChartRegistry
{
    public static ExtensionPointRegistry WithRenderer(IChartRenderer? renderer = null)
    {
        var registry = new ExtensionPointRegistry();
        renderer ??= new AvaloniaChartRenderer();
        registry.Register(new ExtensionRegistration(renderer.PluginId, WellKnownExtensionPoints.ChartRenderer, renderer));
        return registry;
    }
}
