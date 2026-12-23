using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.UI.Behaviors;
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
        // Le pagine sono quelle del computer: qui i comandi si toccano col pollice, come nel resto del telefono.
        Styles.Add(ThumbSized<Button>());
        Styles.Add(ThumbSized<RadioButton>());
        Styles.Add(ThumbSized<CheckBox>());
        Styles.Add(ThumbSized<TextBox>());
        _scope = scopes.CreateScope();
        var category = _scope.ServiceProvider.GetRequiredService<SettingsWindowViewModel>().Categories.Single(c => c.Id == id);
        Header = category.Name;
        LoadingTask = LoadAsync(category);
    }

    private static Style ThumbSized<T>() where T : TemplatedControl =>
        new(x => x.OfType<T>())
        {
            Setters = { new Setter(MinHeightProperty, 44d), new Setter(ContentControl.VerticalContentAlignmentProperty, Avalonia.Layout.VerticalAlignment.Center) },
        };

    private async Task LoadAsync(SettingsCategory category)
    {
        try
        {
            var viewModel = await category.OpenAsync().ConfigureAwait(true);
            if (_disposed) return;
            var view = SettingsPageFactory.Create(viewModel);
            if (view is SecurityPage securityPage)
            {
                // Le righe di Sicurezza arrivano ai bordi dello schermo: il margine ce l'hanno dentro.
                _securityPage = securityPage;
                _securityVm = (SecuritySettingsViewModel)viewModel;
                securityPage.ChoiceRequested += OnSecurityChoiceRequested;
                _securityVm.PropertyChanged += OnSecurityPropertyChanged;
            }
            else
            {
                view.Margin = new Thickness(16, 12, 16, 24);
                CommitOnEnter.Watch(view);
                CommitOnEnter.ShowWhatWasUnderstood(view);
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
            if (_disposed) return;
            CrashLogger.Log("PhoneSettingsCategoryPage.LoadAsync", ex);
            Content = new TextBlock
            {
                Text = Strings.Settings_LoadFailed,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16),
            };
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
