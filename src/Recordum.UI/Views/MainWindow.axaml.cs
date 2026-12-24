using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Charts;
using Recordum.UI.Controls;
using Recordum.UI.Views.Charts;

namespace Recordum.UI.Views;

public partial class MainWindow : Window
{
    // Glifi della didascalia: un quadrato per massimizzare, due quadrati sfalsati per ripristinare.
    private static readonly Geometry MaximizeGlyph = Geometry.Parse("M5 5h14v14H5z");
    private static readonly Geometry RestoreGlyph = Geometry.Parse("M8 5h11v11 M5 8h11v11H5z");

    private readonly MainWindowViewModel _viewModel;
    private readonly SyncSchedulerHost? _syncScheduler;

    // Com'era la finestra prima dello schermo intero: ci torna uscendo.
    private WindowState _beforeFullScreen = WindowState.Normal;
    // Il gestore delle finestre cambia stato a passi e può far vedere per un attimo quello di mezzo: che lo schermo intero è
    // finito da fuori si decide quando lo stato sta fermo.
    private readonly DispatcherTimer _fullScreenLost;

    // Serve solo per il pubblico designer/preview di Avalonia e per i test che costruiscono la
    // finestra senza contenitore: la strada vera e' il costruttore con il ViewModel.
    public MainWindow() : this(null!) { }

    public MainWindow(MainWindowViewModel viewModel, SyncSchedulerHost? syncScheduler = null, IExtensionPointRegistry? extensions = null)
    {
        _viewModel = viewModel;
        _syncScheduler = syncScheduler;
        // InitializeComponent(), NON AvaloniaXamlLoader.Load(this): senza di esso i campi x:Name
        // restano null e il guasto arriva a runtime, muto.
        InitializeComponent();
        FitToScreen();
        ChartHost.SetRegistry(this, extensions);   // ogni grafico qui dentro chiede al registro chi lo disegna
        if (viewModel is not null)
        {
            DataContext = viewModel;
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        _fullScreenLost = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Normal, (_, _) => OnFullScreenLost());
        _fullScreenLost.Stop();

        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxButton.Click += (_, _) => ToggleMaximize();
        CloseButton.Click += (_, _) => Close();
        SidebarSplitter.DragCompleted += OnSidebarSplitterDragCompleted;

        // Le scorciatoie che devono vincere sul focus corrente viaggiano in tunnel, come il
        // PreviewKeyDown di WPF. handledEventsToo: true NON e' decorativo — le KeyBindings della
        // finestra vengono valutate PRIMA del giro dell'evento e marcano il tasto come gestito,
        // quindi un gestore in tunnel senza questa opzione non viene mai chiamato (misurato: la
        // scheda cambiava ma il workspace non tornava alla Home).
        AddHandler(KeyDownEvent, OnWindowKeyDownTunnel, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Esc invece in risalita, e solo se nessuno l'ha preso: una tendina o un menu aperti si chiudono loro, e sono i primi.
        AddHandler(KeyDownEvent, OnEscape, RoutingStrategies.Bubble);
        Opened += OnOpened;
        Activated += OnActivated;
        Closed += OnClosed;
    }

    /// <summary>La finestra non si apre mai piu' grande dell'area di lavoro dello schermo: il
    /// 1280x760 di default sfondava i display piccoli e spingeva fuori schermo la barra in basso.
    /// <see cref="Screens"/> risponde gia' nel costruttore (verificato su X11), quindi si fa qui
    /// come faceva WPF, prima che la finestra si veda.</summary>
    private void FitToScreen()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;
        // WorkingArea e' in pixel fisici: a scaling 2 un'area di 3840 vale 1920 DIP.
        var scale = screen.Scaling <= 0 ? 1d : screen.Scaling;
        var waWidth = screen.WorkingArea.Width / scale;
        var waHeight = screen.WorkingArea.Height / scale;
        (Width, Height) = ClampToWorkArea(Width, Height, waWidth, waHeight);
        MinWidth = Math.Min(MinWidth, waWidth);
        MinHeight = Math.Min(MinHeight, waHeight);
    }

    /// <summary>Il glifo del pulsante ingrandisci/ripristina, come funzione pura dello stato.
    /// Vale la pena estrarla: il confronto per identita' dell'istanza e' l'unico modo onesto di
    /// provare lo scambio, e il valore iniziale che arriva dallo XAML e' una TERZA istanza.</summary>
    internal static Geometry GlyphFor(WindowState state)
        => state == WindowState.Maximized ? RestoreGlyph : MaximizeGlyph;

    /// <summary>Limite puro: mai piu' grande dell'area di lavoro. Provato a parte.</summary>
    internal static (double Width, double Height) ClampToWorkArea(
        double desiredWidth, double desiredHeight, double workAreaWidth, double workAreaHeight)
        => (Math.Min(desiredWidth, workAreaWidth), Math.Min(desiredHeight, workAreaHeight));

    /// <summary>Le tre decisioni di colonna della Home, in una funzione pura: quanto larga la
    /// barra laterale, quanto largo il workspace, e se il divisore si vede. Sta qui e non in un
    /// ViewModel perche' <see cref="GridLength"/> e' un tipo d'interfaccia e
    /// <c>Recordum.Presentation</c> non puo' nominarlo.</summary>
    /// <summary>La Home come barra laterale: 340 px di partenza, mai meno di 280 trascinando il divisore (§5).</summary>
    internal const double DefaultSidebarWidth = 340d;
    internal const double MinSidebarWidth = 280d;

    internal static (GridLength Sidebar, GridLength Workspace, bool ShowSplitter) ResolveColumns(
        bool panoramica, bool collapsed, double sidebarWidth, bool focusZen)
    {
        if (focusZen) return (new GridLength(0), new GridLength(1, GridUnitType.Star), false);
        if (panoramica) return (new GridLength(1, GridUnitType.Star), new GridLength(0), false);
        if (collapsed) return (new GridLength(0), new GridLength(1, GridUnitType.Star), false);
        var width = sidebarWidth > 0 ? sidebarWidth : DefaultSidebarWidth;
        return (new GridLength(width), new GridLength(1, GridUnitType.Star), true);
    }

    // Un x:Name su una ColumnDefinition NON genera un campo (il generatore Avalonia cabla solo
    // gli elementi dell'albero visuale, e una ColumnDefinition non ne fa parte): si indicizzano.
    private ColumnDefinition SidebarColumn => HomeWorkspace.ColumnDefinitions[0];
    private ColumnDefinition WorkspaceColumn => HomeWorkspace.ColumnDefinitions[2];

    private void ApplyColumns()
    {
        var w = _viewModel.Workspace;
        var (sidebar, workspace, showSplitter) =
            ResolveColumns(w.IsPanoramicaActive, w.SidebarCollapsed, w.SidebarWidth, w.IsFocusZen);
        // Il minimo vale solo quando la barra c'è: chiusa o a pieno schermo la larghezza deve poter andare a 0.
        SidebarColumn.MinWidth = showSplitter ? MinSidebarWidth : 0;
        SidebarColumn.Width = sidebar;
        WorkspaceColumn.Width = workspace;
        SidebarSplitter.IsVisible = showSplitter;
        // Larga zero si nasconde davvero: sennò Canc, Spazio e le frecce agirebbero su una riga che non si vede.
        Home.IsVisible = sidebar.Value > 0;
    }

    private void OnWorkspacePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WorkspaceViewModel.IsPanoramicaActive)
            or nameof(WorkspaceViewModel.SidebarCollapsed)
            or nameof(WorkspaceViewModel.SidebarWidth)
            or nameof(WorkspaceViewModel.IsFocusZen)
            or nameof(WorkspaceViewModel.ActiveSubjectTab))
            ApplyColumns();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.IsFullScreen)) ApplyFullScreen();
        if (e.PropertyName != nameof(MainWindowViewModel.CurrentWorkspace) || !_viewModel.IsChartsWorkspace) return;
        ChartsHost.Content ??= new ChartsView { DataContext = _viewModel.Charts };
        ((ChartsView)ChartsHost.Content).TakeFocus();
    }

    /// <summary>La pagina del diario a schermo intero porta con sé la finestra, e uscendo la lascia com'era.</summary>
    private void ApplyFullScreen()
    {
        if (_viewModel.IsFullScreen)
        {
            if (WindowState != WindowState.Minimized) _beforeFullScreen = WindowState;
            WindowState = WindowState.FullScreen;
        }
        else if (WindowState == WindowState.FullScreen) WindowState = _beforeFullScreen;
        ApplyChrome(IsExtendedIntoWindowDecorations);
    }

    /// <summary>Lo ha tolto il sistema (una sua scorciatoia, un suo pulsante): la pagina torna nella finestra. Ridotta a icona no,
    /// perché da lì a schermo intero ci torna.</summary>
    private void OnFullScreenLost()
    {
        _fullScreenLost.Stop();
        if (_viewModel.IsFullScreen && WindowState is not (WindowState.FullScreen or WindowState.Minimized))
            _viewModel.Workspace.ActiveSubjectTab?.Screen.LeaveFullScreen();
    }

    /// <summary>Il caricamento iniziale lanciato da <c>Opened</c> (async void: nessuno puo' attenderlo). I test lo
    /// attendono per non correre contro il ripristino dello stato del workspace.</summary>
    internal Task Initialization { get; private set; } = Task.CompletedTask;

    private async void OnOpened(object? sender, EventArgs e)
    {
        try
        {
            ApplyChrome(IsExtendedIntoWindowDecorations);
            if (_viewModel is null) return;
            _viewModel.Workspace.PropertyChanged += OnWorkspacePropertyChanged;
            ApplyColumns();
            Initialization = _viewModel.InitializeAsync().AsTask();
            await Initialization.ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // Un guasto transitorio all'avvio non deve uscire come eccezione non osservata (CR15).
            Diagnostics.CrashLogger.Log("MainWindow.OnOpened", ex);
        }
    }

    private void OnActivated(object? sender, EventArgs e) => _syncScheduler?.Nudge();

    private void OnClosed(object? sender, EventArgs e)
    {
        Activated -= OnActivated;
        _fullScreenLost.Stop();
        if (_viewModel is null) return;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.Workspace.PropertyChanged -= OnWorkspacePropertyChanged;
    }

    /// <summary>D7. L'estensione dell'area client e' una RICHIESTA (XAML): su Windows la piattaforma
    /// la accoglie e la barra di 36px e' nostra (i ruoli le danno trascinamento, doppio clic e snap
    /// layout); su Linux/X11 la ignora — misurato — e restano le decorazioni di sistema, che
    /// spostano, massimizzano e ridimensionano da sole. In quel caso i nostri tre pulsanti di
    /// didascalia sarebbero doppioni: si nascondono. Si guarda il risultato, non il sistema.</summary>
    internal void ApplyChrome(bool extended)
    {
        // Dove la barra la disegna il sistema (Linux, D7) la nostra non serve: senza ☰ e senza marchio sarebbe vuota.
        TitleBar.IsVisible = extended && _viewModel is not { IsFullScreen: true };
        MinButton.IsVisible = extended;
        MaxButton.IsVisible = extended;
        CloseButton.IsVisible = extended;
    }

    private void ToggleMaximize()
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Windows risponde alle richieste dello XAML mentre lo XAML si sta ancora caricando, prima che esistano i controlli con un
        // nome: qui dentro nessuno di loro c'e' ancora, e l'app non partiva. Che cosa ha risposto lo legge OnOpened.
        if (RootGrid is null) return;

        // Il risultato dell'estensione non e' definitivo a Opened: la piattaforma puo' riportarlo (o
        // cambiarlo) dopo, e i pulsanti di didascalia devono seguirlo.
        if (change.Property == IsExtendedIntoWindowDecorationsProperty)
            ApplyChrome(change.GetNewValue<bool>());

        // Una finestra massimizzata con chrome nostro puo' sfondare l'area di lavoro del bordo di
        // ridimensionamento invisibile. WPF compensava con un margine 7 scritto a mano; qui il
        // numero lo dice la piattaforma, e lo puo' cambiare anche senza che cambi lo stato.
        if (change.Property == WindowStateProperty || change.Property == OffScreenMarginProperty)
            RootGrid.Margin = WindowState == WindowState.Maximized ? OffScreenMargin : default;

        if (change.Property != WindowStateProperty) return;
        if (_viewModel is { IsFullScreen: true }) _fullScreenLost.Start();
        var maximized = WindowState == WindowState.Maximized;
        MaxIcon.Data = GlyphFor(WindowState);
        MaxButton.SetValue(AutomationProperties.NameProperty,
            maximized ? Presentation.Resources.Strings.Window_Restore : Presentation.Resources.Strings.Window_Maximize);
    }

    private void OnEscape(object? sender, KeyEventArgs e)
    {
        if (_viewModel is null || e.Key != Key.Escape) return;

        // Fuori dalla Home le sue scelte e le sue schede non si vedono: Esc non ci mette mano, e non butta via il modulo di un grafico.
        if (!_viewModel.IsHomeWorkspace) return;
        var screen = _viewModel.Workspace.ActiveSubjectTab?.Screen;

        // Mentre si scrive, in una casella o nel diario dentro la sua colonna, un Esc di troppo non chiude quello che si ha davanti.
        // Nella pagina del diario invece Esc riporta alla misura di prima, col testo e il cursore al loro posto.
        if (e.Source is TextBox) return;
        if (screen is { DiarySize: DiarySize.Column } && (e.Source as Visual)?.FindAncestorOfType<DiaryEditor>() is { IsReadOnly: false }) return;

        // Una selezione multipla si annulla prima di ogni gestione di colonna.
        if (_viewModel.Home.HasMultiSelection) _viewModel.Home.ClearSelection();
        else if (screen is null) return;
        // Il visore delle foto della colonna Note si chiude per primo: non è una colonna, e sotto c'è la colonna Note.
        else if (screen.ShowNote && screen.Notes.IsLightboxOpen) screen.Notes.CloseLightboxCommand.Execute(null);
        else screen.StepBack();
        e.Handled = true;
    }

    private void OnWindowKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (_viewModel is null) return;

        // Ctrl+1/2/3 scelgono una sotto-scheda della Home (via le KeyBindings dello XAML) E riportano all'elenco, anche se
        // l'aveva coperto o chiuso qualcosa. Si lascia e.Handled a false, cosi' la KeyBinding scatta comunque.
        if ((e.KeyModifiers & KeyModifiers.Control) != KeyModifiers.Control) return;
        if (e.Key is Key.D1 or Key.D2 or Key.D3 or Key.NumPad1 or Key.NumPad2 or Key.NumPad3)
            _viewModel.ShowListCommand.Execute(null);

        // Ctrl+F cerca fra le abitudini da ogni punto della Home, e se l'elenco è chiuso lo riporta. Non dalla pagina del diario:
        // porterebbe via quella che si sta scrivendo.
        if (e is { Key: Key.F, KeyModifiers: KeyModifiers.Control } && _viewModel.IsHomeWorkspace
            && _viewModel.Workspace.ActiveSubjectTab?.Screen.DiarySize is null or DiarySize.Column)
        {
            if (!Home.IsVisible) _viewModel.ShowListCommand.Execute(null);
            Home.OpenSearch();
            e.Handled = true;
        }
    }

    private async void OnSidebarSplitterDragCompleted(object? sender, VectorEventArgs e)
    {
        try
        {
            // Si legge la larghezza RESA: il drag ha scritto un valore locale sulla colonna e il
            // ViewModel non lo sa. Poi si ri-applica ResolveColumns, cosi' lo stato del ViewModel
            // torna a essere l'unica sorgente di verita' (senza, la panoramica non ri-espande piu'
            // la Home — e' la stessa regressione che in WPF costava il ri-aggancio dei binding).
            _viewModel.Workspace.SidebarWidth = Math.Clamp(SidebarColumn.ActualWidth, 0, 460);
            ApplyColumns();
            await _viewModel.Workspace.SaveStateAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Diagnostics.CrashLogger.Log("MainWindow.OnSidebarSplitterDragCompleted", ex);
        }
    }
}
