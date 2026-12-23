using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Recordum.Presentation.ViewModels.Settings;

namespace Recordum.UI.Views.Settings;

public partial class SyncPage : UserControl
{
    private SyncSettingsViewModel? _vm;

    public SyncPage()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as SyncSettingsViewModel);
    }

    // La pagina è più alta della finestra: ciò che risponde a un gesto si porta sotto gli occhi.
    private void Follow(SyncSettingsViewModel? vm)
    {
        if (_vm is { } old)
        {
            old.JoinNeeded -= OnJoinNeeded;
            old.PropertyChanged -= OnVmChanged;
        }
        _vm = vm;
        if (vm is null) return;
        vm.JoinNeeded += OnJoinNeeded;
        vm.PropertyChanged += OnVmChanged;
    }

    private void OnJoinNeeded(object? sender, EventArgs e) => Show(JoinSection);

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SyncSettingsViewModel.ErrorMessage) && _vm is { ErrorMessage: not null } vm)
            Show(vm.NeedsJoinChoice ? JoinErrorText : ErrorText);
    }

    // Dopo la disposizione: quando cambia lo stato non hanno ancora una misura. Con un po' di respiro sotto.
    private static void Show(Control c) =>
        Dispatcher.UIThread.Post(() => c.BringIntoView(new Rect(c.Bounds.Size).Inflate(new Thickness(0, 12))), DispatcherPriority.Loaded);
}
