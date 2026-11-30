using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Settings;

namespace Recordum.UI.Views.Settings;

/// <summary>Impostazioni › Sicurezza (schermo 2a): scelta d'apertura e voci "Mentre la usi".</summary>
public sealed partial class SecurityPage : UserControl
{
    public static readonly AttachedProperty<int> OpeningModeValueProperty =
        AvaloniaProperty.RegisterAttached<SecurityPage, RadioButton, int>("OpeningModeValue", -1);

    static SecurityPage()
    {
        OpeningModeValueProperty.Changed.AddClassHandler<RadioButton>((rb, e) =>
        {
            if (e.NewValue is int v && Enum.IsDefined((DeviceUnlockMode)v))
                rb.Name = $"Opening_{(DeviceUnlockMode)v}";
        });
    }

    public static int GetOpeningModeValue(RadioButton element) => element.GetValue(OpeningModeValueProperty);
    public static void SetOpeningModeValue(RadioButton element, int value) => element.SetValue(OpeningModeValueProperty, value);

    public event EventHandler<SecurityChoiceList>? ChoiceRequested;

    public SecurityPage() => InitializeComponent();

    private void OnRelockClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SecuritySettingsViewModel vm)
            ChoiceRequested?.Invoke(this, vm.Relock);
    }

    private void OnReminderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SecuritySettingsViewModel vm)
            ChoiceRequested?.Invoke(this, vm.Reminder);
    }
}
