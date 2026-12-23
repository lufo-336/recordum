using Avalonia;
using Avalonia.Controls;
using Recordum.UI.Behaviors;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;

namespace Recordum.UI.Views.HabitScreen.QuickAdd;

public partial class MetricCellView : UserControl
{
    /// <summary>Il quick-add che ospita la cella: porta il cronometro condiviso (comando e orologio).</summary>
    public static readonly StyledProperty<SeriesQuickAddViewModelBase?> HostProperty =
        AvaloniaProperty.Register<MetricCellView, SeriesQuickAddViewModelBase?>(nameof(Host));

    public SeriesQuickAddViewModelBase? Host
    {
        get => GetValue(HostProperty);
        set => SetValue(HostProperty, value);
    }

    /// <summary>Telefono: una scala ha il nome sopra e prende tutta la larghezza, anche quando ci starebbe accanto.</summary>
    public static readonly StyledProperty<bool> StackedProperty =
        AvaloniaProperty.Register<MetricCellView, bool>(nameof(Stacked));

    public bool Stacked
    {
        get => GetValue(StackedProperty);
        set => SetValue(StackedProperty, value);
    }

    /// <summary>Accanto ad altre celle, sulla stessa riga: il nome è largo quanto il suo testo. In colonna invece i nomi prendono tutti la
    /// stessa larghezza e le caselle si allineano; sulla riga quello spazio lo staccava dalla sua casella e lo attaccava a quella prima.</summary>
    public static readonly StyledProperty<bool> InRowProperty =
        AvaloniaProperty.Register<MetricCellView, bool>(nameof(InRow));

    public bool InRow
    {
        get => GetValue(InRowProperty);
        set => SetValue(InRowProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StackedProperty) InvalidateMeasure();
        if (change.Property == InRowProperty) Layout.Classes.Set("row", InRow);
    }

    /// <summary>Il nome sta accanto alla casella finché ci stanno tutti e due, poi va sopra: in una scheda stretta una scala, o un tempo
    /// col cronometro acceso, uscivano dalla finestra. Con <see cref="Stacked"/> una scala lo ha sopra sempre.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        var above = Stacked && ScalePanel.IsVisible;
        NameAbove(above);
        if (above) return base.MeasureOverride(availableSize);

        var beside = base.MeasureOverride(availableSize.WithWidth(double.PositiveInfinity));
        if (beside.Width <= availableSize.Width) return beside;
        NameAbove(true);
        return base.MeasureOverride(availableSize);
    }

    private void NameAbove(bool above)
    {
        Layout.Classes.Set("stacked", above);
        InputRow.ColumnDefinitions[0].Width = above && ScalePanel.IsVisible ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
    }

    public MetricCellView()
    {
        InitializeComponent();
        CommitOnEnter.Watch(this);
        RejectedTextGuard.Watch<SeriesCellViewModel>(IntegerBox, this, vm => vm.IntegerValue = null);
        RejectedTextGuard.Watch<SeriesCellViewModel>(DecimalBox, this, vm => vm.DecimalValue = null);
        RejectedTextGuard.Watch<SeriesCellViewModel>(DurationBox, this, vm => vm.DurationValue = null);
    }
}
