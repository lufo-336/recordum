using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;

namespace Recordum.UI.Phone;

/// <summary>Calcola e applica il margine inferiore per la tastiera su schermo leggendo <see cref="TopLevel.InputPane"/>,
/// sganciando le iscrizioni allo stacco dall'albero visivo o alla <see cref="Dispose"/>.</summary>
internal sealed class KeyboardInsetTracker : IDisposable
{
    private readonly Control _host;
    private readonly Action<double> _apply;
    private TopLevel? _top;
    private IInputPane? _inputPane;
    private bool _disposed;

    public KeyboardInsetTracker(Control host, Action<double> apply)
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

    public static KeyboardInsetTracker TrackMargin(Control target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return new KeyboardInsetTracker(target, inset =>
        {
            var margin = new Thickness(0, 0, 0, inset);
            if (target.Margin != margin) target.Margin = margin;
        });
    }

    /// <summary>Quanto della vista copre la tastiera: altezza − cima della tastiera quando è aperta, altrimenti 0.</summary>
    public static double ComputeInset(double viewHeight, InputPaneState state, Rect occluded) =>
        state == InputPaneState.Open && occluded.Height > 0 ? Math.Max(0, viewHeight - occluded.Y) : 0;

    internal void Apply(InputPaneState state, Rect occluded)
    {
        if (_disposed) return;
        var height = _top?.ClientSize.Height ?? _host.Bounds.Height;
        _apply(ComputeInset(height, state, occluded));
    }

    private void Update()
    {
        if (_disposed) return;
        if (_inputPane is null)
        {
            _apply(0);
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
        Update();
    }

    private void DetachTopLevel()
    {
        if (_inputPane is not null) _inputPane.StateChanged -= OnInputPaneStateChanged;
        _top = null;
        _inputPane = null;
    }

    private void OnInputPaneStateChanged(object? sender, InputPaneStateEventArgs e) =>
        Apply(e.NewState, e.EndRect);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _host.AttachedToVisualTree -= OnAttached;
        _host.DetachedFromVisualTree -= OnDetached;
        DetachTopLevel();
    }
}
