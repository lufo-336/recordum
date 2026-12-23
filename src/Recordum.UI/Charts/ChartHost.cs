using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Plugins.Contracts.ExtensionPoints;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Resources;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Charts;

/// <summary>Il posto di un grafico in una schermata. Chi lo disegna lo si chiede al registro dei plugin, come farebbe un plugin
/// di chiunque; la vista resta la stessa quando cambiano solo i dati. Senza un disegnatore lo si dice, invece di lasciare
/// un riquadro vuoto.</summary>
public sealed class ChartHost : Decorator
{
    public static readonly StyledProperty<ChartRenderModel?> ModelProperty = AvaloniaProperty.Register<ChartHost, ChartRenderModel?>(nameof(Model));

    /// <summary>Il registro: si eredita, così basta che lo dica la finestra.</summary>
    public static readonly AttachedProperty<IExtensionPointRegistry?> RegistryProperty =
        AvaloniaProperty.RegisterAttached<ChartHost, AvaloniaObject, IExtensionPointRegistry?>("Registry", inherits: true);

    public ChartRenderModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    public static IExtensionPointRegistry? GetRegistry(AvaloniaObject on) => on.GetValue(RegistryProperty);
    public static void SetRegistry(AvaloniaObject on, IExtensionPointRegistry? value) => on.SetValue(RegistryProperty, value);

    private IChartRenderer? _drawnBy;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty || change.Property == RegistryProperty) Show();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Show();
    }

    private void Show()
    {
        if (Model is not { } model)
        {
            (Child, _drawnBy) = (null, null);
            return;
        }
        // Prima di stare in una finestra il registro non si può sapere: non è un guasto.
        if (GetRegistry(this) is null && TopLevel.GetTopLevel(this) is null) return;

        var renderer = GetRegistry(this)?.GetExtensions(WellKnownExtensionPoints.ChartRenderer).OfType<IChartRenderer>().FirstOrDefault(r => r.CanRender(model.Kind));
        if (renderer is not null && renderer == _drawnBy && Child is IChartView view)
        {
            view.Model = model;
            return;
        }
        (Child, _drawnBy) = (Draw(renderer, model) ?? Missing(), renderer);
    }

    private static Control? Draw(IChartRenderer? renderer, ChartRenderModel model)
    {
        try { return renderer?.CreateView(model) as Control; }
        catch (Exception ex)
        {
            CrashLogger.Log($"ChartHost ({renderer?.PluginId})", ex);   // un plugin che sbaglia non porta via la schermata
            return null;
        }
    }

    private static TextBlock Missing() => new()
    {
        Classes = { "help" }, Text = Strings.Chart_NoRenderer, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 320,
    };
}
