using Recordum.UI.Controls;
using System.ComponentModel;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Backup;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.UI.Phone;

/// <summary>Pagina "Ripristina…" (o "Torna a prima del ripristino", TEL5-38) spinta su Impostazioni: possiede uno scope DI per
/// apertura e lo libera al <see cref="Dispose"/> quando la pagina viene tolta dalla pila.</summary>
public sealed class PhoneRestorePage : ContentPage, IPhoneBackupPage
{
    private readonly IServiceScope _scope;
    private readonly RestoreDialogViewModel _vm;
    private readonly TaskCompletionSource<bool> _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _disposed;

    public Task<bool> Completion => _tcs.Task;

    internal RestoreDialogViewModel ViewModel => _vm;

    public bool IsRunning => _vm.IsRunning;

    internal bool IsDisposed => _disposed;

    public PhoneRestorePage(IServiceScopeFactory scopes, IReadOnlyList<PreRestoreSnapshot>? undoSnapshots = null)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        this.SetResourceReference(BackgroundProperty, "Brush.Background");
        _scope = scopes.CreateScope();
        try
        {
            _vm = _scope.ServiceProvider.GetRequiredService<RestoreDialogViewModel>();
            if (undoSnapshots is { Count: > 0 })
                _vm.UseUndoSnapshots(undoSnapshots);
            Header = _vm.DialogTitle;
            _vm.PropertyChanged += OnVmPropertyChanged;
            NavigationPage.SetIsBackButtonEnabled(this, !_vm.IsRunning);
            Content = new PhoneRestoreView { DataContext = _vm };
        }
        catch
        {
            _scope.Dispose();
            throw;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RestoreDialogViewModel.IsRunning))
            NavigationPage.SetIsBackButtonEnabled(this, !_vm.IsRunning);
        if (e.PropertyName is nameof(RestoreDialogViewModel.IsCompleted) or nameof(RestoreDialogViewModel.IsRunning)
            && _vm is { IsCompleted: true, IsRunning: false })
        {
            _tcs.TrySetResult(true);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _vm.PropertyChanged -= OnVmPropertyChanged;
        _tcs.TrySetResult(false);
        _scope.Dispose();
    }
}
