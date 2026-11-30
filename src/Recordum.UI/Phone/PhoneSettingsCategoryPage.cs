using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.UI.Controls;
using Recordum.UI.Diagnostics;
using Recordum.UI.Views.Settings;

namespace Recordum.UI.Phone;

/// <summary>Pagina di una categoria di Impostazioni spinta sul telefono: possiede uno scope DI
/// per apertura e lo libera al <see cref="Dispose"/> quando la pagina viene tolta dalla pila.</summary>
public sealed class PhoneSettingsCategoryPage : ContentPage, IDisposable
{
    private readonly IServiceScope _scope;
    private SecurityPage? _securityPage;
    private SecuritySettingsViewModel? _securityVm;
    private SecurityConfirmSheet? _confirmSheet;
    private bool _disposed;

    public SettingsCategoryId CategoryId { get; }

    internal bool IsDisposed => _disposed;

    internal Task LoadingTask { get; }

    public PhoneSettingsCategoryPage(IServiceScopeFactory scopes, SettingsCategoryId id)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        CategoryId = id;
        this.SetResourceReference(BackgroundProperty, "Brush.Background");
        Header = id switch
        {
            SettingsCategoryId.Appearance => Strings.Settings_Category_Appearance,
            SettingsCategoryId.Backup => Strings.Settings_Category_Backup,
            SettingsCategoryId.Security => Strings.Settings_Category_Security,
            _ => id.ToString(),
        };
        _scope = scopes.CreateScope();
        LoadingTask = LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            Control view;
            switch (CategoryId)
            {
                case SettingsCategoryId.Appearance:
                    var appearance = _scope.ServiceProvider.GetRequiredService<SettingsViewModel>();
                    await appearance.InitializeAsync().ConfigureAwait(true);
                    if (_disposed) return;
                    view = new AppearancePage { DataContext = appearance };
                    break;
                case SettingsCategoryId.Backup:
                    var backup = _scope.ServiceProvider.GetRequiredService<DataAndBackupPageViewModel>();
                    await backup.LoadAsync().ConfigureAwait(true);
                    if (_disposed) return;
                    view = new DataAndBackupPage { DataContext = backup };
                    break;
                case SettingsCategoryId.Security:
                    var security = _scope.ServiceProvider.GetRequiredService<SecuritySettingsViewModel>();
                    await security.InitializeAsync().ConfigureAwait(true);
                    if (_disposed) return;
                    var securityPage = new SecurityPage { DataContext = security };
                    securityPage.ChoiceRequested += OnSecurityChoiceRequested;
                    security.PropertyChanged += OnSecurityPropertyChanged;
                    _securityPage = securityPage;
                    _securityVm = security;
                    view = securityPage;
                    break;
                default:
                    return;
            }

            Content = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = view,
            };
        }
#pragma warning disable CA1031 // caricamento asincrono della pagina: evita eccezioni non osservate sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (!_disposed)
                CrashLogger.Log("PhoneSettingsCategoryPage.LoadAsync", ex);
        }
    }

    private async void OnSecurityChoiceRequested(object? sender, SecurityChoiceList list)
    {
        try
        {
            if (_disposed) return;
            var shell = _scope.ServiceProvider.GetRequiredService<PhoneNavigator>().Shell;
            if (shell is not null)
                await shell.PushSecurityChoicesAsync(list).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneSettingsCategoryPage.OpenSecurityChoices", ex);
        }
    }

    private void OnSecurityPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed || e.PropertyName != nameof(SecuritySettingsViewModel.IsConfirmingPassphrase) || _securityVm is null)
            return;

        if (_securityVm.IsConfirmingPassphrase)
        {
            ShowConfirmSheetAsync();
        }
        else if (_confirmSheet is not null)
        {
            _confirmSheet = null;
            var shell = _scope.ServiceProvider.GetRequiredService<PhoneNavigator>().Shell;
            if (shell is not null && shell.Sheet.IsOpen)
                shell.Sheet.Close(true);
        }
    }

    private async void ShowConfirmSheetAsync()
    {
        try
        {
            if (_disposed || _securityVm is not { IsConfirmingPassphrase: true } vm || _confirmSheet is not null)
                return;
            var shell = _scope.ServiceProvider.GetRequiredService<PhoneNavigator>().Shell;
            if (shell is null)
            {
                vm.CancelConfirmCommand.Execute(null);
                return;
            }

            var sheetView = new SecurityConfirmSheet { DataContext = vm };
            _confirmSheet = sheetView;
            var showTask = shell.Sheet.ShowAsync(sheetView);
            Dispatcher.UIThread.Post(() =>
            {
                if (!_disposed && ReferenceEquals(_confirmSheet, sheetView))
                    sheetView.FocusPassphrase();
            }, DispatcherPriority.Loaded);

            var result = await showTask.ConfigureAwait(true);
            if (ReferenceEquals(_confirmSheet, sheetView))
                _confirmSheet = null;
            if (result is not true && !_disposed && vm.IsConfirmingPassphrase)
                vm.CancelConfirmCommand.Execute(null);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneSettingsCategoryPage.ConfirmSheet", ex);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_securityPage is not null)
        {
            _securityPage.ChoiceRequested -= OnSecurityChoiceRequested;
            _securityPage = null;
        }
        if (_securityVm is not null)
        {
            _securityVm.PropertyChanged -= OnSecurityPropertyChanged;
            if (_securityVm.IsConfirmingPassphrase)
                _securityVm.CancelConfirmCommand.Execute(null);
            _securityVm = null;
        }
        if (_confirmSheet is not null)
        {
            _confirmSheet = null;
            var shell = _scope.ServiceProvider.GetRequiredService<PhoneNavigator>().Shell;
            if (shell is not null && shell.Sheet.IsOpen)
                shell.Sheet.Close(null);
        }
        _scope.Dispose();
    }
}
