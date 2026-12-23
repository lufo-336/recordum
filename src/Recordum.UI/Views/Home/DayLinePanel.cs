using Avalonia;
using Avalonia.Controls;

namespace Recordum.UI.Views.Home;

/// <summary>Una scritta che si può dire per intero (<see cref="Whole"/>) o in breve: quale delle due lo decide chi la dispone.</summary>
public sealed class BriefText : TextBlock
{
    public static readonly StyledProperty<string?> WholeProperty = AvaloniaProperty.Register<BriefText, string?>(nameof(Whole));
    public static readonly StyledProperty<string?> BriefProperty = AvaloniaProperty.Register<BriefText, string?>(nameof(Brief));

    private bool _isBrief;

    protected override Type StyleKeyOverride => typeof(TextBlock);

    public string? Whole { get => GetValue(WholeProperty); set => SetValue(WholeProperty, value); }

    /// <summary>Null o vuota quando non c'è niente da accorciare.</summary>
    public string? Brief { get => GetValue(BriefProperty); set => SetValue(BriefProperty, value); }

    internal void Shorten(bool brief)
    {
        _isBrief = brief;
        Say();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WholeProperty || change.Property == BriefProperty) Say();
    }

    private void Say() => Text = _isBrief && Brief is { Length: > 0 } brief ? brief : Whole;
}

/// <summary>Il giorno nella testa della Home: titolo, data e conto in fila. Se interi non ci stanno, il giorno si dice in breve:
/// «Wednesday, Octo…» non dice che giorno è, e il conto finiva sotto le frecce. Se non basta la data cede il posto agli altri due.</summary>
public sealed class DayLinePanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children is not [var title, var date, var count]) return base.MeasureOverride(availableSize);
        foreach (var brief in new[] { false, true })
        {
            foreach (var text in Children.OfType<BriefText>()) text.Shorten(brief);
            foreach (var child in Children) child.Measure(Size.Infinity);
            if (Children.Sum(c => c.DesiredSize.Width) <= availableSize.Width) break;
        }

        var left = availableSize.Width;
        foreach (var child in new[] { title, count, date })
        {
            // Una data a metà non dice niente: o ci sta, o non si vede.
            child.Measure(new Size(child == date && child.DesiredSize.Width > left ? 0 : left, double.PositiveInfinity));
            left = Math.Max(0, left - child.DesiredSize.Width);
        }
        return new Size(Children.Sum(c => c.DesiredSize.Width), Children.Max(c => c.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var x = 0d;
        foreach (var child in Children)
        {
            child.Arrange(new Rect(x, 0, child.DesiredSize.Width, finalSize.Height));
            x += child.DesiredSize.Width;
        }
        return finalSize;
    }
}
