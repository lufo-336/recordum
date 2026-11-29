using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Sonda;

public static class P
{
    static readonly List<string> lines = new();
    public static event Action? Changed;

    public static void Log(string s)
    {
        Android.Util.Log.Info("SONDA", s);
        lock (lines) { lines.Insert(0, $"{DateTime.Now:HH:mm:ss} {s}"); if (lines.Count > 40) lines.RemoveAt(40); }
        Dispatcher.UIThread.Post(() => Changed?.Invoke());
    }

    public static string Text { get { lock (lines) return string.Join("\n", lines); } }
}

public class App : Avalonia.Application
{
    public static int Inits;

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        Inits++;
        P.Log($"OnFrameworkInitializationCompleted #{Inits}");
        if (ApplicationLifetime is ISingleViewApplicationLifetime single)
            single.MainView = RootView.Instance ??= new RootView();
        base.OnFrameworkInitializationCompleted();
    }
}

public sealed class RootView : Grid
{
    public static RootView? Instance;
    public static bool FreshOnRecreate;
    readonly TabbedPage tabs;
    readonly NavigationPage today;
    readonly Grid sheetLayer;
    readonly Border sheet;
    bool compensate;
    readonly PageNavigationHost host;

    public RootView()
    {
        today = Nav("Oggi", TodayPage());
        tabs = new TabbedPage
        {
            TabPlacement = TabPlacement.Bottom,
            Pages = new AvaloniaList<Page> { today, Nav("Cerca", Simple("Cerca: in arrivo")),
                Nav("Statistiche", Simple("Statistiche: in arrivo")), Nav("Sonde", ProbesPage()) },
        };
        Children.Add(host = new PageNavigationHost { Page = tabs });
        Children.Add(new TextBlock { Text = "RADICE", Foreground = Brushes.Red, FontSize = 14,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false });

        var tb = new TextBox { Watermark = "Valore", FontSize = 20 };
        TextInputOptions.SetContentType(tb, TextInputContentType.Number);
        sheet = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            CornerRadius = new CornerRadius(18, 18, 0, 0),
            Background = Brushes.White,
            Padding = new Thickness(16),
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new Border { Width = 40, Height = 4, CornerRadius = new CornerRadius(2), Background = Brushes.Gray },
                    new TextBlock { Text = "Foglio: un valore", Foreground = Brushes.Black, FontSize = 18 },
                    tb,
                    Btn("Chiudi foglio", () => CloseSheet()),
                },
            },
        };
        var scrim = new Border { Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)) };
        scrim.PointerPressed += (_, _) => { P.Log("tocco sullo sfondo → chiudo"); CloseSheet(); };
        sheetLayer = new Grid { IsVisible = false, Children = { scrim, sheet } };
        Children.Add(sheetLayer);
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var top = TopLevel.GetTopLevel(this)!;
        P.Log($"attach: TopLevel={top.GetType().Name} theme={top.ActualThemeVariant} insets={top.InsetsManager?.SafeAreaPadding}");
        Avalonia.Threading.DispatcherTimer.RunOnce(() => P.Log($"dopo attach: pagine={tabs.Pages?.Cast<object>().Count()} sel={tabs.SelectedIndex} selPage={tabs.SelectedPage?.Header} radice={Bounds} tabs={tabs.Bounds} tabsVisuali={Avalonia.VisualTree.VisualExtensions.GetVisualChildren(tabs).Count()}"), TimeSpan.FromMilliseconds(500));
        top.BackRequested -= OnBack;
        top.BackRequested += OnBack;
        if (top.InsetsManager is { } im)
        {
            im.SafeAreaChanged -= OnSafe;
            im.SafeAreaChanged += OnSafe;
        }
        if (top.InputPane is { } ip)
        {
            ip.StateChanged -= OnPane;
            ip.StateChanged += OnPane;
        }
        top.ActualThemeVariantChanged += (_, _) => P.Log($"tema → {top.ActualThemeVariant}");
    }

    double safeBottom;
    void OnSafe(object? s, Avalonia.Controls.Platform.SafeAreaChangedArgs e)
    {
        P.Log($"bordi sicuri → {e.SafeAreaPadding}");
        safeBottom = e.SafeAreaPadding.Bottom;
        if (compensate) sheet.Margin = new Thickness(0, 0, 0, safeBottom);
    }

    void OnPane(object? s, Avalonia.Controls.Platform.InputPaneStateEventArgs e)
    {
        P.Log($"tastiera {e.NewState} rect={e.EndRect} bounds={Bounds}");
        sheet.Margin = compensate && e.NewState == Avalonia.Controls.Platform.InputPaneState.Open
            ? new Thickness(0, 0, 0, Bounds.Height - e.EndRect.Y) : new Thickness(0, 0, 0, safeBottom);
        host.Margin = compensate && !sheetLayer.IsVisible && e.NewState == Avalonia.Controls.Platform.InputPaneState.Open
            ? new Thickness(0, 0, 0, Bounds.Height - e.EndRect.Y) : default;
    }

    void OnBack(object? s, RoutedEventArgs e)
    {
        var nav = tabs.SelectedPage as NavigationPage;
        P.Log($"BackRequested handled={e.Handled} foglio={sheetLayer.IsVisible} tab={tabs.SelectedIndex} pila={nav?.StackDepth}");
        if (sheetLayer.IsVisible) { CloseSheet(); e.Handled = true; return; }
        if (e.Handled) return;
        if (nav is { StackDepth: > 1 }) { _ = nav.PopAsync(); e.Handled = true; return; }
        if (tabs.SelectedIndex != 0) { tabs.SelectedIndex = 0; e.Handled = true; return; }
        P.Log("radice di Oggi: non gestito");
    }

    void OpenSheet() { sheetLayer.IsVisible = true; P.Log("foglio aperto"); }
    void CloseSheet() { sheetLayer.IsVisible = false; P.Log("foglio chiuso"); }

    static NavigationPage Nav(string header, ContentPage root)
    {
        var nav = new NavigationPage { Header = header };
        _ = nav.PushAsync(root);
        return nav;
    }

    static ContentPage Simple(string text) =>
        new() { Header = text, Content = new TextBlock { Text = text, Margin = new Thickness(20) } };

    ContentPage TodayPage()
    {
        var info = new TextBlock { TextWrapping = TextWrapping.Wrap };
        void Refresh() => info.Text = $"init App={App.Inits} activity={MainActivity.Created}";
        P.Changed += Refresh;
        return new ContentPage
        {
            Header = "Oggi",
            Content = new ScrollViewer
            {
                Content = new StackPanel
                {
                    Margin = new Thickness(16),
                    Spacing = 10,
                    Children =
                    {
                        info,
                        Btn("Spingi una pagina", () => _ = today.PushAsync(DeepPage(1))),
                        Btn("Apri foglio (tastiera numerica)", OpenSheet),
                        Btn("Compensa tastiera: on/off", () => { compensate = !compensate; P.Log($"compensa={compensate}"); }),
                        Btn("Vista nuova all'activity nuova: on/off", () => { FreshOnRecreate = !FreshOnRecreate; P.Log($"vista nuova={FreshOnRecreate}"); }),
                        new Border { Height = 4000, Background = Brushes.Transparent },
                    },
                },
            },
        };
    }

    ContentPage DeepPage(int depth) => new()
    {
        Header = $"Pagina {depth}",
        Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                Dock(Btn($"Spingi pagina {depth + 1}", () => _ = today.PushAsync(DeepPage(depth + 1))), Avalonia.Controls.Dock.Top),
                Dock(Btn("Apri foglio", OpenSheet), Avalonia.Controls.Dock.Top),
                new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 18,
                    Text = string.Join("\n", Enumerable.Range(1, 60).Select(i => $"Riga {i} del diario lungo")) },
            },
        },
    };

    static Control Dock(Control c, Avalonia.Controls.Dock d) { DockPanel.SetDock(c, d); return c; }

    static ContentPage ProbesPage()
    {
        var log = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        P.Changed += () => log.Text = P.Text;
        var panel = new StackPanel { Margin = new Thickness(12), Spacing = 6 };
        foreach (var (label, action) in Probes.Buttons())
            panel.Children.Add(Btn(label, action));
        panel.Children.Add(log);
        return new ContentPage { Header = "Sonde", Content = new ScrollViewer { Content = panel } };
    }

    static Button Btn(string text, Action a)
    {
        var b = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 44 };
        b.Click += (_, _) => { try { a(); } catch (Exception ex) { P.Log($"ERRORE {text}: {ex.GetType().Name} {ex.Message}"); } };
        return b;
    }
}
