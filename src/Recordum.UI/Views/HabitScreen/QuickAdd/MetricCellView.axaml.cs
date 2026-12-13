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

    /// <summary>Telefono: una cella con la scala mette il nome sopra e la scala a tutta larghezza.</summary>
    public static readonly StyledProperty<bool> StackedProperty =
        AvaloniaProperty.Register<MetricCellView, bool>(nameof(Stacked));

    public bool Stacked
    {
        get => GetValue(StackedProperty);
        set => SetValue(StackedProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StackedProperty) UpdateScaleColumn();
    }

    // Si impila solo una scala (i campi numerici stanno bene a fianco del nome anche a 360 px): con Stacked e la scala
    // visibile il nome va sopra e la prima colonna prende lo spazio residuo; altrimenti tutto come sul computer.
    private void UpdateScaleColumn()
    {
        if (InputRow is null || InputRow.ColumnDefinitions.Count == 0) return;
        var stack = Stacked && ScalePanel.IsVisible;
        Layout.Classes.Set("stacked", stack);
        InputRow.ColumnDefinitions[0].Width = stack ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
    }

    public MetricCellView()
    {
        InitializeComponent();
        ScalePanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) UpdateScaleColumn();
        };
        CommitOnEnter.Watch(this);
        RejectedTextGuard.Watch<SeriesCellViewModel>(IntegerBox, this, vm => vm.IntegerValue = null);
        RejectedTextGuard.Watch<SeriesCellViewModel>(DecimalBox, this, vm => vm.DecimalValue = null);
        RejectedTextGuard.Watch<SeriesCellViewModel>(DurationBox, this, vm => vm.DurationValue = null);
    }
}
