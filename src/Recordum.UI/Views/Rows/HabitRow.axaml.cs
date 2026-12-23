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
        RowMenu.AttachOnDemand(this, MenuHost, Block);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ApplyRows();
    }

    private const double TodayIncrementRingOutset = 2;
    private const double TodayIncrementRightReach = 3;

    private void ApplyRows()
    {
        var m = HomeRowsMetrics.Of(this);
        var touch = HomeRowsMetrics.GetTouch(this);
        // Sul telefono la selezione serve solo ad aprire la pagina: niente bordo di selezione (TEL5-25 d).
        Block.Classes.Set("touch", touch);
        MenuHost.Height = m.RowHeight;
        CommandsHost.Width = HomeRowsMetrics.CommandsWidth(m);

        ApplyCommandGeometry(QuickLog, m, touch);
        ApplyCommandGeometry(SessionToggle, m, touch);
        ApplyCommandGeometry(BringBack, m, touch);

        var cellW = m.Column;
        var cellH = m.CellHeight;
        var radius = m.Marks ? 4d : 5d;
        // Il bordo gira attorno alla cella, fuori dal suo colore (RingOutset per lato): sulla cella piena dei «Segni» un
        // bordo dentro la cella spariva. Le coperture restano della misura della cella.
        var boxW = cellW + 2 * TodayIncrementRingOutset;
        TodayIncrementBox.Width = boxW;
        TodayIncrementBox.Height = cellH + 2 * TodayIncrementRingOutset;
        TodayIncrementBox.CornerRadius = new CornerRadius(radius + TodayIncrementRingOutset);
        var innerRadius = new CornerRadius(Math.Max(0, radius + TodayIncrementRingOutset - 1.5));
        TodayIncrementCoverPane.CornerRadius = innerRadius;
        TodayIncrementCoverTint.CornerRadius = innerRadius;

        // L'area toccabile cresce verso sinistra: a destra ci sono solo gli 8 px prima di ▶/■, che col dito comincia
        // già 4 px prima del suo bordo (review del 2026-12-14). A destra al massimo TodayIncrementRightReach.
        var hitW = Math.Max(HomeRowsMetrics.TodayIncrementMinWidth, boxW);
        var extra = hitW - cellW;
        var right = Math.Min(TodayIncrementRightReach, extra / 2);
        var left = extra - right;
        TodayIncrement.Width = hitW;
        TodayIncrement.Height = m.RowHeight;
        TodayIncrement.Margin = new Thickness(-left, 0, -right, 0);
        // Il contenuto è centrato nel pulsante: con le due estensioni diverse va riportato sopra la cella.
        TodayIncrementBox.Margin = new Thickness(left - right, 0, 0, 0);
    }

    internal static void ApplyCommandGeometry(Button button, HomeRowsMetrics m, bool touch)
    {
        button.Classes.Set("touch", touch);
        if (touch)
        {
            // Sotto il dito: 40 × 40 d'area attiva (il bordo trasparente del template .touch), a vista il comando resta
            // di m.Command e nello stesso posto (il margine sinistro negativo restituisce la cornice).
            var pad = (HomeRowsMetrics.TouchTarget - m.Command) / 2;
            button.Width = HomeRowsMetrics.TouchTarget;
            button.Height = HomeRowsMetrics.TouchTarget;
            button.Margin = new Thickness(-pad, 0, HomeRowsMetrics.CommandTrailing - pad, 0);
        }
        else
        {
            button.Width = m.Command;
            button.Height = m.Command - 2;
            button.Margin = new Thickness(0, 0, HomeRowsMetrics.CommandTrailing, 0);
        }
    }
}
