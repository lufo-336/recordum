using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Threading;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Detail;

namespace Recordum.UI.Phone;

/// <summary>Scheda "Oggi" della pagina P1 sul telefono per i contatori a sessioni: elenco delle sessioni del giorno,
/// riga "+ Aggiungi sessione" e quadratini delle ultime due settimane.</summary>
public sealed partial class PhoneSessionTodayView : UserControl
{

    private const int TwoWeekDays = 14;

    private HabitScreenViewModel? _vm;
    private INotifyCollectionChanged? _cells;
    private bool _heatmapSyncQueued;

    public PhoneSessionTodayView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Rebind();
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        Unhook();
        base.OnDetachedFromVisualTree(e);
    }

    private void Rebind()
    {
        Unhook();
        _vm = DataContext as HabitScreenViewModel;
        if (_vm is null) return;
        _cells = _vm.Detail.YearHeatmap.Cells;
        _cells.CollectionChanged += OnCellsCollectionChanged;
        SyncTwoWeeks();
    }

    private void Unhook()
    {
        if (_cells is not null) _cells.CollectionChanged -= OnCellsCollectionChanged;
        _cells = null;
        _vm = null;
    }

    private void OnCellsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_heatmapSyncQueued) return;
        _heatmapSyncQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _heatmapSyncQueued = false;
            SyncTwoWeeks();
        }, DispatcherPriority.Loaded);
    }

    private void SyncTwoWeeks()
    {
        if (_vm is null)
        {
            TwoWeeksGrid.ItemsSource = null;
            return;
        }
        var cells = _vm.Detail.YearHeatmap.Cells;
        if (cells.Count == 0)
        {
            TwoWeeksGrid.ItemsSource = Array.Empty<HeatmapCellViewModel>();
            return;
        }
        var skip = Math.Max(0, cells.Count - TwoWeekDays);
        var tail = new List<HeatmapCellViewModel>(Math.Min(TwoWeekDays, cells.Count));
        for (var i = skip; i < cells.Count; i++)
            tail.Add(cells[i]);
        TwoWeeksGrid.ItemsSource = tail;
    }
}
