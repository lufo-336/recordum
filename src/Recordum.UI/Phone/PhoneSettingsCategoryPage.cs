using Recordum.UI.Controls;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.UI.Diagnostics;
using Recordum.UI.Views.Settings;

namespace Recordum.UI.Phone;

/// <summary>Pagina di una categoria di Impostazioni spinta sul telefono: possiede uno scope DI
/// per apertura e lo libera al <see cref="Dispose"/> quando la pagina viene tolta dalla pila.</summary>
public sealed class PhoneSettingsCategoryPage : ContentPage, IDisposable
{
    private readonly IServiceScope _scope;
    private SecurityPage? _securityPage;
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
                    _securityPage = securityPage;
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

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_securityPage is not null)
        {
            _securityPage.ChoiceRequested -= OnSecurityChoiceRequested;
            _securityPage = null;
        }
        _scope.Dispose();
    }
}
