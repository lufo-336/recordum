using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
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
    private WaitingView? _waitingView;
    private IServiceProvider? _services;
    private HomeViewModel? _home;
    private TimerStatusBarViewModel? _timer;
    private PhoneShell? _shell;

    /// <param name="attach">Riceve la radice: l'app la assegna a <c>ISingleViewApplicationLifetime.MainView</c>
    /// (un'interfaccia che i test non possono implementare).</param>
    public PhoneStartupHost(Action<Control> attach)
    {
        ArgumentNullException.ThrowIfNull(attach);
        _root = new ContentControl();
        attach(_root);
    }

    public PhoneShell? Shell => _shell;

    public void ShowWaiting(string status)
    {
        _waitingView ??= new WaitingView();
        _waitingView.Status = status;
        if (!ReferenceEquals(_root.Content, _waitingView))
            _root.Content = _waitingView;
    }

    public async Task<IDbKeyProvider?> UnlockAsync(UnlockViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _root.Content = new PageNavigationHost
        {
            Page = new ContentPage
            {
                Content = new UnlockView { DataContext = viewModel },
            },
        };
        // Sul telefono non c'e' il pulsante chiudi sulla vista di sblocco: Result non si annulla.
        return await viewModel.Result.ConfigureAwait(true);
    }

    public void ShowFatal(string message, string? logPath)
    {
        ArgumentNullException.ThrowIfNull(message);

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
        _root.Content = scroll;
    }

    public void ShowMain(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        // Una volta per processo: la Home e il timer sopravvivono alle activity ricreate (RebuildShell).
        _home = services.GetRequiredService<HomeViewModel>();
        _timer = services.GetRequiredService<TimerStatusBarViewModel>();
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
        _shell = new PhoneShell(
            _home,
            _timer,
            _services.GetRequiredService<ISubjectScreenFactory>(),
            _services.GetRequiredService<IServiceScopeFactory>());
        _root.Content = _shell;
        _services.GetRequiredService<PhoneNavigator>().Shell = _shell;
        // Dopo lo stacco: le pagine aperte della cornice vecchia perdono lo scope quando non sono più a schermo.
        old?.Dispose();
    }

    private async Task InitializeMainAsync()
    {
        if (_home is null || _timer is null) return;
        try
        {
            await _home.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
            await _timer.LoadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // un guasto transitorio all'avvio della Home non deve sfuggire da una fire-and-forget
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneStartupHost.ShowMain", ex);
        }
    }
}
