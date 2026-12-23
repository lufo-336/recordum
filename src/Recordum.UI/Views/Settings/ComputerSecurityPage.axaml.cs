using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Recordum.Presentation.ViewModels.Settings;

namespace Recordum.UI.Views.Settings;

/// <summary>Impostazioni › Sicurezza sul computer. Lasciare la pagina, o chiudere la finestra, annulla una conferma aperta.</summary>
public sealed partial class ComputerSecurityPage : UserControl
{
    private SecuritySettingsViewModel? _viewModel;

    public ComputerSecurityPage() => InitializeComponent();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _viewModel = DataContext as SecuritySettingsViewModel;
        if (_viewModel is not null) _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_viewModel is null) return;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        if (_viewModel.IsConfirmingPassphrase) _viewModel.CancelConfirmCommand.Execute(null);
        _viewModel = null;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SecuritySettingsViewModel.IsConfirmingPassphrase) || _viewModel is not { IsConfirmingPassphrase: true }) return;
        // Dopo il giro di layout: un campo appena comparso non prende ancora il fuoco.
        Dispatcher.UIThread.Post(() =>
        {
            ConfirmPanel.BringIntoView();
            ConfirmForm.FocusPassphrase();
        }, DispatcherPriority.Loaded);
    }
}
