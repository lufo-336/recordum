using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Enums;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Controls;
using Recordum.UI.Diagnostics;
using Recordum.UI.Views;
using Recordum.UI.Views.Settings;
using Recordum.UI.Views.Timer;

namespace Recordum.UI.Phone;

/// <summary>Cornice principale del telefono: barra in basso a quattro voci (<see cref="Tabs"/>),
/// barra del timer sopra le voci e gestione della pila di navigazione e del tasto Indietro.</summary>
public sealed partial class PhoneShell : UserControl, IDisposable
{
    private readonly HomeViewModel _home;
    private readonly ISubjectScreenFactory _screens;
    private readonly IServiceScopeFactory? _scopes;
    private readonly List<PhoneHabitPage> _pushedPages = [];
    private readonly List<PhoneDiaryPage> _pushedDiaryPages = [];
    private readonly List<PhoneNotePage> _pushedNotePages = [];
    private readonly List<Page> _pushedCreationPages = [];
    private readonly List<PhoneSettingsCategoryPage> _pushedSettingsPages = [];
    private readonly List<Page> _pushedBackupPages = [];
    private readonly List<(Page Page, SecurityChoiceList List, EventHandler Handler)> _pushedChoicePages = [];
    private readonly List<TaskCompletionSource> _todayIdleWaiters = [];
    private readonly List<TaskCompletionSource> _settingsIdleWaiters = [];
    private readonly HomeView _homeView;
    private readonly TimerStatusBarView _timerBar;
    private readonly TimerStatusBarViewModel _timer;
    private readonly UndoToastViewModel? _undo;

    /// <summary>La barra "Annulla" della cornice (null senza): i fogli ne mostrano una copia sopra la loro velatura.</summary>
    public UndoToastViewModel? Undo => _undo;
    private readonly PhoneUndoToast? _undoToast;
    private readonly PhoneSettingsPage? _settingsRoot;
    // Il TopLevel va tenuto da parte: allo stacco GetTopLevel(this) può essere già null.
    private TopLevel? _top;
    private readonly KeyboardInsetTracker _keyboardTracker;
    private Border? _sizedTabStrip;
    private bool _disposed;

    public TabbedPage Tabs { get; }
    public NavigationPage Today { get; }
    public NavigationPage Search { get; }
    public NavigationPage Statistics { get; }
    public NavigationPage Settings { get; }
    public SheetHost Sheet => SheetLayer;

    /// <summary>La cornice prende la Home e la barra del timer, non <c>MainWindowViewModel</c>: quello apre e ripristina
    /// le schede del computer (<c>Workspace</c>), che sul telefono resterebbero nascoste e mai liberate.</summary>
    public PhoneShell(HomeViewModel home, TimerStatusBarViewModel timer, ISubjectScreenFactory screens,
        IServiceScopeFactory? scopes = null, UndoToastViewModel? undo = null)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(timer);
        ArgumentNullException.ThrowIfNull(screens);
        _home = home;
        _timer = timer;
        _screens = screens;
        _scopes = scopes;
        _undo = undo;

        InitializeComponent();
        // Righe e comandi della Home da dito (spec §9.4, Task 12): la proprietà scende fino alle righe.
        Controls.HomeRowsMetrics.SetTouch(this, true);
        DataContext = home;

        _homeView = new HomeView { DataContext = home };
        _timerBar = new TimerStatusBarView { DataContext = timer };
        var todayGrid = new Grid();
        if (undo is not null)
        {
            _undoToast = new PhoneUndoToast { DataContext = undo };
            todayGrid.RowDefinitions = new RowDefinitions("*,Auto,Auto");
            Grid.SetRow(_homeView, 0);
            Grid.SetRow(_undoToast, 1);
            Grid.SetRow(_timerBar, 2);
            todayGrid.Children.Add(_homeView);
            todayGrid.Children.Add(_undoToast);
            todayGrid.Children.Add(_timerBar);
        }
        else
        {
            todayGrid.RowDefinitions = new RowDefinitions("*,Auto");
            Grid.SetRow(_homeView, 0);
            Grid.SetRow(_timerBar, 1);
            todayGrid.Children.Add(_homeView);
            todayGrid.Children.Add(_timerBar);
        }

        var todayRoot = new ContentPage
        {
            Content = todayGrid,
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
        if (scopes is not null)
        {
            _settingsRoot = new PhoneSettingsPage(scopes);
            _settingsRoot.CategoryRequested += OnSettingsCategoryRequested;
        }
        Settings = new NavigationPage
        {
            Header = Strings.Phone_Tab_Settings,
            Content = (Page?)_settingsRoot ?? new ComingSoonPage(Strings.Phone_Tab_Settings, null),
        };

        Tabs = new PhoneTabs
        {
            TabPlacement = TabPlacement.Bottom,
            Pages = new System.Collections.ObjectModel.ObservableCollection<Page> { Today, Search, Statistics, Settings },
        };
        Tabs.SelectedIndex = 0;
        Tabs.PropertyChanged += OnTabsPropertyChanged;
        NavigationHost.Page = Tabs;
        SheetLayer.PropertyChanged += OnSheetVisibilityChanged;
        // Sonda 1, regola 3: con targetSdk 36 AdjustResize non ridimensiona più la vista, la cornice si alza da sola
        // sopra la tastiera; con un foglio aperto il margine lo mette il foglio, quindi quello della cornice resta 0.
        // Il margine va sulle pagine, non sulla cornice: la cornice (e il foglio sopra) restano a tutta vista, e
        // l'altezza si legge dalla finestra, nelle stesse coordinate di OccludedRect (review Argon del Task 6).
        // TEL5-14: le pagine (TabbedPage compresa) mettono già il bordo sicuro in basso; la cornice sale solo per la
        // parte di tastiera oltre quel bordo, altrimenti sopra la tastiera resta una fascia vuota alta quanto il bordo.
        _keyboardTracker = new KeyboardInsetTracker(this, (inset, safe) =>
        {
            var margin = Sheet.IsOpen ? default : KeyboardInsetTracker.PageHostMargin(inset, safe);
            if (NavigationHost.Margin != margin) NavigationHost.Margin = margin;
            _keyboardOpen = inset > 0;
            UpdateTabStrip();
        });
        Tabs.TemplateApplied += (_, _) => Dispatcher.UIThread.Post(UpdateTabStrip, DispatcherPriority.Loaded);

        // Popped per ogni pagina tolta (anche da PopToPage); PageRemoved per RemovePage; PoppedToRoot riallinea.
        Today.PropertyChanged += OnTodayPropertyChanged;
        Today.Popped += (_, e) => Release(e.Page);
        Today.PageRemoved += (_, e) => Release(e.Page);
        Today.PoppedToRoot += (_, _) => ReleaseMissing();

        Settings.PropertyChanged += OnSettingsPropertyChanged;
        Settings.Popped += (_, e) => ReleaseSettings(e.Page);
        Settings.PageRemoved += (_, e) => ReleaseSettings(e.Page);
        Settings.PoppedToRoot += (_, _) => ReleaseMissingSettings();

        home.PropertyChanged += OnHomePropertyChanged;
        home.SelectedRowClicked += OnRowOpened;
        home.HabitActivationRequested += OnRowOpened;
        home.GroupCreated += OnGroupCreated;
        if (undo is not null)
        {
            home.UndoableActionExecuted += OnUndoableActionExecuted;
            timer.SessionStopped += OnSessionStopped;
        }
    }

    private void OnUndoableActionExecuted(object? sender, UndoableActionEventArgs e) =>
        _undo?.Show(e.HabitName, e.Result);

    private void OnSessionStopped(object? sender, SessionStoppedEventArgs e) =>
        _undo?.ShowStopped(e);

    // Sul telefono toccare una riga la apre (prima volta: cambia SelectedRow; riga già scelta: SelectedRowClicked).
    // Quando la Home rimette da sola la selezione dopo un ricaricamento non è l'utente; e una selezione che cambia
    // mentre la Home non è a schermo (frecce, selezione multipla ridotta a una riga) non apre niente.
    private void OnHomePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(HomeViewModel.SelectedRow) || _home.IsRestoringSelection)
            return;

        if (_home.OpenNewHabitCommand.IsRunning)
        {
            if (_home.SelectedRow is { IsGroup: true } group)
            {
                if (HomeIsOnScreen)
                {
                    _configureOnOpen = group.HabitNodeId;
                    OnRowOpened(this, group.HabitNodeId);
                }
                _home.SelectedRow = null;
            }
            return;
        }

        if (!HomeIsOnScreen) return;
        if (_home.SelectedRow is { } row) OnRowOpened(this, row.HabitNodeId);
    }

    private bool HomeIsOnScreen =>
        ReferenceEquals(Tabs.SelectedPage, Today) && Today.StackDepth == 1 && !Today.IsNavigating;

    // Un gruppo nuovo si apre su Configura, come sul computer (decisione 7 di F2b): è lì che si rinomina. GroupCreated
    // arriva subito dopo il SelectedRow che ha avviato l'apertura: OnRowOpened lo legge a spinta finita.
    private void OnGroupCreated(object? sender, Guid id) => _configureOnOpen = id;

    private async void OnNewHabitInGroupRequested(object? sender, Guid groupId)
    {
        try { await _home.OpenNewHabitInAsync(groupId).ConfigureAwait(true); }
#pragma warning disable CA1031 // un gestore di evento che lancia chiuderebbe l'app
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.NewHabitInGroup", ex);
        }
    }

    private Guid? _configureOnOpen;
    private readonly PhoneSheetCoordinator _sheets = new();

    private async void OnRowOpened(object? sender, Guid id)
    {
        try
        {
            if (_home.Rows.FirstOrDefault(r => r.HabitNodeId == id) is not { CanOpen: true } row) return;
            // Letto prima di ogni await: vale solo mentre la Home alza l'evento (registrazione rapida che chiede il valore).
            var recording = _home.RecordRequestedFor == id;
            // Onda 5, Task 3–6: un contatore, uno Stato, un'astinenza in corso o un diario Nota veloce che chiede di registrare
            // apre il suo foglio sopra la Home (valore, serie, Stato, ricaduta, nota veloce), senza spingere la pagina
            // dell'abitudine. Un caso senza foglio suo (sessione su un altro giorno, Stato senza scaglioni, diario con gesto
            // Diario) apre la pagina come prima.
            if (recording && row.HabitType is HabitType.Counter or HabitType.State or HabitType.Resistance or HabitType.Journal
                && await _sheets.OpenForHomeRowAsync(this, _screens, id, row.RecordDay).ConfigureAwait(true) is not null)
                return;
            if (recording && row.HabitType == HabitType.Journal)
            {
                await PushDiaryAsync(id, row.RecordDay).ConfigureAwait(true);
                return;
            }
            // Come sul computer (MainWindowViewModel.LandOnHomeDayAsync): un gruppo resta su oggi; un'abitudine va sul
            // giorno della Home solo se la Home è su un altro giorno (RecordDay), altrimenti sul proprio oggi, che col
            // suo reset può essere diverso da quello dell'app.
            var page = await PushHabitAsync(id, row.Name, row.IsGroup ? null : row.RecordDay).ConfigureAwait(true);
            if (page is null) return;
            if (_configureOnOpen == id)
            {
                _configureOnOpen = null;
                await page.Subject.Screen.OpenConfiguraForSubjectAsync().ConfigureAwait(true);
            }
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.OpenRow", ex);
        }
    }

    /// <summary>Spinge la pagina dell'abitudine su Oggi e la carica; con <paramref name="day"/> la porta su quel giorno.
    /// Se la stessa abitudine è già in cima la riusa. Null se una navigazione è in corso, o se nel frattempo la pagina è
    /// stata tolta (indietro durante il caricamento) o la cornice buttata (activity ricreata).</summary>
    public async Task<PhoneHabitPage?> PushHabitAsync(Guid habitNodeId, string title, DateOnly? day)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (_disposed) return null;

        if (!ReferenceEquals(Tabs.SelectedPage, Today))
            Tabs.SelectedIndex = 0;
        // Due tocchi rapidi su righe diverse: la seconda spinta non parte mentre la prima anima.
        if (Today.IsNavigating) return null;

        if (Today.CurrentPage is PhoneHabitPage current && current.HabitNodeId == habitNodeId)
        {
            if (day is { } d && current.Subject.Screen.SelectedDay != d)
                await current.Subject.Screen.SelectDayAsync(d).ConfigureAwait(true);
            return IsAlive(current) ? current : null;
        }

        var subject = _screens.Create();
        var page = new PhoneHabitPage(subject, title, habitNodeId);
        page.ChildSelected += OnRowOpened;
        page.NewHabitRequested += OnNewHabitInGroupRequested;
        page.DiaryRequested += OnHabitDiaryRequested;
        page.NoteRequested += OnHabitNoteRequested;
        _pushedPages.Add(page);
        try
        {
            await Today.PushAsync(page).ConfigureAwait(true);
            if (!IsAlive(page)) return null;
            await subject.Screen.LoadAsync(habitNodeId).ConfigureAwait(true);
            if (!IsAlive(page)) return null;
            if (day is { } d && subject.Screen.SelectedDay != d)
                await subject.Screen.SelectDayAsync(d).ConfigureAwait(true);
            return IsAlive(page) ? page : null;
        }
        catch
        {
            if (_pushedPages.Remove(page)) page.Dispose();
            throw;
        }
    }

    /// <summary>Apre l'abitudine per chi arriva da fuori, dalla notifica di un timer: se una pagina si sta ancora muovendo aspetta, perché quel tocco non
    /// si può ripetere, e chiude un eventuale foglio rimasto aperto davanti.</summary>
    public async Task<bool> OpenHabitAsync(Guid habitNodeId, string title)
    {
        await WaitForTodayIdleAsync().ConfigureAwait(true);
        if (_disposed) return false;
        if (Sheet.IsOpen) Sheet.CloseAll(null);
        return await PushHabitAsync(habitNodeId, title, day: null).ConfigureAwait(true) is not null;
    }

    private bool IsAlive(PhoneHabitPage page) => !_disposed && _pushedPages.Contains(page);

    private bool IsDiaryAlive(PhoneDiaryPage page) => !_disposed && _pushedDiaryPages.Contains(page);

    private bool IsNoteAlive(PhoneNotePage page) => !_disposed && _pushedNotePages.Contains(page);

    private async void OnHabitNoteRequested(object? sender, EventArgs e)
    {
        try
        {
            if (sender is not PhoneHabitPage page || !IsAlive(page)) return;
            await PushNoteAsync(page.Subject).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.OpenNote", ex);
        }
    }

    /// <summary>Spinge la nota a tutto schermo su Oggi (TEL5-16), riusando il <c>NotesViewModel</c> già caricato della
    /// pagina abitudine: nessuno scope nuovo.</summary>
    public async Task<PhoneNotePage?> PushNoteAsync(SubjectScreen subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        if (_disposed) return null;
        if (!ReferenceEquals(Tabs.SelectedPage, Today)) Tabs.SelectedIndex = 0;
        if (Today.IsNavigating) return null;
        if (Today.CurrentPage is PhoneNotePage current) return current;

        var page = new PhoneNotePage(subject.Screen.Notes, subject.Screen.Name);
        page.CloseRequested += OnNoteCloseRequested;
        _pushedNotePages.Add(page);
        try
        {
            await Today.PushAsync(page).ConfigureAwait(true);
            return IsNoteAlive(page) ? page : null;
        }
        catch
        {
            if (_pushedNotePages.Remove(page))
            {
                page.CloseRequested -= OnNoteCloseRequested;
                page.Dispose();
            }
            throw;
        }
    }

    private void OnNoteCloseRequested(object? sender, EventArgs e)
    {
        if (sender is PhoneNotePage note)
            _ = CloseNoteAndLogAsync(note);
    }

    private async Task CloseNoteAndLogAsync(PhoneNotePage note)
    {
        try
        {
            if (_disposed || !IsNoteAlive(note)) return;
            await note.PrepareCloseAsync().ConfigureAwait(true);
            await WaitForTodayIdleAsync().ConfigureAwait(true);
            if (_disposed || !IsNoteAlive(note)) return;
            if (ReferenceEquals(Today.CurrentPage, note))
                await Today.PopAsync().ConfigureAwait(true);
            else if (Today.NavigationStack.Contains(note))
                Today.RemovePage(note);
            Release(note);
        }
#pragma warning disable CA1031 // chiusura asincrona dal tasto Indietro o ←: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.CloseNote", ex);
        }
    }

    /// <summary>Salva eventuali modifiche delle note aperte senza chiuderle (pausa dell'app).</summary>
    public async Task FlushOpenNoteAsync()
    {
        if (_disposed || _pushedNotePages.Count == 0) return;
        foreach (var page in _pushedNotePages.ToArray())
        {
            if (_disposed || !_pushedNotePages.Contains(page)) continue;
            try
            {
                await page.FlushAsync().ConfigureAwait(true);
            }
#pragma warning disable CA1031 // pausa dell'app: un guasto nel salvataggio si registra senza interrompere
            catch (Exception ex)
#pragma warning restore CA1031
            {
                CrashLogger.Log("PhoneShell.FlushNote", ex);
            }
        }
    }

    private async void OnHabitDiaryRequested(object? sender, JournalEntryRowViewModel? entry)
    {
        try
        {
            if (sender is not PhoneHabitPage page || !IsAlive(page)) return;
            await PushDiaryAsync(page.Subject, entry).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.OpenDiary", ex);
        }
    }

    /// <summary>Spinge la pagina del diario a tutto schermo su Oggi (gesto Diario dalla Home).</summary>
    public async Task<PhoneDiaryPage?> PushDiaryAsync(Guid habitNodeId, DateOnly? day)
    {
        if (_disposed) return null;
        if (!ReferenceEquals(Tabs.SelectedPage, Today)) Tabs.SelectedIndex = 0;
        if (Today.IsNavigating) return null;
        if (Today.CurrentPage is PhoneDiaryPage current) return current;

        var subject = _screens.Create();
        var page = new PhoneDiaryPage(subject, ownsScreen: true);
        page.CloseRequested += OnDiaryCloseRequested;
        _pushedDiaryPages.Add(page);
        try
        {
            await Today.PushAsync(page).ConfigureAwait(true);
            if (!IsDiaryAlive(page)) return null;
            await subject.Screen.LoadAsync(habitNodeId).ConfigureAwait(true);
            if (!IsDiaryAlive(page)) return null;
            if (day is { } d && subject.Screen.SelectedDay != d)
                await subject.Screen.SelectDayAsync(d).ConfigureAwait(true);
            return IsDiaryAlive(page) ? page : null;
        }
        catch
        {
            if (_pushedDiaryPages.Remove(page))
            {
                page.CloseRequested -= OnDiaryCloseRequested;
                page.Dispose();
            }
            throw;
        }
    }

    /// <summary>Spinge la pagina del diario riusando lo schermo già carico della pagina abitudine ("Scrivi" o "Modifica").</summary>
    public async Task<PhoneDiaryPage?> PushDiaryAsync(SubjectScreen subject, JournalEntryRowViewModel? entryToEdit = null)
    {
        ArgumentNullException.ThrowIfNull(subject);
        if (_disposed) return null;
        if (!ReferenceEquals(Tabs.SelectedPage, Today)) Tabs.SelectedIndex = 0;
        if (Today.IsNavigating) return null;
        if (Today.CurrentPage is PhoneDiaryPage current) return current;

        if (entryToEdit is not null && subject.Screen.JournalQuickEntry is { } composer)
        {
            await composer.BeginEditCommand.ExecuteAsync(entryToEdit).ConfigureAwait(true);
            if (!ReferenceEquals(composer.EditingEntry, entryToEdit)) return null;
        }

        var page = new PhoneDiaryPage(subject, ownsScreen: false);
        page.CloseRequested += OnDiaryCloseRequested;
        _pushedDiaryPages.Add(page);
        try
        {
            await Today.PushAsync(page).ConfigureAwait(true);
            return IsDiaryAlive(page) ? page : null;
        }
        catch
        {
            if (_pushedDiaryPages.Remove(page))
            {
                page.CloseRequested -= OnDiaryCloseRequested;
                page.Dispose();
            }
            throw;
        }
    }

    private void OnDiaryCloseRequested(object? sender, EventArgs e)
    {
        if (sender is PhoneDiaryPage diary)
            _ = CloseDiaryAndLogAsync(diary);
    }

    private async Task CloseDiaryAndLogAsync(PhoneDiaryPage diary)
    {
        try
        {
            if (_disposed || !IsDiaryAlive(diary)) return;
            if (!await diary.RequestCloseAsync().ConfigureAwait(true)) return;
            await WaitForTodayIdleAsync().ConfigureAwait(true);
            if (_disposed || !IsDiaryAlive(diary)) return;
            if (ReferenceEquals(Today.CurrentPage, diary))
                await Today.PopAsync().ConfigureAwait(true);
            else if (Today.NavigationStack.Contains(diary))
                Today.RemovePage(diary);
            Release(diary);
        }
#pragma warning disable CA1031 // chiusura asincrona dal tasto Indietro o ✕: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.CloseDiary", ex);
        }
    }

    /// <summary>Spinge il selettore dei modelli su Oggi e attende la scelta; se chiede il creatore ("Da zero" o
    /// "Personalizza…") sostituisce la pagina del selettore col creatore e ne restituisce l'esito.</summary>
    public async Task<Guid?> PickTemplateAsync(Guid? parentId, CancellationToken ct)
    {
        if (_disposed || _scopes is null || ct.IsCancellationRequested || _pushedCreationPages.Count > 0) return null;

        if (!ReferenceEquals(Tabs.SelectedPage, Today))
            Tabs.SelectedIndex = 0;
        if (Today.IsNavigating) return null;

        var picker = new PhoneTemplatePickerPage(_scopes, parentId);
        _pushedCreationPages.Add(picker);
        try
        {
            await Today.PushAsync(picker).ConfigureAwait(true);
        }
        catch
        {
            if (_pushedCreationPages.Remove(picker)) picker.Dispose();
            throw;
        }

        PickerOutcome outcome;
        using (ct.Register(() => Dispatcher.UIThread.Post(() => picker.Dispose())))
        {
            outcome = await picker.Completion.ConfigureAwait(true);
        }

        await RemoveOrPopAsync(picker).ConfigureAwait(true);

        return outcome.Kind switch
        {
            PickerOutcomeKind.Created => outcome.CreatedHabitNodeId,
            PickerOutcomeKind.OpenBuilder => await PushCreatorCoreAsync(outcome.ParentForBuilder, templateId: null, ct).ConfigureAwait(true),
            PickerOutcomeKind.CustomizeTemplate => await PushCreatorCoreAsync(outcome.ParentForBuilder, outcome.TemplateId, ct).ConfigureAwait(true),
            _ => null,
        };
    }

    /// <summary>Spinge il creatore di abitudini su Oggi (vuoto o precompilato da <paramref name="templateId"/>)
    /// e restituisce l'id creato o <see langword="null"/> se annullato.</summary>
    public Task<Guid?> CreateHabitAsync(Guid? parentId, Guid? templateId, CancellationToken ct) =>
        PushCreatorCoreAsync(parentId, templateId, ct);

    private async Task<Guid?> PushCreatorCoreAsync(Guid? parentId, Guid? templateId, CancellationToken ct)
    {
        if (_disposed || _scopes is null || ct.IsCancellationRequested || _pushedCreationPages.Count > 0) return null;

        if (!ReferenceEquals(Tabs.SelectedPage, Today))
            Tabs.SelectedIndex = 0;
        if (Today.IsNavigating) return null;

        var creator = new PhoneCreatorPage(_scopes, parentId, templateId);
        _pushedCreationPages.Add(creator);
        try
        {
            await Today.PushAsync(creator).ConfigureAwait(true);
        }
        catch
        {
            if (_pushedCreationPages.Remove(creator)) creator.Dispose();
            throw;
        }

        Guid? result;
        using (ct.Register(() => Dispatcher.UIThread.Post(() => creator.Dispose())))
        {
            result = await creator.Completion.ConfigureAwait(true);
        }

        await RemoveOrPopAsync(creator).ConfigureAwait(true);
        return result;
    }

    private async Task RemoveOrPopAsync(Page page)
    {
        await WaitForTodayIdleAsync().ConfigureAwait(true);
        if (_disposed) return;
        if (ReferenceEquals(Today.CurrentPage, page))
            await Today.PopAsync().ConfigureAwait(true);
        else if (Today.NavigationStack.Contains(page))
            Today.RemovePage(page);
        Release(page);
    }

    private Task WaitForTodayIdleAsync()
    {
        if (_disposed || !Today.IsNavigating) return Task.CompletedTask;
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _todayIdleWaiters.Add(tcs);
        return tcs.Task;
    }

    private void OnTodayPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name == nameof(NavigationPage.IsNavigating) && !Today.IsNavigating)
            CompleteTodayIdleWaiters();
        if (e.Property.Name is nameof(NavigationPage.CurrentPage) or nameof(NavigationPage.IsNavigating))
            UpdateTabStrip();
    }

    private bool _keyboardOpen;

    /// <summary>La barra delle schede si nasconde con la tastiera aperta (non ruba spazio sopra la tastiera, TEL5-4) e sotto
    /// il diario o la nota a tutto schermo (cornice.html, schermo 4). È la parte <c>PART_TabStrip</c> del template di
    /// <see cref="TabbedPage"/>: <see cref="TabbedPage"/> non ha una proprietà per nasconderla.</summary>
    private void UpdateTabStrip()
    {
        if (_disposed) return;
        var strip = Tabs.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "PART_TabStrip");
        if (strip is null) return;
        if (!ReferenceEquals(_sizedTabStrip, strip))
        {
            _sizedTabStrip = strip;
            strip.LayoutUpdated += (_, _) =>
            {
                if (!_disposed) ApplyTabStripHeight(strip);
            };
        }
        ApplyTabStripHeight(strip);
        var fullScreenOnTop = ReferenceEquals(Tabs.SelectedPage, Today) && Today.CurrentPage is PhoneDiaryPage or PhoneNotePage;
        var visible = !_keyboardOpen && !fullScreenOnTop;
        if (strip.IsVisible != visible) strip.IsVisible = visible;
    }

    private const double TabStripHeight = 40;

    private static void ApplyTabStripHeight(Border strip)
    {
        if (strip.Height != TabStripHeight) strip.Height = TabStripHeight;
        if (strip.MinHeight != TabStripHeight) strip.MinHeight = TabStripHeight;
        if (strip.MaxHeight != TabStripHeight) strip.MaxHeight = TabStripHeight;
        if (strip.Padding.Top != 0 || strip.Padding.Bottom != 0)
            strip.Padding = new Thickness(strip.Padding.Left, 0, strip.Padding.Right, 0);

        var panel = strip.GetVisualDescendants().OfType<ItemsPresenter>().FirstOrDefault()?.Panel;
        if (panel is null) return;
        foreach (var child in panel.Children)
        {
            if (child.MinHeight != TabStripHeight) child.MinHeight = TabStripHeight;
            if (child.Height != TabStripHeight) child.Height = TabStripHeight;
            if (child is TemplatedControl tc && (tc.Padding.Top != 0 || tc.Padding.Bottom != 0))
                tc.Padding = new Thickness(tc.Padding.Left, 0, tc.Padding.Right, 0);
            if (child is ContentControl cc && cc.VerticalContentAlignment != Avalonia.Layout.VerticalAlignment.Center)
                cc.VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center;
        }
    }

    private void CompleteTodayIdleWaiters()
    {
        if (_todayIdleWaiters.Count == 0) return;
        var waiters = _todayIdleWaiters.ToArray();
        _todayIdleWaiters.Clear();
        foreach (var w in waiters)
            w.TrySetResult();
    }

    internal Func<bool?>? BackOverride { get; set; }

    /// <summary>Se la categoria si apre qui lo dice l'elenco delle Impostazioni (Unisci sul telefono è ancora chiusa).</summary>
    internal bool CanOpenSettingsCategory(SettingsCategoryId id)
    {
        if (_scopes is null) return false;
        using var scope = _scopes.CreateScope();
        return scope.ServiceProvider.GetRequiredService<SettingsWindowViewModel>().Categories.Any(c => c.Id == id && c.IsEnabled);
    }

    private async void OnSettingsCategoryRequested(object? sender, SettingsCategoryId id)
    {
        try
        {
            await PushSettingsCategoryAsync(id).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.OpenSettingsCategory", ex);
        }
    }

    private void OnTabsPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name == nameof(TabbedPage.SelectedPage)) UpdateTabStrip();
        if (e.Property.Name == nameof(TabbedPage.SelectedPage)
            && ReferenceEquals(Tabs.SelectedPage, Settings)
            && _settingsRoot is not null
            && Settings.StackDepth == 1)
        {
            _ = _settingsRoot.RefreshStatusAsync();
        }
    }

    /// <summary>Seleziona la scheda Impostazioni e, se <paramref name="id"/> è apribile sul telefono,
    /// spinge la sua pagina (una sola: se è già in cima non fa niente; se ce n'è un'altra la toglie prima).</summary>
    public async Task<PhoneSettingsCategoryPage?> PushSettingsCategoryAsync(SettingsCategoryId id)
    {
        if (_disposed || _scopes is null || !CanOpenSettingsCategory(id)) return null;

        if (!ReferenceEquals(Tabs.SelectedPage, Settings))
            Tabs.SelectedIndex = 3;
        if (Settings.IsNavigating) return null;

        if (Settings.CurrentPage is PhoneSettingsCategoryPage current && current.CategoryId == id)
            return IsSettingsPageAlive(current) ? current : null;

        if (Settings.StackDepth > 1)
        {
            await Settings.PopToRootAsync().ConfigureAwait(true);
            if (_disposed || Settings.IsNavigating) return null;
        }

        var page = new PhoneSettingsCategoryPage(_scopes, id);
        _pushedSettingsPages.Add(page);
        try
        {
            await Settings.PushAsync(page).ConfigureAwait(true);
            return IsSettingsPageAlive(page) ? page : null;
        }
        catch
        {
            if (_pushedSettingsPages.Remove(page)) page.Dispose();
            throw;
        }
    }

    private bool IsSettingsPageAlive(PhoneSettingsCategoryPage page) => !_disposed && _pushedSettingsPages.Contains(page);

    /// <summary>Spinge la pagina "Backup ora" sulla pila Impostazioni.</summary>
    public Task<PhoneBackupPage?> PushBackupPageAsync() =>
        PushBackupCoreAsync(scopes => new PhoneBackupPage(scopes));

    /// <summary>Spinge la pagina "Ripristina…" (o "Torna a prima del ripristino", TEL5-38) sulla pila Impostazioni.</summary>
    public Task<PhoneRestorePage?> PushRestorePageAsync(IReadOnlyList<Recordum.Core.Backup.PreRestoreSnapshot>? undoSnapshots = null) =>
        PushBackupCoreAsync(scopes => new PhoneRestorePage(scopes, undoSnapshots));

    /// <summary>Spinge la pagina della passphrase dei backup automatici sulla pila Impostazioni.</summary>
    public Task<PhoneBackupPassphrasePage?> PushBackupPassphrasePageAsync(bool replacesOne) =>
        PushBackupCoreAsync(scopes => new PhoneBackupPassphrasePage(scopes, replacesOne));

    private async Task<TPage?> PushBackupCoreAsync<TPage>(Func<IServiceScopeFactory, TPage> createPage)
        where TPage : Page, IDisposable
    {
        if (_disposed || _scopes is null || _pushedBackupPages.Count > 0) return null;

        if (!ReferenceEquals(Tabs.SelectedPage, Settings))
            Tabs.SelectedIndex = 3;
        if (Settings.IsNavigating) return null;

        var page = createPage(_scopes);
        _pushedBackupPages.Add(page);
        try
        {
            await Settings.PushAsync(page).ConfigureAwait(true);
            return IsBackupPageAlive(page) ? page : null;
        }
        catch
        {
            if (_pushedBackupPages.Remove(page)) page.Dispose();
            throw;
        }
    }

    internal async Task PopBackupPageAsync(Page page)
    {
        await WaitForSettingsIdleAsync().ConfigureAwait(true);
        if (_disposed) return;
        if (ReferenceEquals(Settings.CurrentPage, page))
            await Settings.PopAsync().ConfigureAwait(true);
        else if (Settings.NavigationStack.Contains(page))
            Settings.RemovePage(page);
        ReleaseSettings(page);
    }

    /// <summary>Spinge una pagina di scelta singola di Sicurezza sulla pila Impostazioni e la toglie alla scelta.</summary>
    public async Task<Page?> PushSecurityChoicesAsync(SecurityChoiceList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (_disposed || _pushedChoicePages.Count > 0) return null;

        if (!ReferenceEquals(Tabs.SelectedPage, Settings))
            Tabs.SelectedIndex = 3;
        if (Settings.IsNavigating) return null;

        var page = new ContentPage
        {
            Header = list.Title,
            Content = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new SecurityChoicesView { DataContext = list },
            },
        };
        page.SetResourceReference(BackgroundProperty, "Brush.Background");

        EventHandler handler = (_, _) => _ = PopChoicePageAsync(page);
        list.ChoiceMade += handler;
        var entry = (page, list, handler);
        _pushedChoicePages.Add(entry);
        try
        {
            await Settings.PushAsync(page).ConfigureAwait(true);
            return !_disposed && _pushedChoicePages.Contains(entry) ? page : null;
        }
        catch
        {
            if (_pushedChoicePages.Remove(entry))
                list.ChoiceMade -= handler;
            throw;
        }
    }

    private async Task PopChoicePageAsync(Page page)
    {
        try
        {
            await WaitForSettingsIdleAsync().ConfigureAwait(true);
            if (_disposed) return;
            if (ReferenceEquals(Settings.CurrentPage, page))
                await Settings.PopAsync().ConfigureAwait(true);
            else if (Settings.NavigationStack.Contains(page))
                Settings.RemovePage(page);
            ReleaseSettings(page);
        }
#pragma warning disable CA1031 // pop dopo una scelta: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.PopChoicePage", ex);
        }
    }

    private bool IsBackupPageAlive(Page page) => !_disposed && _pushedBackupPages.Contains(page);

    private Task WaitForSettingsIdleAsync()
    {
        if (_disposed || !Settings.IsNavigating) return Task.CompletedTask;
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _settingsIdleWaiters.Add(tcs);
        return tcs.Task;
    }

    private void OnSettingsPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name == nameof(NavigationPage.IsNavigating) && !Settings.IsNavigating)
            CompleteSettingsIdleWaiters();
    }

    private void CompleteSettingsIdleWaiters()
    {
        if (_settingsIdleWaiters.Count == 0) return;
        var waiters = _settingsIdleWaiters.ToArray();
        _settingsIdleWaiters.Clear();
        foreach (var w in waiters)
            w.TrySetResult();
    }

    public bool HandleBack()
    {
        if (BackOverride?.Invoke() is { } handled) return handled;
        if (Sheet.IsOpen) { Sheet.Close(null); return true; }
        if (Tabs.SelectedPage is NavigationPage nav)
        {
            // Mentre una pagina entra o esce l'indietro si assorbe: niente Pop concorrenti, niente MoveTaskToBack a metà.
            if (nav.IsNavigating) return true;
            if (nav.CurrentPage is IPhoneBackupPage { IsRunning: true })
                return true;
            if (nav.CurrentPage is PhoneNotePage note)
            {
                if (note.IsBusy) return true;
                if (!note.HandleBack()) _ = CloseNoteAndLogAsync(note);
                return true;
            }
            if (nav.CurrentPage is PhoneDiaryPage diary)
            {
                if (diary.IsSaveInProgress) return true;
                _ = CloseDiaryAndLogAsync(diary);
                return true;
            }
            if (nav.CurrentPage is PhoneCreatorPage creator)
            {
                // TEL5-21: con qualcosa di scritto chiede prima di buttarlo; l'esito passa da Completion e la
                // pagina la toglie PushCreatorCoreAsync, come per Annulla.
                _ = RequestCreatorCloseAndLogAsync(creator);
                return true;
            }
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

    private static async Task RequestCreatorCloseAndLogAsync(PhoneCreatorPage creator)
    {
        try
        {
            await creator.RequestCloseAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // fire-and-forget dal tasto Indietro: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneShell.CloseCreator", ex);
        }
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
        if (page is PhoneHabitPage habit && _pushedPages.Remove(habit))
        {
            habit.ChildSelected -= OnRowOpened;
            habit.NewHabitRequested -= OnNewHabitInGroupRequested;
            habit.DiaryRequested -= OnHabitDiaryRequested;
            habit.NoteRequested -= OnHabitNoteRequested;
            habit.Dispose();
            if (_pushedPages.Count == 0 && _home.SelectedRow is { IsGroup: true } selected && selected.HabitNodeId == habit.HabitNodeId)
                _home.SelectedRow = null;
            return;
        }
        if (page is PhoneDiaryPage diary && _pushedDiaryPages.Remove(diary))
        {
            diary.CloseRequested -= OnDiaryCloseRequested;
            diary.Dispose();
            return;
        }
        if (page is PhoneNotePage note && _pushedNotePages.Remove(note))
        {
            note.CloseRequested -= OnNoteCloseRequested;
            note.PrepareClose();
            note.Dispose();
            return;
        }
        if (page is (PhoneTemplatePickerPage or PhoneCreatorPage) && _pushedCreationPages.Remove(page))
            ((IDisposable)page).Dispose();
    }

    private void ReleaseMissing()
    {
        // Prima la nota: usa il ViewModel della PhoneHabitPage, il cui scope si chiude al rilascio di quest'ultima.
        foreach (var page in _pushedNotePages.Where(p => !Today.NavigationStack.Contains(p)).ToList())
            Release(page);
        foreach (var page in _pushedDiaryPages.Where(p => !Today.NavigationStack.Contains(p)).ToList())
            Release(page);
        foreach (var page in _pushedPages.Where(p => !Today.NavigationStack.Contains(p)).ToList())
            Release(page);
        foreach (var page in _pushedCreationPages.Where(p => !Today.NavigationStack.Contains(p)).ToList())
            Release(page);
    }

    private void ReleaseSettings(Page? page)
    {
        if (page is PhoneSettingsCategoryPage category && _pushedSettingsPages.Remove(category))
            category.Dispose();
        else if (page is IPhoneBackupPage backup && _pushedBackupPages.Remove(page))
            backup.Dispose();
        else if (page is not null)
        {
            var idx = _pushedChoicePages.FindIndex(e => ReferenceEquals(e.Page, page));
            if (idx >= 0)
            {
                var entry = _pushedChoicePages[idx];
                _pushedChoicePages.RemoveAt(idx);
                entry.List.ChoiceMade -= entry.Handler;
            }
        }
        if (!_disposed && _settingsRoot is not null && Settings.StackDepth == 1)
            _ = _settingsRoot.RefreshStatusAsync();
    }

    private void ReleaseMissingSettings()
    {
        foreach (var page in _pushedSettingsPages.Where(p => !Settings.NavigationStack.Contains(p)).ToList())
        {
            if (_pushedSettingsPages.Remove(page))
                page.Dispose();
        }
        foreach (var page in _pushedBackupPages.Where(p => !Settings.NavigationStack.Contains(p)).ToList())
        {
            if (_pushedBackupPages.Remove(page))
                ((IDisposable)page).Dispose();
        }
        foreach (var entry in _pushedChoicePages.Where(e => !Settings.NavigationStack.Contains(e.Page)).ToList())
        {
            if (_pushedChoicePages.Remove(entry))
                entry.List.ChoiceMade -= entry.Handler;
        }
        if (!_disposed && _settingsRoot is not null && Settings.StackDepth == 1)
            _ = _settingsRoot.RefreshStatusAsync();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_disposed) return;
        DetachTopLevel();
        _top = TopLevel.GetTopLevel(this);
        if (_top is null) return;
        _top.BackRequested += OnBackRequested;
    }

    private void DetachTopLevel()
    {
        if (_top is not null) _top.BackRequested -= OnBackRequested;
        _top = null;
    }

    // Un foglio che si apre con la tastiera già aperta: le pagine scendono subito, altrimenti foglio e pagine si alzano
    // due volte. Alla chiusura non si risale qui: la tastiera del foglio si sta chiudendo (il fuoco è stato tolto) e il
    // suo evento rimette il margine giusto; risalire adesso farebbe saltare le pagine a metà schermo.
    private void OnSheetVisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && Sheet.IsOpen) NavigationHost.Margin = default;
    }

    /// <summary>Quanto della vista copre la tastiera: altezza − cima della tastiera quando è aperta, altrimenti 0.</summary>
    public static double KeyboardInset(double viewHeight, InputPaneState state, Rect occluded) =>
        KeyboardInsetTracker.ComputeInset(viewHeight, state, occluded);

    internal void ApplyKeyboardInsetForTest(InputPaneState state, Rect occluded) =>
        _keyboardTracker.Apply(state, occluded);

    internal void ApplyKeyboardInsetForTest(InputPaneState state, Rect occluded, Thickness safe) =>
        _keyboardTracker.Apply(state, occluded, safe);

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
        if (Sheet.IsOpen) Sheet.Close(null);
        _home.PropertyChanged -= OnHomePropertyChanged;
        _home.SelectedRowClicked -= OnRowOpened;
        _home.HabitActivationRequested -= OnRowOpened;
        _home.GroupCreated -= OnGroupCreated;
        if (_undo is not null)
        {
            _home.UndoableActionExecuted -= OnUndoableActionExecuted;
            _timer.SessionStopped -= OnSessionStopped;
            _undo.Dismiss();
        }
        Tabs.PropertyChanged -= OnTabsPropertyChanged;
        Today.PropertyChanged -= OnTodayPropertyChanged;
        Settings.PropertyChanged -= OnSettingsPropertyChanged;
        CompleteTodayIdleWaiters();
        CompleteSettingsIdleWaiters();
        if (_settingsRoot is not null)
            _settingsRoot.CategoryRequested -= OnSettingsCategoryRequested;
        // HomeView si abbona alla Home quando riceve il DataContext: senza, la cornice vecchia resta viva quanto la Home.
        _homeView.DataContext = null;
        if (_undoToast is not null) _undoToast.DataContext = null;
        _timerBar.DataContext = null;
        DataContext = null;
        _keyboardTracker.Dispose();
        DetachTopLevel();
        foreach (var page in _pushedPages)
        {
            page.ChildSelected -= OnRowOpened;
            page.NewHabitRequested -= OnNewHabitInGroupRequested;
            page.DiaryRequested -= OnHabitDiaryRequested;
            page.NoteRequested -= OnHabitNoteRequested;
            page.Dispose();
        }
        _pushedPages.Clear();
        foreach (var page in Today.NavigationStack.OfType<PhoneHabitPage>())
            page.Dispose();
        foreach (var page in _pushedDiaryPages)
        {
            page.CloseRequested -= OnDiaryCloseRequested;
            page.Dispose();
        }
        _pushedDiaryPages.Clear();
        foreach (var page in Today.NavigationStack.OfType<PhoneDiaryPage>())
            page.Dispose();
        foreach (var page in _pushedNotePages)
        {
            page.CloseRequested -= OnNoteCloseRequested;
            page.Dispose();
        }
        _pushedNotePages.Clear();
        foreach (var page in Today.NavigationStack.OfType<PhoneNotePage>())
            page.Dispose();
        foreach (var page in _pushedCreationPages)
            ((IDisposable)page).Dispose();
        _pushedCreationPages.Clear();
        foreach (var page in Today.NavigationStack.OfType<PhoneTemplatePickerPage>())
            page.Dispose();
        foreach (var page in Today.NavigationStack.OfType<PhoneCreatorPage>())
            page.Dispose();
        foreach (var page in _pushedSettingsPages)
            page.Dispose();
        _pushedSettingsPages.Clear();
        foreach (var page in _pushedBackupPages)
            ((IDisposable)page).Dispose();
        _pushedBackupPages.Clear();
        foreach (var entry in _pushedChoicePages)
            entry.List.ChoiceMade -= entry.Handler;
        _pushedChoicePages.Clear();
        foreach (var page in Settings.NavigationStack.OfType<PhoneSettingsCategoryPage>())
            page.Dispose();
        foreach (var page in Settings.NavigationStack.OfType<IPhoneBackupPage>())
            page.Dispose();
    }
}
