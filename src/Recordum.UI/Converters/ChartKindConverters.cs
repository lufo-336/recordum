using Avalonia.Data.Converters;
using Avalonia.Media;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Resources;

namespace Recordum.UI.Converters;

/// <summary>Come si presenta un tipo di grafico: la sua icona e il suo nome.</summary>
public static class ChartKindConverters
{
    public static readonly IValueConverter Icon = new FuncValueConverter<ChartKind, Geometry?>(k => IconKeyToGeometryConverter.Instance.Convert(k switch
    {
        ChartKind.Line => "Icon.ChartLine",
        ChartKind.Area => "Icon.ChartArea",
        ChartKind.StackedBar => "Icon.ChartStacked",
        ChartKind.Scatter => "Icon.ChartScatter",
        ChartKind.Pie => "Icon.ChartPie",
        _ => "Icon.BarChart3",
    }, typeof(Geometry), null, System.Globalization.CultureInfo.CurrentCulture) as Geometry);

    public static readonly IValueConverter Name = new FuncValueConverter<ChartKind, string>(k => k switch
    {
        ChartKind.Line => Strings.Charts_Kind_Line,
        ChartKind.Area => Strings.Charts_Kind_Area,
        ChartKind.StackedBar => Strings.Charts_Kind_StackedBar,
        ChartKind.Scatter => Strings.Charts_Kind_Scatter,
        ChartKind.Pie => Strings.Charts_Kind_Pie,
        _ => Strings.Charts_Kind_Bar,
    });
}
