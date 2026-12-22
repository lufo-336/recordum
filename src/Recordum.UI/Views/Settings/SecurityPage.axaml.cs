using Avalonia.Controls;
using Avalonia.Interactivity;
using Recordum.Presentation.ViewModels.Settings;

namespace Recordum.UI.Views.Settings;

/// <summary>Impostazioni › Sicurezza sul telefono (schermo 2a): scelta d'apertura e voci "Mentre la usi".</summary>
public sealed partial class SecurityPage : UserControl
{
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
