using Recordum.Plugins.Contracts.ExtensionPoints;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Plugins.ChartEngine;

/// <summary>Accende il motore dei grafici. La geometria sta qui; il disegno lo porta la testa, perché è fatto con le primitive
/// della sua interfaccia: qui si registra soltanto.</summary>
public sealed class ChartEngineActivator(IPluginManager manager, IExtensionPointRegistry registry, IEnumerable<IChartRenderer> renderers) : IChartEngineActivator
{
    public async Task ActivateAsync(CancellationToken ct = default)
    {
        // Idempotent: ApplicationInitializer.InitializeAsync may run more than once.
        if (manager.ListActivatedManifests().Any(m => m.Id == ChartEngineManifest.PluginId)) return;

        var manifest = ChartEngineManifest.Create();
        await manager.EnableAsync(manifest, ct).ConfigureAwait(false);
        foreach (var renderer in renderers)
            registry.Register(new ExtensionRegistration(manifest.Id, WellKnownExtensionPoints.ChartRenderer, renderer));
    }
}
