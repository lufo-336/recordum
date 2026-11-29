using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Diagnostics;
using Recordum.UI.Views;
using Recordum.UI.Views.Timer;

namespace Recordum.UI.Phone;

/// <summary>Cornice principale del telefono: barra in basso a quattro voci (<see cref="Tabs"/>),
/// barra del timer sopra le voci e gestione della pila di navigazione e del tasto Indietro.</summary>
public sealed partial class PhoneShell : UserControl, IDisposable
{
    private readonly MainWindowViewModel _main;
    private readonly ISubjectScreenFactory _screens;
    private readonly List<PhoneHabitPage> _pushedPages = [];
    // Il TopLevel va tenuto da parte: allo stacco GetTopLevel(this) può essere già null.
    private TopLevel? _top;
    private bool _disposed;

    public TabbedPage Tabs { get; }
    public NavigationPage Today { get; }
    public NavigationPage Search { get; }
    public NavigationPage Statistics { get; }
    public NavigationPage Settings { get; }

    public PhoneShell(MainWindowViewModel main, ISubjectScreenFactory screens)
    {
        ArgumentNullException.ThrowIfNull(main);
        ArgumentNullException.ThrowIfNull(screens);
        _main = main;
        _screens = screens;

        InitializeComponent();
        DataContext = main;

        var homeView = new HomeView { DataContext = main.Home };
        var timerBar = new TimerStatusBarView { DataContext = main.TimerStatusBar };
        Grid.SetRow(homeView, 0);
        Grid.SetRow(timerBar, 1);

        var todayRoot = new ContentPage
        {
            Content = new Grid
            {
                RowDefinitions = new RowDefinitions("*,Auto"),
                Children = { homeView, timerBar },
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

        // Popped arriva anche per ogni pagina tolta da PopToRoot; PageRemoved per RemovePage.
        Today.Popped += (_, e) => Release(e.Page);
        Today.PageRemoved += (_, e) => Release(e.Page);

        main.Home.HabitActivationRequested += OnHabitActivationRequested;
    }

    public async Task PushHabitAsync(Guid habitNodeId, string title, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (_disposed) return;

        if (!ReferenceEquals(Tabs.SelectedPage, Today))
            Tabs.SelectedIndex = 0;

        var subject = _screens.Create();
        var page = new PhoneHabitPage(subject, title);
        _pushedPages.Add(page);

        await Today.PushAsync(page).ConfigureAwait(true);
        await subject.Screen.LoadAsync(habitNodeId).ConfigureAwait(true);
        if (day != default && subject.Screen.SelectedDay != day)
            await subject.Screen.SelectDayAsync(day).ConfigureAwait(true);
    }

    public bool HandleBack()
    {
        // Task 6: foglio aperto -> chiudilo
        if (Tabs.SelectedPage is NavigationPage nav && nav.StackDepth > 1)
        {
            _ = PopAndLogAsync(nav);
            return true;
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

    private async void OnHabitActivationRequested(object? sender, Guid id)
    {
        try
        {
            var row = _main.Home.Rows.FirstOrDefault(r => r.HabitNodeId == id);
            if (row is null) return;
            await PushHabitAsync(id, row.Name, _main.Home.SelectedDay).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.HabitActivation", ex);
        }
    }

    private void Release(Page? page)
    {
        if (page is PhoneHabitPage habit && _pushedPages.Remove(habit)) habit.Dispose();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_disposed) return;
        if (_top is not null) _top.BackRequested -= OnBackRequested;
        _top = TopLevel.GetTopLevel(this);
        if (_top is not null) _top.BackRequested += OnBackRequested;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_top is not null)
        {
            _top.BackRequested -= OnBackRequested;
            _top = null;
        }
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
        _main.Home.HabitActivationRequested -= OnHabitActivationRequested;
        if (_top is not null)
        {
            _top.BackRequested -= OnBackRequested;
            _top = null;
        }
        foreach (var page in _pushedPages)
            page.Dispose();
        _pushedPages.Clear();
        foreach (var page in Today.NavigationStack.OfType<PhoneHabitPage>())
            page.Dispose();
    }
}
