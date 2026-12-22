using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Charts;

namespace Recordum.Presentation.ViewModels.Charts;

public sealed class ChartListItemViewModel(Chart chart)
{
    public Guid ChartId { get; } = chart.Id;
    public string Name { get; } = chart.Name;
    public ChartKind Kind { get; } = ChartKindParser.Parse(chart.ChartType);
}
