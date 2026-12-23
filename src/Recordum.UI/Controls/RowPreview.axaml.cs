using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Recordum.Presentation.ViewModels.HabitBuilder.Preview;

namespace Recordum.UI.Controls;

/// <summary>La riga della Home di un <see cref="HomeRowPreviewModel"/>, tinta come in Home. Null = niente da mostrare.</summary>
public partial class RowPreview : UserControl
{
    public static readonly StyledProperty<HomeRowPreviewModel?> ModelProperty =
        AvaloniaProperty.Register<RowPreview, HomeRowPreviewModel?>(nameof(Model));

    /// <summary>Il tema in cui disegnarla; null = quello corrente. Non si chiama <c>Theme</c>: quel nome e' gia'
    /// <see cref="StyledElement.Theme"/> (il ControlTheme), e nasconderlo confonderebbe lo XAML.</summary>
    public static readonly StyledProperty<ThemeVariant?> VariantProperty =
        AvaloniaProperty.Register<RowPreview, ThemeVariant?>(nameof(Variant));

    public HomeRowPreviewModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }
    public ThemeVariant? Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }

    static RowPreview()
    {
        HomeRowsMetrics.RowsProperty.Changed.AddClassHandler<RowPreview>((preview, _) => preview.ApplyRows());
        HomeRowsMetrics.TouchProperty.Changed.AddClassHandler<RowPreview>((preview, _) => preview.ApplyRows());
    }

    public RowPreview()
    {
        InitializeComponent();
        Card.DataContext = null;
    }

    /// <summary>Con i valori dei giorni la riga e' quella della Home (Impostazioni › Aspetto): alta come la versione
    /// scelta da <see cref="HomeRowsMetrics"/>. Senza (creatore, Configura) resta com'era.</summary>
    private void ApplyRows()
    {
        if (Model is { Values.IsDefaultOrEmpty: false })
        {
            HomeRowGrid.Margin = new Thickness(10, 0);
            HomeRowGrid.Height = HomeRowsMetrics.Of(this).RowHeight;
        }
        else
        {
            HomeRowGrid.Margin = new Thickness(10);
            HomeRowGrid.Height = double.NaN;
        }
    }

    /// <summary>Quanti giorni mostra la striscia: la regola della Home sulla larghezza dell'anteprima, così in una colonna
    /// stretta (il creatore) il nome non sparisce. Chi li fissa da sé (Impostazioni › Aspetto) non viene toccato.</summary>
    private bool _ownsVisibleDays;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (Model is not { Values.IsDefaultOrEmpty: false }) return;
        if (IsSet(HeatmapStrip.VisibleDaysProperty) && !_ownsVisibleDays) return;
        _ownsVisibleDays = true;
        HeatmapStrip.SetVisibleDays(this, HomeRowsMetrics.VisibleDays(HomeRowsMetrics.GetRows(this), e.NewSize.Width));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty)
        {
            Card.DataContext = Model;
            Card.IsVisible = Model is not null;
            ApplyRows();
        }
        else if (change.Property == VariantProperty) Scope.RequestedThemeVariant = Variant ?? ThemeVariant.Default;
    }
}
