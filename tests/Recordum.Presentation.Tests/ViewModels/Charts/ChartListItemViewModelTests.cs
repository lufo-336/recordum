using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.ViewModels.Charts;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Charts;

public sealed class ChartListItemViewModelTests
{
    [Fact]
    public void Surfaces_name_and_kind()
    {
        var chart = new Chart { Id = Guid.NewGuid(), Name = "Weight", ChartType = "stacked-bar" };
        var vm = new ChartListItemViewModel(chart);
        Assert.Equal((chart.Id, "Weight", ChartKind.StackedBar), (vm.ChartId, vm.Name, vm.Kind));
    }
}
