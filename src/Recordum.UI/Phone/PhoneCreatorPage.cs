using Recordum.UI.Controls;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.UI.Diagnostics;
using Recordum.UI.Views.HabitBuilder;

namespace Recordum.UI.Phone;

/// <summary>Pagina del creatore di abitudini spinta su Oggi: possiede uno scope DI per apertura e lo
/// libera al <see cref="Dispose"/> quando la pagina viene tolta dalla pila.</summary>
public sealed class PhoneCreatorPage : ContentPage, IDisposable
{
    private readonly IServiceScope _scope;
    private readonly TaskCompletionSource<Guid?> _tcs = new();
    private HabitBuilderViewModel? _vm;
    private HabitBuilderView? _view;
    private bool _disposed;
    private bool _confirming;

    public Task<Guid?> Completion => _tcs.Task;

    internal bool IsDisposed => _disposed;

    internal Task LoadingTask { get; }

    public PhoneCreatorPage(IServiceScopeFactory scopes, Guid? parentId, Guid? templateId)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        this.SetResourceReference(BackgroundProperty, "Brush.Background");
        Header = Strings.HabitBuilder_Title;
        _scope = scopes.CreateScope();
        LoadingTask = LoadAsync(parentId, templateId);
    }

    private async Task LoadAsync(Guid? parentId, Guid? templateId)
    {
        try
        {
            var vm = _scope.ServiceProvider.GetRequiredService<HabitBuilderViewModel>();
            vm.SetParent(parentId);
            await vm.InitializeAsync().ConfigureAwait(true);
            if (_disposed) return;
            if (templateId is { } id)
            {
                await vm.LoadTemplateAsync(id).ConfigureAwait(true);
                if (_disposed) return;
            }

            var view = new HabitBuilderView { DataContext = vm };
            vm.PropertyChanged += OnVmPropertyChanged;
            view.CancelButton.Click += OnCancelClick;
            _vm = vm;
            _view = view;
            Content = view;
            vm.MarkPristine();
        }
#pragma warning disable CA1031 // caricamento asincrono della pagina: evita eccezioni non osservate sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (!_disposed)
                CrashLogger.Log("PhoneCreatorPage.LoadAsync", ex);
            _tcs.TrySetResult(null);
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HabitBuilderViewModel.CreatedHabitNodeId) && _vm?.CreatedHabitNodeId is { } id)
            _tcs.TrySetResult(id);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => _tcs.TrySetResult(null);

    /// <summary>Indietro di sistema (TEL5-21): se l'utente ha scritto qualcosa chiede conferma sul foglio della
    /// cornice; altrimenti, o confermato, chiude come Annulla (chi ha aperto il creatore toglie la pagina).</summary>
    internal async Task RequestCloseAsync()
    {
        if (_disposed || _confirming) return;
        if (_vm is { HasUnsavedEdits: true })
        {
            _confirming = true;
            try
            {
                var dialog = new PhoneConfirmationDialog(() => this.FindAncestorOfType<PhoneShell>()?.Sheet);
                var ok = await dialog.ConfirmAsync(
                    Strings.HabitBuilder_Discard_Title,
                    Strings.HabitBuilder_Discard_Message,
                    Strings.Confirm_Discard).ConfigureAwait(true);
                if (!ok || _disposed) return;
            }
            finally
            {
                _confirming = false;
            }
        }
        _tcs.TrySetResult(null);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_vm is not null)
            _vm.PropertyChanged -= OnVmPropertyChanged;
        if (_view is not null)
            _view.CancelButton.Click -= OnCancelClick;
        _tcs.TrySetResult(null);
        _scope.Dispose();
    }
}
