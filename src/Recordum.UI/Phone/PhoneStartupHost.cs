using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Startup;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Diagnostics;
using Recordum.UI.Views.Startup;

namespace Recordum.UI.Phone;

/// <summary>L'ospite d'avvio della testa telefono: mostra l'attesa, lo sblocco, l'errore fatale e
/// ospita <see cref="PhoneShell"/> nella vista principale.</summary>
#pragma warning disable CA1001 // _shell segue il ciclo di vita dell'activity (RebuildShell) e App non è IDisposable
public sealed class PhoneStartupHost : IStartupHost
#pragma warning restore CA1001
{
    private readonly ContentControl _root;
    private readonly Func<string, Task<bool>>? _copyToClipboard;
    private readonly TaskCompletionSource _mainReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<KeyboardInsetTracker> _rootTrackers = [];
    private WaitingView? _waitingView;
    private IServiceProvider? _services;
    private HomeViewModel? _home;
    private TimerStatusBarViewModel? _timer;
    private AppLockViewModel? _lock;
    private bool _checkedOnUnlock;
    private SecurityPreferences? _prefs;
    private ContentControl? _reminderHost;
    private PassphraseReminderViewModel? _activeReminder;
    private KeyboardInsetTracker? _reminderTracker;
    private bool _lastNotifiedHideInRecents = true;
    private PhoneShell? _shell;
    private LockOverlay? _lockOverlay;

    // L'abitudine della notifica toccata, finché non si può aprire.
    private Guid? _tappedHabit;
    private bool _openingTapped;

    // Da quando si esce a quando, rientrati, si è deciso se bloccare: Android consegna il tocco sulla notifica prima.
    private bool _away;
    private int _exits;

    /// <param name="attach">Riceve la radice: l'app la assegna a <c>ISingleViewApplicationLifetime.MainView</c>
    /// (un'interfaccia che i test non possono implementare).</param>
    /// <param name="copyToClipboard">Callback opzionale della testa per copiare i dettagli dell'errore fatale
    /// prima che esista il contenitore DI (Android: <c>ClipboardManager</c>).</param>
    public PhoneStartupHost(Action<Control> attach, Func<string, Task<bool>>? copyToClipboard = null)
    {
        ArgumentNullException.ThrowIfNull(attach);
        _copyToClipboard = copyToClipboard;
        _root = new ContentControl();
        _root[!ContentControl.BackgroundProperty] = new DynamicResourceExtension("Brush.Background");
        // TEL5-14: i margini di sistema li mette una parte sola. Le pagine li ricevono dal PageNavigationHost (che vuole
        // la finestra edge-to-edge e conta di essere il figlio del TopLevel); gli strati che non sono pagine li prendono
        // da KeyboardInsetTracker.TrackContentPadding. Con la radice imbottita contavano due volte.
        TopLevel.SetAutoSafeAreaPadding(_root, false);
        attach(_root);
    }

    public PhoneShell? Shell => _shell;

    public IServiceProvider? Services => _services;

    public Task MainReady => _mainReady.Task;

    /// <summary>L'avvio si è fermato su un errore. Gira una volta per processo, quindi tornando nell'app si rivedrebbe la stessa schermata
    /// anche dopo aver rimediato: chi ospita la vista chiude il processo quando la si lascia, e «riapri Recordum» riparte davvero.</summary>
    public bool StartupFailed { get; private set; }

    /// <summary>Chi ha risposto «Chiudi» prima che ci fosse una schermata principale: l'activity va lasciata, e <see cref="StartupFailed"/> fa il resto.</summary>
    public event EventHandler? CloseRequested;

    public bool HideInRecents { get; private set; } = true;

    public event EventHandler? HideInRecentsChanged;

    public event EventHandler<IServiceProvider>? MainServicesReady;

    public void NotifyPaused()
    {
        _away = true;
        _exits++;
        _ = _shell?.FlushOpenNoteAsync();
        _lock?.OnPaused();
    }

    public async Task NotifyResumedAsync()
    {
        var exits = _exits;
        if (_lock is not null)
        {
            _ = _services?.GetService<TimerNotifications>()?.RealignAsync();
            _checkedOnUnlock = false;
            await _lock.OnResumedAsync().ConfigureAwait(true);
            if (!_lock.IsLocked && !_checkedOnUnlock) CheckBackup();   // se si era bloccata, lo fa lo sblocco
        }
        if (exits != _exits) return;   // usciti di nuovo mentre si chiedeva l'impronta: ci pensa il prossimo rientro
        _away = false;
        await OpenTappedHabitAsync().ConfigureAwait(true);
    }

    private void CheckBackup() => _ = _services?.GetService<BackupSchedulerHost>()?.CheckNowAsync();

    /// <summary>Il tocco sulla notifica di un timer. L'abitudine si apre appena si può: la Home è pronta e l'app non è bloccata.</summary>
    public void OpenHabitWhenReady(Guid habitNodeId)
    {
        _tappedHabit = habitNodeId;
        _ = OpenTappedHabitAsync();
    }

    private async Task OpenTappedHabitAsync()
    {
        if (_openingTapped) return;
        _openingTapped = true;
        try
        {
            while (_tappedHabit is { } habit && !_away && _mainReady.Task.IsCompleted && _services is not null && _lock is { IsLocked: false })
            {
                _tappedHabit = null;   // prima di ogni attesa: un tocco apre una volta sola
                string? name;
                var scope = _services.CreateAsyncScope();
                await using (scope.ConfigureAwait(true))
                    name = (await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().GetAsync(habit).ConfigureAwait(true))?.Name;
                if (name is null) continue;   // nel frattempo può essere finita nel cestino
                if (_away || _lock is not { IsLocked: false } || _shell is not { } shell)
                {
                    _tappedHabit ??= habit;
                    return;
                }
                if (!await shell.OpenHabitAsync(habit, name).ConfigureAwait(true) && !ReferenceEquals(_shell, shell))
                    _tappedHabit ??= habit;
            }
        }
#pragma warning disable CA1031 // nessuno aspetta l'esito: al peggio resta aperta la Home
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneStartupHost.OpenTappedHabit", ex);
        }
        finally
        {
            _openingTapped = false;
        }
    }

    public void ShowWaiting(string status)
    {
        _waitingView ??= new WaitingView();
        _waitingView.Status = status;
        if (!ReferenceEquals(_root.Content, _waitingView))
        {
            ClearReminderTracker();
            SetRootContent(_waitingView, KeyboardInsetTracker.TrackContentPadding(_waitingView));
        }
    }

    public async Task<IDbKeyProvider?> UnlockAsync(UnlockViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ClearReminderTracker();
        var host = new PageNavigationHost
        {
            Page = new ContentPage
            {
                Content = new UnlockView { DataContext = viewModel },
            },
        };
        SetRootContent(host, KeyboardInsetTracker.TrackPageHostMargin(host));
        // Sul telefono non c'e' il pulsante chiudi sulla vista di sblocco: Result non si annulla.
        return await viewModel.Result.ConfigureAwait(true);
    }

    public async Task<bool> AskAboutTrialArchiveAsync(TrialArchiveViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        viewModel.FolderIsReachable = false;
        ClearReminderTracker();
        var view = new TrialArchiveView { DataContext = viewModel };
        SetRootContent(view, KeyboardInsetTracker.TrackContentPadding(view));

        var setAside = await viewModel.Answer.ConfigureAwait(true);
        if (!setAside)
        {
            StartupFailed = true;
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
        return setAside;
    }

    public void ShowFatal(string message, string? logPath)
    {
        ArgumentNullException.ThrowIfNull(message);
        StartupFailed = true;

        var brand = new TextBlock
        {
            Text = Strings.AppTitle,
            FontSize = 28,
            FontWeight = FontWeight.SemiBold,
        };
        brand[!TextBlock.FontFamilyProperty] = new DynamicResourceExtension("Font.Serif");
        brand[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("Brush.Text");

        var title = new TextBlock
        {
            Text = Strings.StartupErrorTitle,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };
        title[!TextBlock.FontSizeProperty] = new DynamicResourceExtension("FontSize.Heading");
        title[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("Brush.Text");

        var messageBlock = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
        };
        messageBlock[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("Brush.Text");

        var logBlock = new SelectableTextBlock
        {
            Text = logPath ?? string.Empty,
            IsVisible = !string.IsNullOrEmpty(logPath),
            TextWrapping = TextWrapping.Wrap,
        };
        logBlock[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("Brush.TextMuted");
        logBlock[!TextBlock.FontSizeProperty] = new DynamicResourceExtension("FontSize.Small");

        var details = string.IsNullOrEmpty(logPath) ? message : $"{message}{Environment.NewLine}{logPath}";
        var copyButton = new Button
        {
            Content = Strings.Startup_CopyDetails,
        };
        copyButton.Click += async (_, _) =>
        {
            try
            {
                if (_copyToClipboard is not null && await _copyToClipboard(details).ConfigureAwait(true))
                    return;
                if (TopLevel.GetTopLevel(_root)?.Clipboard is { } clipboard)
                    await clipboard.SetTextAsync(details).ConfigureAwait(true);
            }
#pragma warning disable CA1031 // un guasto degli appunti non deve far cadere la schermata d'errore fatale
            catch (Exception ex)
#pragma warning restore CA1031
            {
                CrashLogger.Log("PhoneStartupHost.CopyDetails", ex);
            }
        };

        var panel = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 16,
            Children = { brand, title, messageBlock, logBlock, copyButton },
        };

        var scroll = new ScrollViewer { Content = panel };
        scroll[!ScrollViewer.BackgroundProperty] = new DynamicResourceExtension("Brush.Background");
        scroll[!ScrollViewer.FontFamilyProperty] = new DynamicResourceExtension("Font.Default");
        ClearReminderTracker();
        SetRootContent(scroll, KeyboardInsetTracker.TrackContentPadding(scroll));
    }

    public void ShowMain(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        MainServicesReady?.Invoke(this, services);
        // Una volta per processo: Home, timer e velo sopravvivono alle activity ricreate (RebuildShell).
        _home = services.GetRequiredService<HomeViewModel>();
        _timer = services.GetRequiredService<TimerStatusBarViewModel>();
        _lock = services.GetRequiredService<AppLockViewModel>();
        _lock.Arm();
        _lock.Unlocked += OnLockUnlocked;
        _lock.PropertyChanged += OnLockPropertyChanged;
        _prefs = services.GetRequiredService<SecurityPreferences>();
        BuildShell();
        _ = InitializeMainAsync();
    }

    /// <summary>Ricostruisce <see cref="PhoneShell"/> dagli stessi servizi e ViewModel, senza ripetere
    /// l'inizializzazione: la chiama <c>MainActivity.OnCreate</c> dalla seconda activity (sonda 1: la cornice
    /// vecchia riattaccata non disegna). Prima della Home non fa niente.</summary>
    public void RebuildShell() => BuildShell();

    private void BuildShell()
    {
        if (_services is null || _home is null || _timer is null) return;
        var old = _shell;
        if (old is not null) old.BackOverride = null;
        ClearReminderTracker();

        _shell = new PhoneShell(
            _home,
            _timer,
            _services.GetRequiredService<ISubjectScreenFactory>(),
            _services.GetRequiredService<IServiceScopeFactory>(),
            _services.GetService<UndoToastViewModel>());
        _shell.BackOverride = HandleShellBack;

        PassphraseReminderPage? reminderPage = null;
        if (_activeReminder is not null)
        {
            reminderPage = new PassphraseReminderPage { DataContext = _activeReminder };
            _reminderTracker = KeyboardInsetTracker.TrackContentPadding(reminderPage);
        }
        _reminderHost = new ContentControl
        {
            IsVisible = reminderPage is not null,
            Content = reminderPage,
        };
        _lockOverlay = new LockOverlay { DataContext = _lock };

        SetRootContent(
            new Grid
            {
                Children = { _shell, _reminderHost, _lockOverlay },
            },
            KeyboardInsetTracker.TrackContentPadding(_lockOverlay));
        ApplyLockState();
        _services.GetRequiredService<PhoneNavigator>().Shell = _shell;
        // Dopo lo stacco: le pagine aperte della cornice vecchia perdono lo scope quando non sono più a schermo.
        old?.Dispose();
        _ = OpenTappedHabitAsync();
    }

    private void OnLockPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppLockViewModel.IsLocked))
            ApplyLockState();
    }

    private void ApplyLockState()
    {
        var locked = _lock is { IsLocked: true };
        if (_shell is not null) _shell.IsEnabled = !locked;
        if (_reminderHost is not null) _reminderHost.IsEnabled = !locked;
        if (locked)
        {
            // Un foglio aperto sotto il velo (la conferma della passphrase di Sicurezza, col testo dentro) si chiude
            // come annullato: niente deve concludersi a velo alzato.
            if (_shell is { Sheet.IsOpen: true }) _shell.Sheet.Close(null);
            var overlay = _lockOverlay;
            Dispatcher.UIThread.Post(() =>
            {
                if (_lock is { IsLocked: true } && ReferenceEquals(_lockOverlay, overlay))
                    overlay?.FocusPassphrase();
            }, DispatcherPriority.Loaded);
        }
    }

    private bool? HandleShellBack()
    {
        if (_lock is { IsLocked: true }) return false;
        if (_activeReminder is not null) return true;
        return null;
    }

    private async Task InitializeMainAsync()
    {
        if (_home is null || _timer is null || _services is null)
        {
            _mainReady.TrySetResult();
            return;
        }
        try
        {
            try
            {
                _prefs ??= _services.GetRequiredService<SecurityPreferences>();
                await _prefs.InitializeAsync().ConfigureAwait(true);
                UpdateHideInRecents(forceNotify: true);
                _prefs.Changed += OnPreferencesChanged;
            }
#pragma warning disable CA1031 // un guasto nelle preferenze locali non deve saltare Home e timer
            catch (Exception ex)
#pragma warning restore CA1031
            {
                CrashLogger.Log("PhoneStartupHost.SecurityPreferences", ex);
            }

            await _home.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
            await _timer.LoadAsync().ConfigureAwait(true);
            await ShowReminderIfDueAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // un guasto transitorio all'avvio della Home non deve sfuggire da una fire-and-forget
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneStartupHost.ShowMain", ex);
        }
        finally
        {
            _mainReady.TrySetResult();
        }

        await OpenTappedHabitAsync().ConfigureAwait(true);
        _ = _services.GetService<TimerNotifications>()?.StartAsync();   // per ultime: non devono rallentare l'avvio
    }

    private void OnPreferencesChanged(object? sender, EventArgs e) => UpdateHideInRecents(forceNotify: false);

    private void UpdateHideInRecents(bool forceNotify)
    {
        if (_prefs is null) return;
        var value = _prefs.HideInRecents;
        if (!forceNotify && value == _lastNotifiedHideInRecents) return;
        HideInRecents = value;
        _lastNotifiedHideInRecents = value;
        HideInRecentsChanged?.Invoke(this, EventArgs.Empty);
    }

    private async void OnLockUnlocked(object? sender, EventArgs e)
    {
        try
        {
            _checkedOnUnlock = true;
            CheckBackup();
            await OpenTappedHabitAsync().ConfigureAwait(true);
            await ShowReminderIfDueAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // gestore async void: un guasto nel controllo del ripasso non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneStartupHost.Unlocked", ex);
        }
    }

    private async Task ShowReminderIfDueAsync()
    {
        if (_services is null || _activeReminder is not null) return;
        var vm = _services.GetRequiredService<PassphraseReminderViewModel>();
        if (!await vm.IsDueAsync().ConfigureAwait(true)) return;
        if (_activeReminder is not null) return;

        _activeReminder = vm;
        vm.Closed += OnReminderClosed;
        if (_reminderHost is not null)
        {
            ClearReminderTracker();
            var page = new PassphraseReminderPage { DataContext = vm };
            _reminderTracker = KeyboardInsetTracker.TrackContentPadding(page);
            _reminderHost.Content = page;
            _reminderHost.IsVisible = true;
        }
    }

    private void OnReminderClosed(object? sender, EventArgs e)
    {
        if (sender is PassphraseReminderViewModel vm)
            vm.Closed -= OnReminderClosed;
        _activeReminder = null;
        ClearReminderTracker();
        if (_reminderHost is not null)
        {
            _reminderHost.Content = null;
            _reminderHost.IsVisible = false;
        }
    }

    private void SetRootContent(Control content, params KeyboardInsetTracker[] trackers)
    {
        foreach (var tracker in _rootTrackers)
            tracker.Dispose();
        _rootTrackers.Clear();
        _rootTrackers.AddRange(trackers);
        _root.Content = content;
    }

    private void ClearReminderTracker()
    {
        _reminderTracker?.Dispose();
        _reminderTracker = null;
    }

    internal void ApplyKeyboardInsetForTest(InputPaneState state, Rect occluded)
    {
        foreach (var tracker in _rootTrackers)
            tracker.Apply(state, occluded);
        _reminderTracker?.Apply(state, occluded);
    }
}
