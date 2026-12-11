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
        HomeRowsMetrics.TwoCommandsProperty.Changed.AddClassHandler<HabitRow>((row, _) => row.ApplyRows());
    }

    // InitializeComponent(), mai AvaloniaXamlLoader.Load(this): il secondo non cabla gli x:Name.
    public HabitRow()
    {
        InitializeComponent();
        ApplyRows();
        RowMenu.AttachOnDemand(this, MenuHost);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ApplyRows();
    }

    private void ApplyRows()
    {
        var m = HomeRowsMetrics.Of(this);
        var two = HomeRowsMetrics.GetTwoCommands(this);
        var touch = HomeRowsMetrics.GetTouch(this);
        MenuHost.Height = m.RowHeight;
        CommandsHost.Width = HomeRowsMetrics.CommandsWidth(m, two);

        QuickLog.Classes.Set("touch", touch);
        SessionToggle.Classes.Set("touch", touch);
        if (touch)
        {
            // Sotto il dito: 40 × 40 d'area attiva (il bordo trasparente del template .touch), a vista il comando resta
            // di m.Command e nello stesso posto (il margine sinistro negativo restituisce la cornice).
            var pad = (HomeRowsMetrics.TouchTarget - m.Command) / 2;
            var quickTrailing = two ? HomeRowsMetrics.CommandGap : HomeRowsMetrics.CommandTrailing;
            QuickLog.Width = HomeRowsMetrics.TouchTarget;
            QuickLog.Height = HomeRowsMetrics.TouchTarget;
            QuickLog.Margin = new Thickness(-pad, 0, quickTrailing - pad, 0);

            SessionToggle.Width = HomeRowsMetrics.TouchTarget;
            SessionToggle.Height = HomeRowsMetrics.TouchTarget;
            SessionToggle.Margin = new Thickness(-pad, 0, HomeRowsMetrics.CommandTrailing - pad, 0);
        }
        else
        {
            QuickLog.Width = m.Command;
            QuickLog.Height = m.Command - 2;
            QuickLog.Margin = new Thickness(0, 0, two ? HomeRowsMetrics.CommandGap : HomeRowsMetrics.CommandTrailing, 0);

            SessionToggle.Width = m.Command;
            SessionToggle.Height = m.Command - 2;
            SessionToggle.Margin = new Thickness(0, 0, HomeRowsMetrics.CommandTrailing, 0);
        }
    }
}
