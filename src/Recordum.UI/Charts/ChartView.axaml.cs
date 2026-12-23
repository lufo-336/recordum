using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Recordum.Plugins.Contracts.Charts;
using Recordum.UI.Controls;
using Recordum.UI.Theming;
using Avalonia.Media;

namespace Recordum.UI.Charts;

/// <summary>Un grafico completo: il disegno, la legenda quando le serie sono più d'una, una frase quando non c'è niente.</summary>
public sealed partial class ChartView : UserControl, IChartView
{
    public static readonly StyledProperty<ChartRenderModel?> ModelProperty = AvaloniaProperty.Register<ChartView, ChartRenderModel?>(nameof(Model));

    public ChartRenderModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    public ChartView()
    {
        InitializeComponent();
        Plot.SizeChanged += (_, _) => RefreshShares();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty) Show(Model);
    }

    private void Show(ChartRenderModel? model)
    {
        var something = model is not null && model.Series.Any(s => model.Kind == ChartKind.Pie ? s.Points.Sum(p => p.Y) > 0 : s.Points.Count > 0);
        Plot.Model = model;
        Body.IsVisible = something;
        Empty.Text = model?.EmptyText;
        Empty.IsVisible = !something && !string.IsNullOrEmpty(model?.EmptyText);

        Legend.Children.Clear();
        _shares.Clear();
        if (something && model is { ShowLegend: true } && (model.Series.Count > 1 || model.Kind == ChartKind.Pie))
            for (var i = 0; i < model.Series.Count; i++) Legend.Children.Add(Entry(model, i));
        Legend.IsVisible = Legend.Children.Count > 0;
        RefreshShares();
    }

    private readonly List<(int Series, TextBlock Text)> _shares = [];

    private StackPanel Entry(ChartRenderModel model, int series)
    {
        var swatch = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
        if (HabitColors.TryParse(model.Series[series].ColorHex, out var colour)) swatch.Background = new SolidColorBrush(colour);
        else swatch.SetResourceReference(Border.BackgroundProperty, "Brush.Habit");
        var entry = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 16, 4) };
        entry.Children.Add(swatch);
        entry.Children.Add(Written(model.Series[series].Label, "Brush.Text"));
        if (model.Kind != ChartKind.Pie) return entry;
        var share = Written("", "Brush.TextMuted");
        _shares.Add((series, share));
        entry.Children.Add(share);
        return entry;
    }

    private static TextBlock Written(string text, string brush)
    {
        var block = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240 };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        block.SetResourceReference(TextBlock.FontSizeProperty, "FontSize.Label");
        return block;
    }

    // Le parti di una torta si sanno quando la torta ha una misura.
    private void RefreshShares()
    {
        if (Model is not { } model) return;
        foreach (var (series, text) in _shares) text.Text = Plot.Share(model, series);
    }
}
