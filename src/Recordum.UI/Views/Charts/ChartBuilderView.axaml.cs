using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Charts;

namespace Recordum.UI.Views.Charts;

public partial class ChartBuilderView : UserControl
{
    public ChartBuilderView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => BuilderTitle.Text = DataContext is ChartBuilderViewModel { IsNew: false } ? Strings.Charts_Builder_EditTitle : Strings.Charts_New;
    }

    /// <summary>Si comincia dall'abitudine: il resto si propone da solo.</summary>
    public void TakeFocus() => Boxes().FirstOrDefault()?.Focus();

    private IEnumerable<ComboBox> Boxes() => SeriesRows.GetVisualDescendants().OfType<ComboBox>().Where(b => b.Name == "HabitBox");

    // Il fuoco va dove si continua a scrivere, dopo che la riga o il campo sono comparsi.
    private void OnAddSeries(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() => Boxes().LastOrDefault()?.Focus(), DispatcherPriority.Loaded);

    private void OnRename(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ChartSeriesRowViewModel row } button) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (row.ShowsLabel) button.FindAncestorOfType<Border>()?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.Name == "LabelBox")?.Focus();
        }, DispatcherPriority.Loaded);
    }

    private void OnNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not ChartBuilderViewModel { SaveCommand: var save } || !save.CanExecute(null)) return;
        save.Execute(null);
        e.Handled = true;
    }
}
