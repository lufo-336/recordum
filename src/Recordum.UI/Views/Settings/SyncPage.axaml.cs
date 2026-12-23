using Avalonia.Controls;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.UI.Behaviors;

namespace Recordum.UI.Views.Settings;

public partial class SyncPage : UserControl
{
    private SyncSettingsViewModel? _vm;

    public SyncPage()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as SyncSettingsViewModel);
    }

    // La pagina è più alta della finestra: la scelta da fare si porta sotto gli occhi, come le risposte (InSight).
    private void Follow(SyncSettingsViewModel? vm)
    {
        if (_vm is { } old) old.JoinNeeded -= OnJoinNeeded;
        _vm = vm;
        if (vm is not null) vm.JoinNeeded += OnJoinNeeded;
    }

    private void OnJoinNeeded(object? sender, EventArgs e) => InSight.Show(JoinSection);
}
