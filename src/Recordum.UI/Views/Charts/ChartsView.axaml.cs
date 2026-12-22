using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Recordum.Presentation.ViewModels.Charts;

namespace Recordum.UI.Views.Charts;

public partial class ChartsView : UserControl
{
    private ChartsWorkspaceViewModel? _watched;

    public ChartsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Watch();
    }

    private void Watch()
    {
        if (_watched is not null) _watched.PropertyChanged -= OnChanged;
        _watched = DataContext as ChartsWorkspaceViewModel;
        if (_watched is not null) _watched.PropertyChanged += OnChanged;
        ShowBuilder();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChartsWorkspaceViewModel.IsBuilderOpen)) ShowBuilder();
        if (e.PropertyName is nameof(ChartsWorkspaceViewModel.IsBuilderOpen) or nameof(ChartsWorkspaceViewModel.IsEmpty)) TakeFocus();
    }

    private void ShowBuilder() => BuilderHost.Content = _watched is { IsBuilderOpen: true } vm ? new ChartBuilderView { DataContext = vm.Builder } : null;

    /// <summary>Mette la tastiera dove si continua: nel modulo, sull'elenco, o sul pulsante del primo grafico. Chi sta già
    /// usando qualcosa qui dentro non viene spostato.</summary>
    public void TakeFocus() => Dispatcher.UIThread.Post(() =>
    {
        if (_watched is not { } vm || !IsEffectivelyVisible || IsKeyboardFocusWithin) return;
        if (vm.IsBuilderOpen) (BuilderHost.Content as ChartBuilderView)?.TakeFocus();
        else if (vm.IsEmpty) CreateFirstButton.Focus();
        else (ChartList.ContainerFromIndex(ChartList.SelectedIndex) ?? NewChartButton).Focus();
    }, DispatcherPriority.Loaded);
}
