using Recordum.UI.Controls;
using System.ComponentModel;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.UI.Phone;

/// <summary>Pagina "Backup ora" spinta su Impostazioni: possiede uno scope DI per apertura e lo
/// libera al <see cref="Dispose"/> quando la pagina viene tolta dalla pila.</summary>
public sealed class PhoneBackupPage : ContentPage, IPhoneBackupPage
{
    private readonly IServiceScope _scope;
    private readonly BackupDialogViewModel _vm;
    private readonly TaskCompletionSource<bool> _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _disposed;

    public Task<bool> Completion => _tcs.Task;

    internal BackupDialogViewModel ViewModel => _vm;

    public bool IsRunning => _vm.IsRunning;

    internal bool IsDisposed => _disposed;

    public PhoneBackupPage(IServiceScopeFactory scopes)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        this.SetResourceReference(BackgroundProperty, "Brush.Background");
        Header = Strings.Backup_Create_Title;
        _scope = scopes.CreateScope();
        try
        {
            _vm = _scope.ServiceProvider.GetRequiredService<BackupDialogViewModel>();
            _vm.PropertyChanged += OnVmPropertyChanged;
            NavigationPage.SetIsBackButtonEnabled(this, !_vm.IsRunning);
            Content = new PhoneBackupView { DataContext = _vm };
        }
        catch
        {
            _scope.Dispose();
            throw;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BackupDialogViewModel.IsRunning))
            NavigationPage.SetIsBackButtonEnabled(this, !_vm.IsRunning);
        if (e.PropertyName is nameof(BackupDialogViewModel.SuccessPath) or nameof(BackupDialogViewModel.IsRunning)
            && _vm is { SuccessPath: not null, IsRunning: false })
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
