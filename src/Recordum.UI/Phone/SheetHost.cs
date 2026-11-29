using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;

namespace Recordum.UI.Phone;

/// <summary>Strato del foglio dal basso sulla cornice del telefono: copre la cornice con uno sfondo semitrasparente
/// e ospita un contenuto (controllo o ViewModel) sopra l'area sicura e sopra la tastiera.</summary>
public sealed class SheetHost : Panel
{
    private readonly Border _scrim;
    private readonly Border _sheet;
    private readonly ContentControl _contentHost;
    private TaskCompletionSource<object?>? _pending;
    private TopLevel? _top;
    private IInputPane? _inputPane;

    public SheetHost()
    {
        IsVisible = false;
        IsHitTestVisible = false;

        _scrim = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _scrim.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            Close(null);
        };

        var handle = new Border
        {
            Width = 36,
            Height = 4,
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        handle[!Border.BackgroundProperty] = new DynamicResourceExtension("Brush.FieldBorder");

        _contentHost = new ContentControl
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };

        _sheet = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Bottom,
            CornerRadius = new CornerRadius(18, 18, 0, 0),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(14, 8, 14, 12),
            Child = new StackPanel
            {
                Spacing = 8,
                Children = { handle, _contentHost },
            },
        };
        _sheet[!Border.BackgroundProperty] = new DynamicResourceExtension("Brush.SurfaceElevated");
        _sheet[!Border.BorderBrushProperty] = new DynamicResourceExtension("Brush.Border");

        Children.Add(_scrim);
        Children.Add(_sheet);

        UpdateScrimBrush();
        ActualThemeVariantChanged += (_, _) => UpdateScrimBrush();
    }

    public bool IsOpen => _pending is not null;

    /// <summary>Apre il foglio con <paramref name="content"/> e ne attende la chiusura; se un foglio è già aperto lo
    /// chiude prima con <c>null</c>.</summary>
    public Task<object?> ShowAsync(object content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (_pending is not null) Close(null);

        UpdateScrimBrush();
        _pending = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _contentHost.Content = content;
        IsVisible = true;
        IsHitTestVisible = true;
        UpdateBottomMargin();
        return _pending.Task;
    }

    /// <summary>Chiude il foglio se aperto e risolve il task con <paramref name="result"/>. Idempotente.</summary>
    public void Close(object? result)
    {
        if (_pending is null) return;
        var tcs = _pending;
        _pending = null;
        _contentHost.Content = null;
        IsVisible = false;
        IsHitTestVisible = false;
        tcs.TrySetResult(result);
    }

    /// <summary>Margine dal basso del foglio: segue la tastiera quando copre la vista, altrimenti il bordo sicuro.</summary>
    public static double BottomInset(double viewHeight, double? keyboardTop, double safeBottom) =>
        Math.Max(0, Math.Max(safeBottom, keyboardTop is { } k ? viewHeight - k : 0));

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        DetachTopLevel();
        _top = TopLevel.GetTopLevel(this);
        if (_top is null) return;
        _inputPane = _top.InputPane;
        if (_inputPane is not null) _inputPane.StateChanged += OnInputPaneStateChanged;
        UpdateScrimBrush();
        UpdateBottomMargin();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DetachTopLevel();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (IsOpen) UpdateBottomMargin(e.NewSize.Height);
    }

    private void DetachTopLevel()
    {
        if (_inputPane is not null) _inputPane.StateChanged -= OnInputPaneStateChanged;
        _top = null;
        _inputPane = null;
    }

    private void OnInputPaneStateChanged(object? sender, InputPaneStateEventArgs e) =>
        ApplyBottomMargin(e.NewState, e.EndRect);

    private void UpdateBottomMargin(double? viewHeight = null) =>
        ApplyBottomMargin(_inputPane?.State, _inputPane?.OccludedRect, viewHeight);

    private void ApplyBottomMargin(InputPaneState? state, Rect? occluded, double? viewHeight = null)
    {
        var top = _top ?? TopLevel.GetTopLevel(this);
        var safe = top?.InsetsManager?.SafeAreaPadding.Bottom ?? 0;
        var open = state == InputPaneState.Open && occluded is { Height: > 0 };
        double? keyboardTop = open ? occluded!.Value.Y : null;
        var margin = new Thickness(0, 0, 0, BottomInset(viewHeight ?? Bounds.Height, keyboardTop, safe));
        if (_sheet.Margin != margin) _sheet.Margin = margin;
    }

    private void UpdateScrimBrush()
    {
        // --scrim del mockup
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        _scrim.Background = new SolidColorBrush(dark
            ? Color.FromArgb(0x8C, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x61, 0x1F, 0x1F, 0x1D));
    }
}
