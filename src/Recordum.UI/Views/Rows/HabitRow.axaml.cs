using Avalonia;
using Avalonia.Controls;
using Recordum.UI.Controls;

namespace Recordum.UI.Views.Rows;

public partial class HabitRow : UserControl
{
    static HabitRow()
    {
        HomeRowsMetrics.RowsProperty.Changed.AddClassHandler<HabitRow>((row, _) => row.ApplyRows());
        HomeRowsMetrics.TouchProperty.Changed.AddClassHandler<HabitRow>((row, _) => row.ApplyRows());
    }

    // InitializeComponent(), mai AvaloniaXamlLoader.Load(this): il secondo non cabla gli x:Name.
    public HabitRow()
    {
        InitializeComponent();
        ApplyRows();
        RowMenu.AttachOnDemand(this, MenuHost);
    }

    private void ApplyRows()
    {
        var m = HomeRowsMetrics.Of(this);
        MenuHost.Height = m.RowHeight;
        var touch = HomeRowsMetrics.GetTouch(this);
        QuickLog.Classes.Set("touch", touch);
        if (touch)
        {
            // Sotto il dito: 40 × 40 d'area attiva (il bordo trasparente del template .touch), a vista il comando resta
            // di m.Command e nello stesso posto (il margine sinistro negativo restituisce la cornice).
            var pad = (HomeRowsMetrics.TouchTarget - m.Command) / 2;
            QuickLog.Width = HomeRowsMetrics.TouchTarget;
            QuickLog.Height = HomeRowsMetrics.TouchTarget;
            QuickLog.Margin = new Thickness(-pad, 0, 7 - pad, 0);
        }
        else
        {
            QuickLog.Width = m.Command;
            QuickLog.Height = m.Command - 2;
            QuickLog.Margin = new Thickness(0, 0, 7, 0);
        }
    }
}
