using Avalonia;
using Avalonia.Controls;
using Recordum.UI.Controls;

namespace Recordum.UI.Views.Rows;

public partial class GroupRow : UserControl
{
    static GroupRow()
    {
        HomeRowsMetrics.RowsProperty.Changed.AddClassHandler<GroupRow>((row, _) => row.ApplyRows());
        HomeRowsMetrics.TouchProperty.Changed.AddClassHandler<GroupRow>((row, _) => row.ApplyRows());
    }

    public GroupRow()
    {
        InitializeComponent();
        ApplyRows();
        RowMenu.AttachOnDemand(this, MenuHost, Block);
    }

    private void ApplyRows()
    {
        MenuHost.Height = HomeRowsMetrics.Of(this).RowHeight;
        // Sotto il dito la freccia ha 40 × 40 d'area.
        var touch = HomeRowsMetrics.GetTouch(this);
        Block.Classes.Set("touch", touch);   // niente bordo di selezione sul telefono (TEL5-25 d)
        var size = touch ? HomeRowsMetrics.TouchTarget : 22;
        Chevron.Width = size;
        Chevron.Height = size;
        // Niente sovrapposizioni: a sinistra la scheda ritaglia, a destra il nome starebbe sopra. Il nome si sposta.
        Chevron.Margin = touch ? new Thickness(0) : new Thickness(4, 0, 0, 0);
    }
}
