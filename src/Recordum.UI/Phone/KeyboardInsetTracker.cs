using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Recordum.UI.Behaviors;

namespace Recordum.UI.Phone;

/// <summary>Calcola e applica il margine per la tastiera su schermo leggendo <see cref="TopLevel.InputPane"/> e il bordo
/// sicuro di <see cref="TopLevel.InsetsManager"/>, sganciando le iscrizioni allo stacco dall'albero visivo o alla
/// <see cref="Dispose"/>.</summary>
/// <remarks>TEL5-14: la radice del telefono non prende il padding automatico di <see cref="TopLevel"/>, quindi i margini
/// di sistema li mette una sola parte. Le pagine dentro un <c>PageNavigationHost</c> li ricevono da Avalonia
/// (<c>Page.SafeAreaPadding</c>): chi le ospita aggiunge solo la tastiera oltre il bordo sicuro
/// (<see cref="TrackPageHostMargin"/>). Gli strati che non sono pagine (velo, promemoria, attesa) il bordo lo mettono da
/// sé (<see cref="TrackContentPadding"/>).</remarks>
internal sealed class KeyboardInsetTracker : IDisposable
{
    private readonly Control _host;
    private readonly Action<double, Thickness> _apply;
    private TopLevel? _top;
    private IInputPane? _inputPane;
    private IInsetsManager? _insets;
    private double _lastInset;
    private bool _disposed;

    /// <param name="apply">Riceve quanto copre la tastiera (0 se chiusa) e il bordo sicuro corrente.</param>
    public KeyboardInsetTracker(Control host, Action<double, Thickness> apply)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(apply);
        _host = host;
        _apply = apply;
        _host.AttachedToVisualTree += OnAttached;
        _host.DetachedFromVisualTree += OnDetached;
        if (TopLevel.GetTopLevel(_host) is not null)
            AttachTopLevel();
    }

    /// <summary>Per un contenitore di pagine (<c>PageNavigationHost</c>): margine <see cref="PageHostMargin"/>.</summary>
    public static KeyboardInsetTracker TrackPageHostMargin(Control target) =>
        TrackWith(target, PageHostMargin);

    /// <summary>Per uno strato che non è una pagina (velo, promemoria, attesa): <see cref="ContentMargin"/> come
    /// <em>padding</em>, così lo sfondo copre anche le barre di sistema (il velo non lascia vedere la cornice sotto) e il
    /// contenuto resta dentro il bordo sicuro.</summary>
    public static KeyboardInsetTracker TrackContentPadding(TemplatedControl target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return new KeyboardInsetTracker(target, (inset, safe) =>
        {
            var p = ContentMargin(inset, safe);
            if (target.Padding != p) target.Padding = p;
        });
    }

    private static KeyboardInsetTracker TrackWith(Control target, Func<double, Thickness, Thickness> margin)
    {
        ArgumentNullException.ThrowIfNull(target);
        return new KeyboardInsetTracker(target, (inset, safe) =>
        {
            var m = margin(inset, safe);
            if (target.Margin != m) target.Margin = m;
        });
    }

    /// <summary>Quanto della vista copre la tastiera: altezza − cima della tastiera quando è aperta, altrimenti 0.</summary>
    public static double ComputeInset(double viewHeight, InputPaneState state, Rect occluded) =>
        state == InputPaneState.Open && occluded.Height > 0 ? Math.Max(0, viewHeight - occluded.Y) : 0;

    /// <summary>Chi ospita pagine sale solo per la tastiera che eccede il bordo sicuro: quel bordo lo mettono già le
    /// pagine, e sotto la tastiera resta nascosto.</summary>
    public static Thickness PageHostMargin(double inset, Thickness safe) =>
        new(0, 0, 0, Math.Max(0, inset - safe.Bottom));

    /// <summary>Uno strato che non è una pagina sta dentro il bordo sicuro; in basso vale il più alto fra bordo e
    /// tastiera (la tastiera copre il bordo, non si somma).</summary>
    public static Thickness ContentMargin(double inset, Thickness safe) =>
        new(safe.Left, safe.Top, safe.Right, Math.Max(safe.Bottom, inset));

    internal void Apply(InputPaneState state, Rect occluded) =>
        Apply(state, occluded, _insets?.SafeAreaPadding ?? default);

    internal void Apply(InputPaneState state, Rect occluded, Thickness safe)
    {
        if (_disposed) return;
        var height = _top?.ClientSize.Height ?? _host.Bounds.Height;
        var inset = ComputeInset(height, state, occluded);
        var rose = inset > _lastInset;
        _lastInset = inset;
        _apply(inset, safe);
        if (rose) InSight.ShowWhereWriting(_host);
    }

    private void Update()
    {
        if (_disposed) return;
        if (_inputPane is null)
        {
            _lastInset = 0;
            _apply(0, _insets?.SafeAreaPadding ?? default);
            return;
        }
        Apply(_inputPane.State, _inputPane.OccludedRect);
    }

    private void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_disposed) return;
        AttachTopLevel();
    }

    private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e) => DetachTopLevel();

    private void AttachTopLevel()
    {
        DetachTopLevel();
        _top = TopLevel.GetTopLevel(_host);
        if (_top is null) return;
        _inputPane = _top.InputPane;
        if (_inputPane is not null) _inputPane.StateChanged += OnInputPaneStateChanged;
        _insets = _top.InsetsManager;
        if (_insets is not null) _insets.SafeAreaChanged += OnSafeAreaChanged;
        Update();
    }

    private void DetachTopLevel()
    {
        if (_inputPane is not null) _inputPane.StateChanged -= OnInputPaneStateChanged;
        if (_insets is not null) _insets.SafeAreaChanged -= OnSafeAreaChanged;
        _top = null;
        _inputPane = null;
        _insets = null;
    }

    private void OnInputPaneStateChanged(object? sender, InputPaneStateEventArgs e) =>
        Apply(e.NewState, e.EndRect);

    // Rotazione, o il secondo evento d'avvio (il primo arriva in pixel, vedi SheetHost): il bordo si rilegge.
    private void OnSafeAreaChanged(object? sender, SafeAreaChangedArgs e) => Update();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _host.AttachedToVisualTree -= OnAttached;
        _host.DetachedFromVisualTree -= OnDetached;
        DetachTopLevel();
    }
}
