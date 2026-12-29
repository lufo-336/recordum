using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Recordum.UI.Behaviors;

namespace Recordum.UI.Phone;

/// <summary>Strato del foglio dal basso sulla cornice del telefono: copre la cornice con uno sfondo semitrasparente
/// e ospita un controllo sopra l'area sicura e sopra la tastiera. Solo controlli: un ViewModel vorrebbe un template, e
/// oggi nessuno lo passa.</summary>
public sealed class SheetHost : Panel
{
    private readonly Border _scrim;
    private readonly Border _sheet;
    private readonly ContentControl _contentHost;
    private readonly Border _overlayScrim;
    private readonly Border _overlaySheet;
    private readonly ContentControl _overlayContentHost;
    private TaskCompletionSource<object?>? _pending;
    private TaskCompletionSource<object?>? _pendingOverlay;
    private TopLevel? _top;
    private IInputPane? _inputPane;
    private IInsetsManager? _insets;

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
            Margin = new Thickness(0, 0, 0, 8),
        };
        DockPanel.SetDock(handle, Dock.Top);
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
            // Un DockPanel, non uno StackPanel: lo StackPanel misurava il contenuto ad altezza infinita, e un foglio più alto
            // dello schermo (tastiera aperta, calendario, dieci scaglioni) usciva dall'alto senza poter scorrere (onda 5).
            Child = new DockPanel
            {
                LastChildFill = true,
                Children = { handle, _contentHost },
            },
        };
        _sheet[!Border.BackgroundProperty] = new DynamicResourceExtension("Brush.SurfaceElevated");
        _sheet[!Border.BorderBrushProperty] = new DynamicResourceExtension("Brush.Border");

        Children.Add(_scrim);
        Children.Add(_sheet);

        _overlayScrim = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            IsVisible = false,
            IsHitTestVisible = false,
        };
        _overlayScrim.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            CloseOverlay(null);
        };

        var overlayHandle = CreateHandle();
        DockPanel.SetDock(overlayHandle, Dock.Top);
        _overlayContentHost = new ContentControl
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        _overlaySheet = CreateSheetBorder(overlayHandle, _overlayContentHost);
        _overlaySheet.IsVisible = false;
        _overlaySheet.IsHitTestVisible = false;

        Children.Add(_overlayScrim);
        Children.Add(_overlaySheet);

        UpdateScrimBrush();
        ActualThemeVariantChanged += (_, _) => UpdateScrimBrush();
    }

    private static Border CreateHandle()
    {
        var h = new Border
        {
            Width = 36,
            Height = 4,
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8),
        };
        h[!Border.BackgroundProperty] = new DynamicResourceExtension("Brush.FieldBorder");
        return h;
    }

    private static Border CreateSheetBorder(Border handle, ContentControl host)
    {
        var border = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Bottom,
            CornerRadius = new CornerRadius(18, 18, 0, 0),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(14, 8, 14, 12),
            Child = new DockPanel
            {
                LastChildFill = true,
                Children = { handle, host },
            },
        };
        border[!Border.BackgroundProperty] = new DynamicResourceExtension("Brush.SurfaceElevated");
        border[!Border.BorderBrushProperty] = new DynamicResourceExtension("Brush.Border");
        return border;
    }

    public bool IsOpen => _pending is not null;

    /// <summary>Apre il foglio con <paramref name="content"/> e ne attende la chiusura; se un foglio è già aperto lo
    /// chiude prima con <c>null</c>.</summary>
    public Task<object?> ShowAsync(Control content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (_pendingOverlay is not null) CloseOverlay(null);
        if (_pending is not null) Close(null);
        // Uno strato staccato (cornice buttata da RebuildShell) non lo chiuderebbe nessuno: l'attesa resterebbe appesa.
        if (_top is null) return Task.FromResult<object?>(null);

        UpdateScrimBrush();
        var tcs = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending = tcs;
        _contentHost.Content = content;
        // Un gestore sincrono può aver già chiuso il foglio: allora lo strato resta nascosto.
        if (ReferenceEquals(_pending, tcs))
        {
            IsVisible = true;
            IsHitTestVisible = true;
            UpdateBottomMargin();
        }
        return tcs.Task;
    }

    /// <summary>Apre una conferma o un secondo foglio sopra il foglio aperto senza chiuderlo (es. Elimina).</summary>
    public Task<object?> ShowOverlayAsync(Control content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!IsOpen) return ShowAsync(content);
        if (_pendingOverlay is not null) CloseOverlay(null);
        if (_top is null) return Task.FromResult<object?>(null);

        UpdateScrimBrush();
        var tcs = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingOverlay = tcs;
        _overlayContentHost.Content = content;
        if (ReferenceEquals(_pendingOverlay, tcs))
        {
            _overlayScrim.IsVisible = true;
            _overlayScrim.IsHitTestVisible = true;
            _overlaySheet.IsVisible = true;
            _overlaySheet.IsHitTestVisible = true;
            UpdateBottomMargin();
        }
        return tcs.Task;
    }

    /// <summary>Chiude l'eventuale sovrapposizione aperta sopra il foglio principale.</summary>
    public void CloseOverlay(object? result)
    {
        if (_pendingOverlay is null) return;
        var tcs = _pendingOverlay;
        _pendingOverlay = null;
        if (_top?.FocusManager?.GetFocusedElement() is Visual focused && _overlaySheet.IsVisualAncestorOf(focused))
            _top.Focus();
        _overlayContentHost.Content = null;
        _overlayScrim.IsVisible = false;
        _overlayScrim.IsHitTestVisible = false;
        _overlaySheet.IsVisible = false;
        _overlaySheet.IsHitTestVisible = false;
        tcs.TrySetResult(result);
    }

    /// <summary>Chiude prima l'eventuale sovrapposizione e poi il foglio principale con <paramref name="result"/>. Idempotente.</summary>
    public void CloseAll(object? result)
    {
        CloseOverlay(result);
        Close(result);
    }

    /// <summary>Chiude l'eventuale sovrapposizione oppure il foglio se aperto e risolve il task con <paramref name="result"/>. Idempotente.</summary>
    public void Close(object? result)
    {
        if (_pendingOverlay is not null)
        {
            CloseOverlay(result);
            return;
        }
        if (_pending is null) return;
        var tcs = _pending;
        _pending = null;
        // Il fuoco dentro il foglio chiuderebbe la tastiera solo dopo: si toglie prima, così si chiude con lui.
        if (_top?.FocusManager?.GetFocusedElement() is Visual focused && _sheet.IsVisualAncestorOf(focused))
            _top.Focus();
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
        // Rotazione o secondo evento d'avvio (il primo arriva in pixel): il bordo sicuro si rilegge.
        _insets = _top.InsetsManager;
        if (_insets is not null) _insets.SafeAreaChanged += OnSafeAreaChanged;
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
        if (_insets is not null) _insets.SafeAreaChanged -= OnSafeAreaChanged;
        _top = null;
        _inputPane = null;
        _insets = null;
    }

    private void OnSafeAreaChanged(object? sender, SafeAreaChangedArgs e)
    {
        if (IsOpen) UpdateBottomMargin();
    }

    private void OnInputPaneStateChanged(object? sender, InputPaneStateEventArgs e) =>
        ApplyBottomMargin(e.NewState, e.EndRect);

    internal void ApplyKeyboardForTest(InputPaneState state, Rect occluded) => ApplyBottomMargin(state, occluded);

    private void UpdateBottomMargin(double? viewHeight = null) =>
        ApplyBottomMargin(_inputPane?.State, _inputPane?.OccludedRect, viewHeight);

    private void ApplyBottomMargin(InputPaneState? state, Rect? occluded, double? viewHeight = null)
    {
        var top = _top ?? TopLevel.GetTopLevel(this);
        var safe = top?.InsetsManager?.SafeAreaPadding.Bottom ?? 0;
        var open = state == InputPaneState.Open && occluded is { Height: > 0 };
        double? keyboardTop = open ? occluded!.Value.Y : null;
        // Lo strato nascosto non viene misurato (Bounds vecchie o 0): l'altezza si legge dalla finestra, nelle stesse
        // coordinate di OccludedRect.
        var height = viewHeight ?? top?.ClientSize.Height ?? Bounds.Height;
        var margin = new Thickness(0, 0, 0, BottomInset(height, keyboardTop, safe));
        if (_sheet.Margin != margin) _sheet.Margin = margin;
        if (_overlaySheet.Margin != margin) _overlaySheet.Margin = margin;
        if (IsOpen && open) InSight.ShowWhereWriting(this);
    }

    private void UpdateScrimBrush()
    {
        // --scrim del mockup
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var brush = new SolidColorBrush(dark
            ? Color.FromArgb(0x8C, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x61, 0x1F, 0x1F, 0x1D));
        _scrim.Background = brush;
        _overlayScrim.Background = brush;
    }
}
