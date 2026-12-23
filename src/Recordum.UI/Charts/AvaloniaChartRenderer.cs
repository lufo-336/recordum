using Recordum.Plugins.ChartEngine;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Plugins.Contracts.ExtensionPoints;

namespace Recordum.UI.Charts;

/// <summary>Il disegnatore di casa: ogni tipo di grafico, con le primitive di Avalonia.</summary>
public sealed class AvaloniaChartRenderer : IChartRenderer
{
    public ExtensionPointId PointId => WellKnownExtensionPoints.ChartRenderer;
    public string PluginId => ChartEngineManifest.PluginId;
    public bool CanRender(ChartKind kind) => Enum.IsDefined(kind);
    public object CreateView(ChartRenderModel model) => new ChartView { Model = model };
}
