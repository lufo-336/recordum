using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Interactivity;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Diagnostics;
using Recordum.UI.Views;
using Recordum.UI.Views.Timer;

namespace Recordum.UI.Phone;

/// <summary>Cornice principale del telefono: barra in basso a quattro voci (<see cref="Tabs"/>),
/// barra del timer sopra le voci e gestione della pila di navigazione e del tasto Indietro.</summary>
public sealed partial class PhoneShell : UserControl, IDisposable
{
    private readonly HomeViewModel _home;
    private readonly ISubjectScreenFactory _screens;
    private readonly List<PhoneHabitPage> _pushedPages = [];
    private readonly HomeView _homeView;
    private readonly TimerStatusBarView _timerBar;
    // Il TopLevel va tenuto da parte: allo stacco GetTopLevel(this) può essere già null.
    private TopLevel? _top;
    private IInputPane? _inputPane;
    private bool _disposed;

    public TabbedPage Tabs { get; }
    public NavigationPage Today { get; }
    public NavigationPage Search { get; }
    public NavigationPage Statistics { get; }
    public NavigationPage Settings { get; }

    /// <summary>La cornice prende la Home e la barra del timer, non <c>MainWindowViewModel</c>: quello apre e ripristina
    /// le schede del computer (<c>Workspace</c>), che sul telefono resterebbero nascoste e mai liberate.</summary>
    public PhoneShell(HomeViewModel home, TimerStatusBarViewModel timer, ISubjectScreenFactory screens)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(timer);
        ArgumentNullException.ThrowIfNull(screens);
        _home = home;
        _screens = screens;

        InitializeComponent();
        DataContext = home;

        _homeView = new HomeView { DataContext = home };
        _timerBar = new TimerStatusBarView { DataContext = timer };
        Grid.SetRow(_homeView, 0);
        Grid.SetRow(_timerBar, 1);

        var todayRoot = new ContentPage
        {
            Content = new Grid
            {
                RowDefinitions = new RowDefinitions("*,Auto"),
                Children = { _homeView, _timerBar },
            },
        };
        NavigationPage.SetHasNavigationBar(todayRoot, false);

        Today = new NavigationPage
        {
            Header = Strings.Phone_Tab_Today,
            Content = todayRoot,
        };
        Search = new NavigationPage
        {
            Header = Strings.Phone_Tab_Search,
            Content = new ComingSoonPage(Strings.Phone_Tab_Search, Strings.Phone_Search_ComingSoon),
        };
        Statistics = new NavigationPage
        {
            Header = Strings.Phone_Tab_Statistics,
            Content = new ComingSoonPage(Strings.Phone_Tab_Statistics, Strings.Phone_Statistics_ComingSoon),
        };
        Settings = new NavigationPage
        {
            Header = Strings.Phone_Tab_Settings,
            Content = new ComingSoonPage(Strings.Phone_Tab_Settings, null),
        };

        Tabs = new TabbedPage
        {
            TabPlacement = TabPlacement.Bottom,
            Pages = new System.Collections.ObjectModel.ObservableCollection<Page> { Today, Search, Statistics, Settings },
        };
        Tabs.SelectedIndex = 0;
        NavigationHost.Page = Tabs;

        // Popped per ogni pagina tolta (anche da PopToPage); PageRemoved per RemovePage; PoppedToRoot riallinea.
        Today.Popped += (_, e) => Release(e.Page);
        Today.PageRemoved += (_, e) => Release(e.Page);
        Today.PoppedToRoot += (_, _) => ReleaseMissing();

        home.PropertyChanged += OnHomePropertyChanged;
        home.SelectedRowClicked += OnRowOpened;
        home.HabitActivationRequested += OnRowOpened;
    }

    // Sul telefono toccare una riga la apre (prima volta: cambia SelectedRow; riga già scelta: SelectedRowClicked).
    // Quando la Home rimette da sola la selezione dopo un ricaricamento non è l'utente: non si apre niente.
    private void OnHomePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(HomeViewModel.SelectedRow) || _home.IsRestoringSelection) return;
        if (_home.SelectedRow is { } row) OnRowOpened(this, row.HabitNodeId);
    }

    private async void OnRowOpened(object? sender, Guid id)
    {
        try
        {
            var row = _home.Rows.FirstOrDefault(r => r.HabitNodeId == id);
            if (row is null) return;
            // Letto prima di ogni await: vale solo mentre la Home alza l'evento (registrazione rapida che chiede il valore).
            var recording = _home.RecordRequestedFor == id;
            var page = await PushHabitAsync(id, row.Name, row.RecordDay ?? _home.SelectedDay).ConfigureAwait(true);
            if (recording && page?.Subject.Screen.QuickAdd is AbstinenceQuickAddViewModel abstinence)
                abstinence.RequestLapsePrompt();
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.OpenRow", ex);
        }
    }

    /// <summary>Spinge la pagina dell'abitudine su Oggi e la carica sul giorno dato; null se nel frattempo la pagina è
    /// stata tolta (indietro durante il caricamento) o la cornice buttata (activity ricreata).</summary>
    public async Task<PhoneHabitPage?> PushHabitAsync(Guid habitNodeId, string title, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (_disposed) return null;
        // Un secondo tocco mentre la stessa pagina è già in cima non ne spinge un'altra.
        if (Today.CurrentPage is PhoneHabitPage current && current.HabitNodeId == habitNodeId) return null;

        if (!ReferenceEquals(Tabs.SelectedPage, Today))
            Tabs.SelectedIndex = 0;

        var subject = _screens.Create();
        var page = new PhoneHabitPage(subject, title, habitNodeId);
        _pushedPages.Add(page);
        try
        {
            await Today.PushAsync(page).ConfigureAwait(true);
            if (!IsAlive(page)) return null;
            await subject.Screen.LoadAsync(habitNodeId).ConfigureAwait(true);
            if (!IsAlive(page)) return null;
            if (subject.Screen.SelectedDay != day)
                await subject.Screen.SelectDayAsync(day).ConfigureAwait(true);
            return IsAlive(page) ? page : null;
        }
        catch
        {
            if (_pushedPages.Remove(page)) page.Dispose();
            throw;
        }
    }

    private bool IsAlive(PhoneHabitPage page) => !_disposed && _pushedPages.Contains(page);

    public bool HandleBack()
    {
        // Task 6: foglio aperto -> chiudilo
        if (Tabs.SelectedPage is NavigationPage nav)
        {
            // Mentre una pagina entra o esce l'indietro si assorbe: niente Pop concorrenti, niente MoveTaskToBack a metà.
            if (nav.IsNavigating) return true;
            if (nav.StackDepth > 1)
            {
                _ = PopAndLogAsync(nav);
                return true;
            }
        }
        if (!ReferenceEquals(Tabs.SelectedPage, Today))
        {
            Tabs.SelectedIndex = 0;
            return true;
        }
        return false;
    }

    private static async Task PopAndLogAsync(NavigationPage nav)
    {
        try
        {
            await nav.PopAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // fire-and-forget dal tasto Indietro: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.Pop", ex);
        }
    }

    private void Release(Page? page)
    {
        if (page is PhoneHabitPage habit && _pushedPages.Remove(habit)) habit.Dispose();
    }

    private void ReleaseMissing()
    {
        foreach (var page in _pushedPages.Where(p => !Today.NavigationStack.Contains(p)).ToList())
            Release(page);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_disposed) return;
        DetachTopLevel();
        _top = TopLevel.GetTopLevel(this);
        if (_top is null) return;
        _top.BackRequested += OnBackRequested;
        _inputPane = _top.InputPane;
        if (_inputPane is not null) _inputPane.StateChanged += OnInputPaneStateChanged;
    }

    private void DetachTopLevel()
    {
        if (_top is not null) _top.BackRequested -= OnBackRequested;
        if (_inputPane is not null) _inputPane.StateChanged -= OnInputPaneStateChanged;
        _top = null;
        _inputPane = null;
    }

    // Sonda 1, regola 3: con targetSdk 36 AdjustResize non ridimensiona più la vista, la cornice si alza da sola sopra
    // la tastiera. Task 6: con un foglio aperto il margine lo mette il foglio, non la cornice.
    private void OnInputPaneStateChanged(object? sender, InputPaneStateEventArgs e) =>
        Margin = new Thickness(0, 0, 0, KeyboardInset(Bounds.Height, e.NewState, e.EndRect));

    /// <summary>Quanto della vista copre la tastiera: altezza − cima della tastiera quando è aperta, altrimenti 0.</summary>
    public static double KeyboardInset(double viewHeight, InputPaneState state, Rect occluded) =>
        state == InputPaneState.Open && occluded.Height > 0 ? Math.Max(0, viewHeight - occluded.Y) : 0;

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DetachTopLevel();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        if (HandleBack()) e.Handled = true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _home.PropertyChanged -= OnHomePropertyChanged;
        _home.SelectedRowClicked -= OnRowOpened;
        _home.HabitActivationRequested -= OnRowOpened;
        // HomeView si abbona alla Home quando riceve il DataContext: senza, la cornice vecchia resta viva quanto la Home.
        _homeView.DataContext = null;
        _timerBar.DataContext = null;
        DetachTopLevel();
        foreach (var page in _pushedPages)
            page.Dispose();
        _pushedPages.Clear();
        foreach (var page in Today.NavigationStack.OfType<PhoneHabitPage>())
            page.Dispose();
    }
}
