using Recordum.UI.Controls;
using System.ComponentModel;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.UI.Phone;

/// <summary>Pagina "Passphrase dei backup" spinta su Impostazioni: la passphrase finisce nel portachiavi del telefono, e la
/// pagina ha finito quando il portachiavi l'ha presa.</summary>
public sealed class PhoneBackupPassphrasePage : ContentPage, IPhoneBackupPage
{
    private readonly IServiceScope _scope;
    private readonly AutoBackupPassphraseViewModel _vm;
    private readonly TaskCompletionSource<bool> _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _disposed;

    /// <summary>Vero se la passphrase è stata impostata, falso se si è tornati indietro.</summary>
    public Task<bool> Completion => _tcs.Task;

    internal AutoBackupPassphraseViewModel ViewModel => _vm;

    internal bool IsDisposed => _disposed;

    // Tornare indietro mentre il portachiavi scrive direbbe «non impostata» di una passphrase che poi c'è.
    public bool IsRunning => _vm.SaveCommand.IsRunning;

    public PhoneBackupPassphrasePage(IServiceScopeFactory scopes, bool replacesOne)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        this.SetResourceReference(BackgroundProperty, "Brush.Background");
        Header = Strings.Backup_Settings_Passphrase;
        _scope = scopes.CreateScope();
        try
        {
            _vm = _scope.ServiceProvider.GetRequiredService<AutoBackupPassphraseViewModel>();
            _vm.ReplacesOne = replacesOne;
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.SaveCommand.PropertyChanged += OnSavePropertyChanged;
            Content = new PhoneBackupPassphraseView { DataContext = _vm };
        }
        catch
        {
            _scope.Dispose();
            throw;
        }
    }

    private void OnSavePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IAsyncRelayCommand.IsRunning))
            NavigationPage.SetIsBackButtonEnabled(this, !IsRunning);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AutoBackupPassphraseViewModel.IsSaved) && _vm.IsSaved)
            _tcs.TrySetResult(true);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm.SaveCommand.PropertyChanged -= OnSavePropertyChanged;
        _tcs.TrySetResult(false);
        _scope.Dispose();
    }
}
