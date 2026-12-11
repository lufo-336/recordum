using System.Collections;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Recordum.UI.Views.HabitScreen.Head;

/// <summary>I numeri della testa, uguali per un'abitudine e per un gruppo: cambiano solo gli elementi e il colore.</summary>
public partial class FiguresView : UserControl
{
    public static readonly StyledProperty<IEnumerable?> ItemsProperty =
        AvaloniaProperty.Register<FiguresView, IEnumerable?>(nameof(Items));

    public static readonly StyledProperty<string?> HabitColorProperty =
        AvaloniaProperty.Register<FiguresView, string?>(nameof(HabitColor));

    public static readonly StyledProperty<int> MaxItemsProperty =
        AvaloniaProperty.Register<FiguresView, int>(nameof(MaxItems), int.MaxValue);

    public static readonly StyledProperty<bool> SingleRowProperty =
        AvaloniaProperty.Register<FiguresView, bool>(nameof(SingleRow));

    private INotifyCollectionChanged? _observed;
    private int _visibleCount;

    public IEnumerable? Items { get => GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }
    public string? HabitColor { get => GetValue(HabitColorProperty); set => SetValue(HabitColorProperty, value); }
    public int MaxItems { get => GetValue(MaxItemsProperty); set => SetValue(MaxItemsProperty, value); }
    public bool SingleRow { get => GetValue(SingleRowProperty); set => SetValue(SingleRowProperty, value); }

    public FiguresView()
    {
        InitializeComponent();
        Figures.LayoutUpdated += (_, _) => ApplySingleRowColumns();
    }

    /// <summary>Quante colonne di numeri (4 largo, 2 stretto).</summary>
    public int Columns
    {
        set { if (Figures.ItemsPanelRoot is UniformGrid grid) grid.Columns = value; }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsProperty)
        {
            if (_observed is not null) _observed.CollectionChanged -= OnItemsCollectionChanged;
            _observed = Items as INotifyCollectionChanged;
            if (_observed is not null) _observed.CollectionChanged += OnItemsCollectionChanged;
            SyncItems();
        }
        else if (change.Property == MaxItemsProperty)
        {
            SyncItems();
        }
        else if (change.Property == SingleRowProperty)
        {
            ApplySingleRowColumns();
        }
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => SyncItems();

    private void SyncItems()
    {
        var items = Items;
        var limit = Math.Max(0, MaxItems);
        if (items is null || limit == int.MaxValue)
        {
            Figures.ItemsSource = items;
            _visibleCount = CountOf(items);
        }
        else
        {
            var sliced = new List<object?>(Math.Min(limit, 8));
            foreach (var item in items)
            {
                if (sliced.Count >= limit) break;
                sliced.Add(item);
            }
            Figures.ItemsSource = sliced;
            _visibleCount = sliced.Count;
        }
        ApplySingleRowColumns();
    }

    private static int CountOf(IEnumerable? items)
    {
        if (items is null) return 0;
        if (items is ICollection col) return col.Count;
        var n = 0;
        foreach (var _ in items) n++;
        return n;
    }

    private void ApplySingleRowColumns()
    {
        if (!SingleRow || Figures.ItemsPanelRoot is not UniformGrid grid) return;
        grid.Rows = 1;
        grid.Columns = Math.Max(1, _visibleCount);
    }
}
