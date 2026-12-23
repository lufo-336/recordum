using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Home;
using Recordum.UI.Behaviors;
using Recordum.UI.Controls;
using Recordum.UI.Views.Rows;

namespace Recordum.UI.Views;

public partial class HomeView : UserControl
{
    public static readonly FuncValueConverter<HomeSort, string> SortLabel = new(s => s switch
    {
        HomeSort.Name => Strings.Home_Filter_Sort_Name,
        HomeSort.LastCompletion => Strings.Home_Filter_Sort_LastCompletion,
        _ => Strings.Home_Filter_Sort_Manual,
    });

    private Point? _pressPoint;
    // Il TopLevel va tenuto da parte: allo stacco GetTopLevel(this) è già null e il gestore resterebbe appeso.
    private TopLevel? _top;
    private bool _searchOpen;

    public HomeView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnPointerPressedTunnel, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnPointerReleasedTunnel, RoutingStrategies.Tunnel);
        PropertyChanged += (_, e) =>
        {
            // Touch (telefono) cambia la larghezza del comando, quindi il margine dell'intestazione.
            if (e.Property == BoundsProperty || e.Property == HomeRowsMetrics.TouchProperty) ApplyWidthRules();
        };
        DataContextChanged += (_, _) => WatchStripLength();
        SearchBox.LostFocus += (_, _) => { if (string.IsNullOrEmpty(SearchBox.Text)) CloseSearch(); };
    }

    // I giorni visibili li dice HomeRowsMetrics.VisibleDays; sotto i 320 px la data accanto a "Oggi" si nasconde,
    // sotto i 400 si stringe la ricerca e sparisce il testo di "Fatte". L'intestazione dei giorni non è più lunga della
    // striscia più lunga fra le righe.
    internal const double FourteenDaysFrom = 640;
    internal const double SevenDaysFrom = 400;
    internal const double DateFrom = 320;

    private HomeViewModel? _watched;

    private void WatchStripLength()
    {
        if (_watched is not null) _watched.PropertyChanged -= OnHomePropertyChanged;
        _watched = DataContext as HomeViewModel;
        if (_watched is not null) _watched.PropertyChanged += OnHomePropertyChanged;
        ApplyRowsStyle();
    }

    private void ApplyRowsStyle()
    {
        HomeRowsMetrics.SetRows(this, (DataContext as HomeViewModel)?.RowsStyle ?? HomeRows.Comfortable);
        ApplyWidthRules();
    }

    private void OnHomePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(HomeViewModel.RowsStyle):
                ApplyRowsStyle();
                break;
            case nameof(HomeViewModel.MaxVisibleStripLength):
            case nameof(HomeViewModel.ActiveTab):
            case nameof(HomeViewModel.DateLabel):
            case nameof(HomeViewModel.DayCountText):
            case nameof(HomeViewModel.SelectedDay):
            case nameof(HomeViewModel.State):
                ApplyWidthRules();
                break;
            case nameof(HomeViewModel.SearchText):
                // Il cambio di scheda azzera i filtri: se la casella è vuota e non ha il fuoco, si richiude.
                if (_searchOpen && string.IsNullOrEmpty(_watched?.SearchText) && !SearchBox.IsKeyboardFocusWithin)
                    CloseSearch();
                break;
        }
    }

    private void ApplyWidthRules()
    {
        var vm = DataContext as HomeViewModel;

        var width = Bounds.Width;
        if (width <= 0) return;
        var style = HomeRowsMetrics.GetRows(this);
        var days = HomeRowsMetrics.VisibleDays(style, width);
        HeatmapStrip.SetVisibleDays(this, days);
        var longest = vm?.MaxVisibleStripLength ?? 0;
        var headerDays = Math.Max(1, Math.Min(days, longest > 0 ? longest : days));
        HeatmapStrip.SetVisibleDays(DayHeader, headerDays);
        var metrics = HomeRowsMetrics.For(style, HomeRowsMetrics.GetTouch(this));
        DayHeader.Margin = new Thickness(0, 0, HomeRowsMetrics.CommandsWidth(metrics) + 8 + Controls.GroupFrames.RightInset, 2);
        // Con zero righe non si tocca: una ricerca senza risultati non deve riportare a oggi.
        if (vm is not null && longest > 0) vm.MaxDaysBack = headerDays - 1;

        var active = vm is null || vm.ActiveTab == HomeTab.Active;
        TodayDate.IsVisible = !_searchOpen && width >= DateFrom && !string.IsNullOrEmpty(vm?.DateLabel);
        DayCount.IsVisible = !_searchOpen && !string.IsNullOrEmpty(vm?.DayCountText);
        SearchBox.IsVisible = _searchOpen;
        SearchBox.Width = width >= SevenDaysFrom ? 200 : 120;
        BackToActiveButton.IsVisible = !active;
        DoneLabel.IsVisible = width >= SevenDaysFrom;
    }

    /// <summary>Apre la ricerca e ci mette il cursore.</summary>
    internal void OpenSearch()
    {
        _searchOpen = true;
        ApplyWidthRules();
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void CloseSearch()
    {
        _searchOpen = false;
        // Una ricerca che non si vede non deve filtrare.
        if (DataContext is HomeViewModel vm && !string.IsNullOrEmpty(vm.SearchText))
            vm.SearchText = null;
        ApplyWidthRules();
    }

    private void OnSearchButtonClick(object? sender, RoutedEventArgs e) => OpenSearch();

    // Le scorciatoie della Home (Ctrl+F e i tasti di riga, D5) non possono stare su HomeView: un
    // evento di tastiera viaggia dalla radice al SOLO elemento a fuoco, quindi finché il fuoco non è
    // dentro la Home — appena aperta non lo è — HomeView non è sul percorso e non vede niente.
    // Si ascolta quindi sul TopLevel e si rinuncia quando il fuoco è su un elemento che NON discende
    // da questa view (tipicamente un tab del workspace): "nessun fuoco" e "fuoco nella Home"
    // funzionano, "fuoco altrove" non viene rubato.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel);
        _top?.AddHandler(KeyUpEvent, OnKeyUpTunnel, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(KeyDownEvent, OnKeyDownTunnel);
        _top?.RemoveHandler(KeyUpEvent, OnKeyUpTunnel);
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnPointerPressedTunnel(object? sender, PointerPressedEventArgs e)
    {
        // Il tasto destro non sceglie la riga: sceglierla la apre, e l'elenco si stringe sotto il puntatore prima del menu, che
        // Avalonia mostra al rilascio.
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) _pressPoint = e.GetPosition(this);
    }

    private void OnPointerReleasedTunnel(object? sender, PointerReleasedEventArgs e)
    {
        var press = _pressPoint;
        _pressPoint = null;
        if (DataContext is not HomeViewModel home) return;
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        // Un press-drag non è un clic (D4): oltre la soglia del trascinamento non si seleziona.
        if (press is { } p && Distance(p, e.GetPosition(this)) >= TreeDragDropBehavior.DragThreshold) return;

        var (row, interactive) = Probe(e.Source);
        if (interactive) return;
        if (row is not null)
        {
            var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if (ctrl || shift) home.SelectInteractive(row, ctrl, shift);
            else home.SelectRowCommand.Execute(row);
            return;
        }

        // Clic nello spazio vuoto dell'albero: si torna alla Home a tutta larghezza (Modello A) —
        // deseleziona e disattiva il tab. Scatta anche senza righe selezionate, perché un tab può
        // essere attivo mentre SelectedRow è null. Limitato alla regione albero, così la barra
        // superiore e la riga dei filtri non lo fanno scattare.
        if (IsDescendantOfTreeRegion(e.Source)) home.ClickBackground();
    }

    private static double Distance(Point a, Point b)
    {
        var d = a - b;
        return Math.Sqrt(d.X * d.X + d.Y * d.Y);
    }

    private bool IsDescendantOfTreeRegion(object? source)
    {
        for (var v = source as Visual; v is not null; v = v.GetVisualParent())
            if (ReferenceEquals(v, TreeRegion)) return true;
        return false;
    }

    /// <summary>Risale l'albero visuale una volta sola e risponde a due domande: quale riga sta
    /// sotto il punto, e se per arrivarci si è passati da un controllo interattivo (un pulsante, la
    /// casella di rinomina, una voce di menu). Nota di API: Avalonia 12 NON ha più `ButtonBase` —
    /// `Button` è la base di ToggleButton, RadioButton e CheckBox, quindi `is Button` li copre tutti.</summary>
    private static (HomeRowViewModel? Row, bool Interactive) Probe(object? source)
    {
        var interactive = false;
        HomeRowViewModel? found = null;
        for (var v = source as Visual; v is not null; v = v.GetVisualParent())
        {
            if (v is TextBox or Button or MenuItem) interactive = true;
            // NON si esce alla prima riga trovata: le parti interne del template di un TextBox
            // ereditano il DataContext della riga, quindi uscire lì dichiarerebbe "riga, non
            // interattivo" per un clic dentro la casella di rinomina (misurato). Si risale fino in
            // cima: sopra una riga non c'è nessun pulsante, quindi non ci sono falsi positivi.
            if (found is null && v is StyledElement { DataContext: HomeRowViewModel row }) found = row;
        }
        return (found, interactive);
    }

    /// <summary>Se i tasti sono per l'elenco: coi grafici davanti (o un'altra pagina del telefono) la riga scelta non si vede, e Canc non la
    /// butta, Spazio non la registra.</summary>
    private bool HasKeys(out IInputElement? focused)
    {
        focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        return IsEffectivelyVisible && (focused is not Visual fv || this.IsVisualAncestorOf(fv));
    }

    // Il tasto Menu e Maiusc+F10: Avalonia chiede il menu all'elemento a fuoco, e le righe non ne prendono.
    private void OnKeyUpTunnel(object? sender, KeyEventArgs e)
    {
        if (DataContext is not HomeViewModel { SelectedRow: { } row } home || !HasKeys(out var focused) || focused is TextBox or MenuItem) return;
        if (e is not ({ Key: Key.Apps } or { Key: Key.F10, KeyModifiers: KeyModifiers.Shift })) return;
        BringIntoView(home);
        if (this.GetVisualDescendants().OfType<UserControl>().FirstOrDefault(c => c is HabitRow or GroupRow && c.DataContext == row) is not { } shown) return;
        RowMenu.Request(shown);
        e.Handled = true;
    }

    private void OnKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (DataContext is not HomeViewModel home || !HasKeys(out var focused)) return;

        if (e.Key == Key.Escape && _searchOpen && SearchBox.IsKeyboardFocusWithin)
        {
            CloseSearch();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
        {
            OpenSearch();
            e.Handled = true;
            return;
        }

        // Cercare e aprire senza mouse: ↓ passa all'elenco, Invio apre ciò che si è trovato.
        if (SearchBox.IsKeyboardFocusWithin && e.KeyModifiers == KeyModifiers.None && e.Key is Key.Down or Key.Enter)
        {
            e.Handled = true;
            if (home.Rows.Count == 0) return;
            home.SelectFirstFound();
            BringIntoView(home);
            if (e.Key == Key.Enter) home.ActivateSelected();
            else FocusList();
            return;
        }

        // D5: i tasti di riga agiscono sulla riga SELEZIONATA, non su quella che ha il fuoco —
        // in WPF funzionavano solo se il fuoco era su un discendente focusabile della riga.
        if (focused is TextBox) return;
        if (DispatchHomeKey(home, focused, e)) return;
        if (home.SelectedRow is not { } row) return;
        DispatchRowKey(row, e);
    }

    // A2: ↑ ↓ riga, ← → giorno, Spazio log rapido, Invio apre; un Button tiene solo Spazio/Invio, ComboBox e MenuItem tutto.
    private bool DispatchHomeKey(HomeViewModel home, IInputElement? focused, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || focused is ComboBox or MenuItem) return false;
        if (focused is Button && e.Key is Key.Space or Key.Enter) return false;
        switch (e.Key)
        {
            case Key.Down:
                home.SelectNext();
                BringIntoView(home);
                break;
            case Key.Up:
                home.SelectPrevious();
                BringIntoView(home);
                break;
            case Key.Left:
                if (home.PreviousDayCommand.CanExecute(null)) home.PreviousDayCommand.Execute(null);
                break;
            case Key.Right:
                if (home.NextDayCommand.CanExecute(null)) home.NextDayCommand.Execute(null);
                break;
            case Key.Space:
                if (home.SelectedRow?.QuickActionCommand is { } log && log.CanExecute(null)) log.Execute(null);
                break;
            case Key.Enter:
                home.ActivateSelected();
                break;
            default:
                return false;
        }
        e.Handled = true;
        return true;
    }

    // Avalonia 12 non ha ClearFocus: il fuoco lo prende l'elenco, focusabile solo finché lo tiene. Sempre focusabile, un clic su una riga
    // lo toglierebbe a chi sta scrivendo.
    private void FocusList()
    {
        TreeRegion.Focusable = true;
        TreeRegion.Focus();
    }

    private void OnListLostFocus(object? sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(e.Source, TreeRegion)) TreeRegion.Focusable = false;
    }

    private void BringIntoView(HomeViewModel home)
    {
        var index = home.SelectedRow is { } row ? home.Rows.IndexOf(row) : -1;
        if (index < 0) return;
        this.GetVisualDescendants().OfType<ItemsControl>().FirstOrDefault(i => i.Name == "RowsHost")?.ScrollIntoView(index);
    }

    private static void DispatchRowKey(HomeRowViewModel row, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.F2:
                if (row.BeginRenameCommand.CanExecute(null)) row.BeginRenameCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Delete:
                var delete = row.ShowPurge ? row.PurgeCommand : row.SoftDeleteCommand;
                if (delete.CanExecute(null)) delete.Execute(null);
                e.Handled = true;
                break;
            case Key.E when e.KeyModifiers == KeyModifiers.Control:
                var toggle = row.ShowUnarchive ? row.UnarchiveCommand : row.ShowArchive ? row.ArchiveCommand : null;
                if (toggle?.CanExecute(null) == true) toggle.Execute(null);
                e.Handled = true;
                break;
            case Key.R when e.KeyModifiers == KeyModifiers.Control:
                if (row.RestoreCommand.CanExecute(null)) row.RestoreCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }
}

/// <summary>Dispone il blocco titolo a sinistra e gli strumenti a destra su una riga finché ci stanno, poi manda gli
/// strumenti sotto allineati a destra.</summary>
public sealed class HomeHeadPanel : Panel
{
    private const double ColumnGap = 8;
    private const double RowGap = 6;
    private bool _wrapped;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count != 2) return base.MeasureOverride(availableSize);
        var lead = Children[0];
        var tools = Children[1];
        var unbounded = new Size(double.PositiveInfinity, availableSize.Height);
        lead.Measure(unbounded);
        tools.Measure(unbounded);

        var oneRowWidth = lead.DesiredSize.Width + ColumnGap + tools.DesiredSize.Width;
        _wrapped = !double.IsInfinity(availableSize.Width) && oneRowWidth > availableSize.Width;
        if (!_wrapped)
        {
            return new Size(oneRowWidth, Math.Max(lead.DesiredSize.Height, tools.DesiredSize.Height));
        }

        // Rimisura il blocco sinistro con la larghezza disponibile così il titolo si accorcia con i puntini.
        lead.Measure(new Size(availableSize.Width, availableSize.Height));
        tools.Measure(new Size(availableSize.Width, availableSize.Height));   // sotto i 340 px gli strumenti vanno a capo fra loro
        var width = Math.Min(availableSize.Width, Math.Max(lead.DesiredSize.Width, tools.DesiredSize.Width));
        return new Size(width, lead.DesiredSize.Height + RowGap + tools.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count != 2) return base.ArrangeOverride(finalSize);
        var lead = Children[0];
        var tools = Children[1];

        if (!_wrapped)
        {
            var leadY = (finalSize.Height - lead.DesiredSize.Height) / 2;
            var toolsY = (finalSize.Height - tools.DesiredSize.Height) / 2;
            lead.Arrange(new Rect(0, leadY, lead.DesiredSize.Width, lead.DesiredSize.Height));
            tools.Arrange(new Rect(finalSize.Width - tools.DesiredSize.Width, toolsY, tools.DesiredSize.Width, tools.DesiredSize.Height));
        }
        else
        {
            // A tutta larghezza: le frecce del giorno, ancorate a destra nel blocco, non si spostano quando l'etichetta
            // della data si allunga («… · ieri»), sennò il secondo tocco va a vuoto (TEL5-25 a).
            lead.Arrange(new Rect(0, 0, finalSize.Width, lead.DesiredSize.Height));
            var toolsX = Math.Max(0, finalSize.Width - tools.DesiredSize.Width);
            tools.Arrange(new Rect(toolsX, lead.DesiredSize.Height + RowGap, tools.DesiredSize.Width, tools.DesiredSize.Height));
        }
        return finalSize;
    }
}
