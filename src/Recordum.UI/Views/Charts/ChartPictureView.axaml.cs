using Avalonia;
using Avalonia.Controls;
using Recordum.Presentation.Charts;
using Recordum.UI.Charts;

namespace Recordum.UI.Views.Charts;

public partial class ChartPictureView : UserControl
{
    /// <summary>Un riquadro solo prende il posto che serve; più d'uno devono stare insieme sotto gli occhi.</summary>
    internal const double AloneHeight = 320;
    internal const double StackedHeight = 200;

    public static readonly StyledProperty<ChartPicture?> PictureProperty = AvaloniaProperty.Register<ChartPictureView, ChartPicture?>(nameof(Picture));

    public ChartPicture? Picture { get => GetValue(PictureProperty); set => SetValue(PictureProperty, value); }

    public ChartPictureView()
    {
        InitializeComponent();
        Show();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PictureProperty) Show();
    }

    private void Show()
    {
        if (Root is null) return;
        Root.IsVisible = Picture is not null;
        Root.DataContext = Picture;
        var panels = Picture?.Panels ?? [];
        var hosts = PanelsHost.Children;
        while (hosts.Count > panels.Count) hosts.RemoveAt(hosts.Count - 1);
        while (hosts.Count < panels.Count) hosts.Add(new ChartHost());
        for (var i = 0; i < panels.Count; i++)
        {
            hosts[i].Height = panels.Count == 1 ? AloneHeight : StackedHeight;
            ((ChartHost)hosts[i]).Model = panels[i];
        }
        PanelsHost.IsVisible = panels.Count > 0;
    }
}
