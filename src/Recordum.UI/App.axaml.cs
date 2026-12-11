using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Recordum.UI.Bootstrap;
using Recordum.UI.Diagnostics;
using Recordum.UI.Phone;

namespace Recordum.UI;

public partial class App : Application
{
    /// <summary>La testa della piattaforma (Desktop, Android). Se null l'avvio non parte:
    /// i test headless costruiscono <c>App</c> senza testa.</summary>
    public IAppHead? Head { get; init; }

    /// <summary>L'ospite d'avvio della testa telefono, conservato per ricostruire la cornice
    /// quando Android ricrea l'activity nello stesso processo.</summary>
    public PhoneStartupHost? PhoneHost { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // Solo con una testa e un lifetime conosciuto. Sotto il lifetime headless dei test questo ramo
        // non si apre, quindi nessun [AvaloniaFact] apre database o finestre di sblocco (D14).
        if (Head is { } head)
        {
            switch (ApplicationLifetime)
            {
                case IClassicDesktopStyleApplicationLifetime desktop:
                    // Esplicito, e prima di qualunque finestra: chiudere la finestra di sblocco non deve
                    // spegnere l'applicazione. Torna a OnMainWindowClose quando la finestra vera esiste.
                    desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    // Non un campo: l'Exit la chiude, e App non e' IDisposable (CA1001).
                    var startup = new AppStartup(head, new DesktopStartupHost(desktop));
                    desktop.Exit += (_, _) =>
                    {
                        try
                        {
                            startup.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(12));
                        }
                        catch (Exception ex)
                        {
                            CrashLogger.Log("App.Exit", ex);
                        }
                    };
                    _ = startup.RunAsync();
                    break;

                case ISingleViewApplicationLifetime single:
                    // Sul telefono non c'e' Exit (il processo lo uccide Android; il lock e' un file con lock del
                    // sistema, si rilascia con il processo) e OnFrameworkInitializationCompleted gira una volta per
                    // processo (sonda 1). MainView va assegnato prima di base.OnFrameworkInitializationCompleted().
                    PhoneHost = new PhoneStartupHost(root => single.MainView = root, head.CopyToClipboardAsync);
                    PhoneHost.MainServicesReady += (_, sp) => head.OnMainServicesReady(sp);
                    _ = new AppStartup(head, PhoneHost).RunAsync();
                    break;
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
