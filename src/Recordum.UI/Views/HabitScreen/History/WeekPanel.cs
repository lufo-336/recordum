using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Recordum.UI.Views.HabitScreen.History;

/// <summary>I giorni in sette colonne, da un bordo all'altro. Si arrotonda dove finisce ogni colonna, non quanto è larga: con sette
/// larghezze arrotondate (UniformGrid) la domenica usciva dal riquadro, che le tagliava gli angoli.</summary>
public sealed class WeekPanel : Panel
{
    private const int Days = 7;
    private double _rowHeight;

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0;
        _rowHeight = 0;
        foreach (var child in Children)
        {
            child.Measure(new Size(availableSize.Width / Days, double.PositiveInfinity));
            width = Math.Max(width, child.DesiredSize.Width);
            _rowHeight = Math.Max(_rowHeight, child.DesiredSize.Height);
        }
        return new Size(width * Days, _rowHeight * Math.Ceiling(Children.Count / (double)Days));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var scale = LayoutHelper.GetLayoutScale(this);
        double Edge(int column) => LayoutHelper.RoundLayoutValue(finalSize.Width * column / Days, scale);
        for (var i = 0; i < Children.Count; i++)
        {
            var (row, column) = Math.DivRem(i, Days);
            Children[i].Arrange(new Rect(Edge(column), row * _rowHeight, Edge(column + 1) - Edge(column), _rowHeight));
        }
        return finalSize;
    }
}
