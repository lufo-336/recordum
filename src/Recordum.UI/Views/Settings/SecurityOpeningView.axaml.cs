using Avalonia;
using Avalonia.Controls;
using Recordum.Presentation.Services;

namespace Recordum.UI.Views.Settings;

/// <summary>Il blocco "Apertura" di Impostazioni › Sicurezza, comune a telefono e computer.</summary>
public sealed partial class SecurityOpeningView : UserControl
{
    public static readonly AttachedProperty<int> OpeningModeValueProperty =
        AvaloniaProperty.RegisterAttached<SecurityOpeningView, RadioButton, int>("OpeningModeValue", -1);

    static SecurityOpeningView()
    {
        OpeningModeValueProperty.Changed.AddClassHandler<RadioButton>((rb, e) =>
        {
            if (e.NewValue is int v && Enum.IsDefined((DeviceUnlockMode)v))
                rb.Name = $"Opening_{(DeviceUnlockMode)v}";
        });
    }

    public SecurityOpeningView() => InitializeComponent();

    public static int GetOpeningModeValue(RadioButton element) => element.GetValue(OpeningModeValueProperty);
    public static void SetOpeningModeValue(RadioButton element, int value) => element.SetValue(OpeningModeValueProperty, value);
}
