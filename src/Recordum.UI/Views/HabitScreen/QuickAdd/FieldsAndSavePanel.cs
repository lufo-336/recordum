using Avalonia;
using Avalonia.Controls;

namespace Recordum.UI.Views.HabitScreen.QuickAdd;

/// <summary>I campi da compilare e il loro «Salva». Finché i campi stanno su una riga il pulsante la chiude; quando vanno a capo, con una
/// scala o con le serie incorniciate (dove vale per tutte), o se accanto non ci sta, va sotto a destra.</summary>
public sealed class FieldsAndSavePanel : Panel
{
    private const double RowGap = 8;
    private bool _below;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children is not [var fields, var save]) return base.MeasureOverride(availableSize);
        fields.Measure(availableSize);
        save.Measure(availableSize);
        var (f, s) = (fields.DesiredSize, save.DesiredSize);
        _below = f.Height > 1.5 * s.Height || f.Width + s.Width > availableSize.Width;
        return _below ? new Size(Math.Max(f.Width, s.Width), f.Height + RowGap + s.Height) : new Size(f.Width + s.Width, Math.Max(f.Height, s.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children is not [var fields, var save]) return base.ArrangeOverride(finalSize);
        var (f, s) = (fields.DesiredSize, save.DesiredSize);
        var x = finalSize.Width - s.Width;
        fields.Arrange(_below ? new Rect(0, 0, finalSize.Width, f.Height) : new Rect(0, (finalSize.Height - f.Height) / 2, x, f.Height));
        save.Arrange(new Rect(x, _below ? f.Height + RowGap : (finalSize.Height - s.Height) / 2, s.Width, s.Height));
        return finalSize;
    }
}
