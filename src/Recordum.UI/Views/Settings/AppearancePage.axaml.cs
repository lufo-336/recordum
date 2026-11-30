using Avalonia.Controls;
using Recordum.UI.Controls;

namespace Recordum.UI.Views.Settings;

public partial class AppearancePage : UserControl
{
    public AppearancePage()
    {
        InitializeComponent();
        SizeChanged += OnSizeChanged;
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width <= 0) return;
        // Sul telefono (360 px) 7 colonne da 26 px schiaccerebbero il nome della riga d'esempio;
        // sul computer (>= 480 px) restano 7 colonne come nei test desktop.
        var days = e.NewSize.Width < 420 ? 5 : 7;
        HeatmapStrip.SetVisibleDays(HeaderCompact, days);
        HeatmapStrip.SetVisibleDays(PreviewCompact, days);
        HeatmapStrip.SetVisibleDays(HeaderComfortable, days);
        HeatmapStrip.SetVisibleDays(PreviewComfortable, days);
    }
}
