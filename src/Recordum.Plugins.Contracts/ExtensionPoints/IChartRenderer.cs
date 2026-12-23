using Recordum.Plugins.Contracts.Charts;

namespace Recordum.Plugins.Contracts.ExtensionPoints;

/// <summary>
/// Extension registered under <see cref="WellKnownExtensionPoints.ChartRenderer"/>.
/// <see cref="CreateView"/> returns the platform view object (in Recordum an Avalonia control); the host casts it.
/// Returning <see cref="object"/> keeps Contracts UI-free. A view that also implements <see cref="IChartView"/> is given
/// the next model instead of being rebuilt.
/// </summary>
public interface IChartRenderer : IExtensionPoint
{
    bool CanRender(ChartKind kind);
    object CreateView(ChartRenderModel model);
}
